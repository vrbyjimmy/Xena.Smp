// Xena.Smp - .NET port of phoss-SMP (https://github.com/phax/phoss-smp). Copyright 2026-2027 Jakub Vrbata.
// Licensed under the Apache License, Version 2.0 (see LICENSE).

using System.Collections.Concurrent;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Caching.StackExchangeRedis;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Xena.Smp.Domain;
using Xena.Smp.Identifiers;
using Xena.Smp.Server.Sml;
using Xena.Smp.Publishing;
using Xena.Smp.Server.Telemetry;
using ZiggyCreatures.Caching.Fusion;
using ZiggyCreatures.Caching.Fusion.Backplane;
using ZiggyCreatures.Caching.Fusion.Backplane.StackExchangeRedis;
using ZiggyCreatures.Caching.Fusion.Events;
using ZiggyCreatures.Caching.Fusion.Serialization.SystemTextJson;

namespace Xena.Smp.Server.Caching;

/// <summary>
/// The cache of the public data (participants and settings) on FusionCache: the memory of the node, and with Garnet a
/// second level shared by all nodes plus a backplane that tells every node of each change.
/// </summary>
/// <remarks>
/// <para>
/// A read that started before a change and ends after its invalidation must not put the old value back. On one node a
/// generation counter per key guards this: an invalidation increments it, and a read stores what it loaded only if the
/// generation is still the one it saw before it read the database (and removes it again if the generation changed while
/// it stored it). An invalidation of another node increments the counter too, as soon as its message arrives.
/// </para>
/// <para>
/// A read of another node may still have stored its old value in Garnet before that message arrived. Every
/// invalidation is therefore repeated on all nodes after <see cref="SmpCacheOptions.SecondInvalidationDelay"/>, which
/// bounds how long such a value can be seen. A change of many participants starts a new <see cref="SmpCacheEpoch"/>.
/// </para>
/// <para>
/// A read-only node (<see cref="SmpServerOptions.ReadOnly"/>) may read a replica of the database that lags behind: it
/// keeps what it reads in its memory only, and writes and tells nothing to Garnet, but hears of every change.
/// </para>
/// </remarks>
public sealed partial class SmpPublicDataCache : IAsyncDisposable
{
    private const int StripeCount = 4096;
    private const string ParticipantKind = "p:";
    private const string SmlRegistrationKind = "sml-registration:";
    private const string SettingsKind = "settings";

    private readonly ISmpPublicDataSource _source;
    private readonly SmpCacheEpoch _epoch;
    private readonly SmpIdentifierFactory _identifiers;
    private readonly SmpCacheOptions _options;
    private readonly ILogger<SmpPublicDataCache> _logger;
    private readonly FusionCache? _cache;
    private readonly MemoryCache? _memory;
    private readonly FusionCacheEntryOptions? _missOptions;
    private readonly string _keyHead;
    private readonly SmpGarnetConnection _garnet;
    private readonly bool _isReadOnly;
    private readonly long[] _generations = new long[StripeCount];
    private readonly CancellationTokenSource _stopping = new();
    private readonly ConcurrentDictionary<Task, bool> _pendingRemovals = new();

    /// <summary>Creates the cache.</summary>
    public SmpPublicDataCache(
        ISmpPublicDataSource source,
        SmpCacheEpoch epoch,
        SmpGarnetConnection garnet,
        IOptions<SmpServerOptions> options,
        ILoggerFactory loggerFactory)
    {
        ArgumentNullException.ThrowIfNull(garnet);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(loggerFactory);
        _source = source;
        _epoch = epoch;
        _garnet = garnet;
        _isReadOnly = options.Value.ReadOnly;
        _options = options.Value.Cache;
        _identifiers = SmpIdentifierFactory.Of(options.Value.GetIdentifierType());
        _logger = loggerFactory.CreateLogger<SmpPublicDataCache>();
        _keyHead = _options.KeyPrefix + ":v2:e";
        if (!_options.Enabled)
        {
            return;
        }

        var shared = garnet.IsConfigured;
        var entryOptions = new FusionCacheEntryOptions
        {
            Duration = _options.Duration,
            MemoryCacheDuration = shared || _isReadOnly ? Min(_options.MemoryDuration, _options.Duration) : null,
            IsFailSafeEnabled = false,
            DistributedCacheSoftTimeout = _options.GarnetTimeout,
            DistributedCacheHardTimeout = _options.GarnetTimeout,
            AllowBackgroundDistributedCacheOperations = false,
            AllowBackgroundBackplaneOperations = false,
            ReThrowDistributedCacheExceptions = false,
            ReThrowBackplaneExceptions = false,
            ReThrowSerializationExceptions = false,
            Size = 1,

            // a read-only node only listens
            SkipBackplaneNotifications = _isReadOnly,
        };

        // that a participant does not exist is kept briefly and only in memory: unknown identifiers cost no Garnet space
        _missOptions = entryOptions.Duplicate(Min(_options.MissDuration, _options.Duration));
        _missOptions.MemoryCacheDuration = null;
        _missOptions.SkipDistributedCacheWrite = true;
        _missOptions.SkipBackplaneNotifications = true;
        var cacheOptions = new FusionCacheOptions
        {
            CacheName = "Xena.Smp",
            DefaultEntryOptions = entryOptions,
            BackplaneChannelPrefix = _options.KeyPrefix,
            DistributedCacheCircuitBreakerDuration = TimeSpan.FromSeconds(2),
            BackplaneCircuitBreakerDuration = TimeSpan.FromSeconds(2),
            EnableSyncEventHandlersExecution = true,
            EnableAutoRecovery = true,
            WaitForInitialBackplaneSubscribe = true,
        };
        _memory = new MemoryCache(new MemoryCacheOptions { SizeLimit = Math.Max(1, _options.MaxMemoryEntries) });
        _cache = new FusionCache(cacheOptions, _memory, loggerFactory.CreateLogger<FusionCache>());
        if (shared)
        {
            if (_isReadOnly)
            {
                _epoch.Changed += OnEpochOfReadOnlyNodeChanged;
            }
            else
            {
                var distributed = new RedisCache(new RedisCacheOptions { ConnectionMultiplexerFactory = garnet.GetAsync });
                _cache.SetupDistributedCache(distributed, new FusionCacheSystemTextJsonSerializer());
            }

            _cache.SetupBackplane(new RedisBackplane(
                new RedisBackplaneOptions { ConnectionMultiplexerFactory = garnet.GetAsync },
                loggerFactory.CreateLogger<RedisBackplane>()));
            _cache.Events.Backplane.MessageReceived += OnBackplaneMessage;
        }
    }

    /// <summary>Whether the cache is enabled.</summary>
    public bool IsEnabled => _cache is not null;

    /// <summary>Everything public of the participant, or <c>null</c> if it has no service group.</summary>
    public Task<SmpPublicParticipant?> GetParticipantAsync(ParticipantIdentifier participantId, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(participantId);
        return GetOrLoadAsync(ParticipantKey(participantId), ct => _source.LoadParticipantAsync(participantId, ct), cancellationToken);
    }

    /// <summary>The runtime settings.</summary>
    public async Task<SmpSettings> GetSettingsAsync(CancellationToken cancellationToken = default)
        => (await GetOrLoadAsync<SmpSettings>(SettingsKind, async ct => await _source.LoadSettingsAsync(ct), cancellationToken))!;

    /// <summary>The registration of this SMP in an SML, asked at most once per <see cref="SmpCacheOptions.Duration"/> in the cluster.</summary>
    internal Task<SmlRegistration?> GetSmlRegistrationAsync(string name, Func<CancellationToken, Task<SmlRegistration?>> load, CancellationToken cancellationToken)
        => GetOrLoadAsync(SmlRegistrationKind + name, load, cancellationToken);

    /// <summary>Drops the registration of this SMP on all nodes.</summary>
    internal Task InvalidateSmlRegistrationAsync(string name) => InvalidateAsync(SmlRegistrationKind + name, "sml-registration");

    /// <summary>Drops the participant on all nodes.</summary>
    public Task InvalidateParticipantAsync(ParticipantIdentifier participantId)
    {
        ArgumentNullException.ThrowIfNull(participantId);
        return InvalidateAsync(ParticipantKey(participantId), "participant");
    }

    /// <summary>Drops the settings on all nodes.</summary>
    public Task InvalidateSettingsAsync() => InvalidateAsync(SettingsKind, "settings");

    /// <summary>Drops everything on all nodes.</summary>
    public Task InvalidateAllAsync()
    {
        if (_cache is null)
        {
            return Task.CompletedTask;
        }

        CountInvalidation("all");
        return _epoch.NextAsync();
    }

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        // the second removals are made now, not dropped: a node stopped just after a change must not leave a value of
        // another node's late read in Garnet
        await _stopping.CancelAsync();
        try
        {
            await Task.WhenAll(_pendingRemovals.Keys).WaitAsync(StopTimeout);
        }
        catch (TimeoutException)
        {
            // Garnet does not answer; the entries expire
        }

        if (_cache is not null)
        {
            _cache.Events.Backplane.MessageReceived -= OnBackplaneMessage;
            _epoch.Changed -= OnEpochOfReadOnlyNodeChanged;
            _cache.Dispose();
        }

        _memory?.Dispose();

        _stopping.Dispose();
    }

    // a read and a change name the participant in the same form, whatever case the caller used
    private string ParticipantKey(ParticipantIdentifier participantId)
        => ParticipantKind + (_identifiers.Normalize(participantId) ?? participantId).UriEncoded;

    private static readonly TimeSpan StopTimeout = TimeSpan.FromSeconds(10);

    private static TimeSpan Min(TimeSpan a, TimeSpan b) => a < b ? a : b;

    private async Task<T?> GetOrLoadAsync<T>(string name, Func<CancellationToken, Task<T?>> load, CancellationToken cancellationToken)
        where T : class
    {
        if (_cache is null)
        {
            return await load(cancellationToken);
        }

        await _epoch.StartAsync();
        var epoch = _epoch.Current;
        var key = _keyHead + epoch + ":" + name;
        var cached = await _cache.TryGetAsync<SmpCacheEntry<T>>(key, token: cancellationToken);
        if (cached.HasValue)
        {
            return cached.Value.Value;
        }

        var stripe = GetStripe(name);
        var generation = Volatile.Read(ref _generations[stripe]);
        var value = await load(cancellationToken);
        if (IsCurrent(stripe, generation, epoch))
        {
            await _cache.SetAsync(key, new SmpCacheEntry<T>(value), value is null ? _missOptions : null, token: CancellationToken.None);
            if (!IsCurrent(stripe, generation, epoch))
            {
                // invalidated while it was stored: what was stored may be older than the change
                await _cache.RemoveAsync(key, token: CancellationToken.None);
            }
        }

        return value;
    }

    private bool IsCurrent(int stripe, long generation, string epoch)
        => Volatile.Read(ref _generations[stripe]) == generation && ReferenceEquals(epoch, _epoch.Current);

    private static void CountInvalidation(string scope) => SmpTelemetry.Invalidations.Add(1, new KeyValuePair<string, object?>("smp.cache.scope", scope));

    private async Task InvalidateAsync(string name, string scope)
    {
        if (_cache is null)
        {
            return;
        }

        CountInvalidation(scope);
        await RemoveAsync(name);
        Track(RemoveLaterAsync(name));
    }

    private void Track(Task later)
    {
        _pendingRemovals.TryAdd(later, true);
        _ = later.ContinueWith(t => _pendingRemovals.TryRemove(t, out _), CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
    }

    // what is of an old epoch is never used again, unless Garnet was emptied and counts anew; and a replica may get the
    // change only after the node heard of it, so that everything is dropped a second time
    private void OnEpochOfReadOnlyNodeChanged()
    {
        DropMemory();
        Track(DropMemoryLaterAsync());
    }

    private async Task DropMemoryLaterAsync()
    {
        try
        {
            await Task.Delay(_options.SecondInvalidationDelay, _stopping.Token);
            DropMemory();
        }
        catch (OperationCanceledException)
        {
            // the memory goes with the node
        }
    }

    private void DropMemory()
    {
        // reads under way must not store what they loaded before
        for (var i = 0; i < StripeCount; i++)
        {
            Interlocked.Increment(ref _generations[i]);
        }

        _memory!.Clear();
    }

    private async Task RemoveAsync(string name)
    {
        Interlocked.Increment(ref _generations[GetStripe(name)]);
        await _epoch.RefreshAsync();
        var head = _keyHead + _epoch.Current + ":";
        await _cache!.RemoveAsync(head + name, token: CancellationToken.None);
        if (name.StartsWith(ParticipantKind, StringComparison.Ordinal))
        {
            await RemoveSignedAsync(head + SignedKind + name[ParticipantKind.Length..]);
        }
    }

    private async Task RemoveLaterAsync(string name)
    {
        try
        {
            await Task.Delay(_options.SecondInvalidationDelay, _stopping.Token);
        }
        catch (OperationCanceledException)
        {
            // shutting down: remove now
        }

        try
        {
            await RemoveAsync(name);
        }
        catch (Exception ex)
        {
            LogSecondInvalidationFailed(ex, name);
        }
    }

    private void OnBackplaneMessage(object? sender, FusionCacheBackplaneMessageEventArgs e)
    {
        // another node changed a value: a read of this node that is under way must not store what it loaded before
        if (e.Message.Action is BackplaneMessageAction.EntryRemove or BackplaneMessageAction.EntryExpire
            && e.Message.CacheKey is { } key && key.StartsWith(_keyHead, StringComparison.Ordinal))
        {
            var separator = key.IndexOf(':', _keyHead.Length);
            if (separator > 0)
            {
                Interlocked.Increment(ref _generations[GetStripe(key[(separator + 1)..])]);
            }
        }
    }

    private static int GetStripe(string name) => (int)((uint)string.GetHashCode(name, StringComparison.Ordinal) % StripeCount);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The second invalidation of {Name} failed")]
    private partial void LogSecondInvalidationFailed(Exception ex, string name);
}

/// <summary>A cached value; <see cref="Value"/> <c>null</c> caches that there is nothing.</summary>
/// <typeparam name="T">The type of the value.</typeparam>
/// <param name="Value">The value.</param>
public sealed record SmpCacheEntry<T>(T? Value)
    where T : class;
