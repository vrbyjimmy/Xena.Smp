// Xena.Smp - .NET port of phoss-SMP (https://github.com/phax/phoss-smp). Copyright 2026-2027 Jakub Vrbata.
// Licensed under the Apache License, Version 2.0 (see LICENSE).

using System.Globalization;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using StackExchange.Redis;

namespace Xena.Smp.Server.Caching;

/// <summary>
/// The epoch is part of every cache key, so that a new epoch drops all cached values at once (a change of the
/// endpoints of many participants). With Garnet the epoch is a counter there and every node is told of a new one over a
/// channel; when Garnet can not be reached the node changes its own part of the epoch and makes the change in Garnet
/// once it is reachable again. A read-only node never changes the epoch of Garnet.
/// </summary>
public sealed partial class SmpCacheEpoch : IAsyncDisposable
{
    private readonly SmpGarnetConnection _garnet;
    private readonly ILogger<SmpCacheEpoch> _logger;
    private readonly RedisKey _key;
    private readonly RedisChannel _channel;
    private readonly SemaphoreSlim _lock = new(1, 1);
    private readonly Lock _gate = new();
    private readonly bool _isReadOnly;
    private readonly string _nodeId = Guid.NewGuid().ToString("N")[..8];
    private long _shared;
    private long _local;
    private volatile bool _pending;
    private volatile string _current = "0";
    private IConnectionMultiplexer? _connection;
    private ITimer? _poll;
    private Task? _started;
    private int _subscribed;
    private volatile bool _ready;
    private long _lastStart;

    /// <summary>How often the epoch of Garnet is read, in case a message of the channel was lost.</summary>
    public static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(10);

    /// <summary>Creates the epoch.</summary>
    public SmpCacheEpoch(SmpGarnetConnection garnet, IOptions<SmpServerOptions> options, ILogger<SmpCacheEpoch> logger)
    {
        ArgumentNullException.ThrowIfNull(options);
        _garnet = garnet;
        _isReadOnly = options.Value.ReadOnly;
        _logger = logger;
        _key = new RedisKey(options.Value.Cache.KeyPrefix + ":epoch");
        _channel = RedisChannel.Literal(options.Value.Cache.KeyPrefix + ":epoch");
    }

    /// <summary>Raised after the epoch changed.</summary>
    public event Action? Changed;

    /// <summary>The current epoch, as it goes into the cache keys.</summary>
    public string Current => _current;

    /// <summary>Reads the epoch of Garnet and listens to its changes. Does nothing without Garnet; never fails.</summary>
    public Task StartAsync()
    {
        var started = _started;
        if (started is not null && (_ready || !started.IsCompleted))
        {
            return started;
        }

        // one start at a time: the first time, and again every few seconds while Garnet could not be reached
        lock (_gate)
        {
            started = _started;
            if (started is null || (!_ready && started.IsCompleted && Environment.TickCount64 - Interlocked.Read(ref _lastStart) > 5000))
            {
                Interlocked.Exchange(ref _lastStart, Environment.TickCount64);
                started = _started = StartCoreAsync();
            }

            return started;
        }
    }

    /// <summary>Starts a new epoch on all nodes.</summary>
    public async Task NextAsync()
    {
        await StartAsync();
        await _lock.WaitAsync();
        try
        {
            if (!_isReadOnly && _connection is not null && _connection.IsConnected)
            {
                try
                {
                    var database = _connection.GetDatabase();
                    var next = await database.StringIncrementAsync(_key);
                    var shared = Interlocked.Read(ref _shared);
                    if (next <= shared)
                    {
                        // Garnet started empty: go on above every epoch this node has seen
                        next = await database.StringIncrementAsync(_key, shared - next + 1);
                    }

                    // the epoch is in Garnet now: this node takes it, the others hear of it or read it at their next poll
                    _pending = false;
                    Interlocked.Exchange(ref _local, 0);
                    SetShared(next);
                    Update();
                    try
                    {
                        await _connection.GetSubscriber().PublishAsync(_channel, next.ToString(CultureInfo.InvariantCulture));
                    }
                    catch (Exception ex) when (ex is RedisException or TimeoutException)
                    {
                        LogGarnetFailed(ex);
                    }

                    return;
                }
                catch (RedisException ex)
                {
                    LogGarnetFailed(ex);
                }
                catch (TimeoutException ex)
                {
                    LogGarnetFailed(ex);
                }
            }

            // until Garnet is reachable again this node goes on alone
            _pending = _garnet.IsConfigured && !_isReadOnly;
            Interlocked.Increment(ref _local);
            Update();
        }
        finally
        {
            _lock.Release();
        }
    }

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        if (_poll is not null)
        {
            await _poll.DisposeAsync();
        }

        if (_connection is not null)
        {
            _connection.ConnectionRestored -= OnConnectionRestored;
            try
            {
                await _connection.GetSubscriber().UnsubscribeAsync(_channel);
            }
            catch (RedisException)
            {
                // the connection is going away anyway
            }
        }

        _lock.Dispose();
    }

    private async Task StartCoreAsync()
    {
        if (!_garnet.IsConfigured)
        {
            return;
        }

        try
        {
            if (_connection is null)
            {
                var connection = await _garnet.GetAsync();
                connection.ConnectionRestored += OnConnectionRestored;
                _connection = connection;
            }

            await SubscribeAsync();
            await ReadSharedAsync();
            _ready = true;

            // a message of the channel can be lost: the epoch of Garnet is read again now and then
            _poll ??= TimeProvider.System.CreateTimer(_ => _ = PollAsync(), null, PollInterval, PollInterval);
        }
        catch (RedisException ex)
        {
            LogGarnetFailed(ex);
        }
        catch (TimeoutException ex)
        {
            LogGarnetFailed(ex);
        }
    }

    private async Task SubscribeAsync()
    {
        // once, also when a start and a reconnect come at the same time
        if (Interlocked.Exchange(ref _subscribed, 1) == 1)
        {
            return;
        }

        try
        {
            await _connection!.GetSubscriber().SubscribeAsync(_channel, (_, value) =>
            {
                if (long.TryParse(value.ToString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var epoch))
                {
                    SetShared(epoch);
                }
            });
        }
        catch
        {
            Volatile.Write(ref _subscribed, 0);
            throw;
        }
    }

    /// <summary>
    /// Takes the epoch of Garnet. When Garnet has none or a lower one (it restarted without its data), it gets the epoch
    /// of this node back and all nodes are told, so that they agree again; a read-only node takes the lower one.
    /// </summary>
    private async Task ReadSharedAsync()
    {
        // before the epoch of Garnet: what this node has seen was there already
        var shared = Interlocked.Read(ref _shared);
        var database = _connection!.GetDatabase();
        var value = await database.StringGetAsync(_key);
        var remote = value.HasValue && long.TryParse(value.ToString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var epoch) ? epoch : 0;
        if (remote < shared && _isReadOnly)
        {
            if (Interlocked.CompareExchange(ref _shared, remote, shared) == shared)
            {
                Update();
            }

            return;
        }

        if (remote < shared)
        {
            remote = await database.StringIncrementAsync(_key, shared - remote);
            await _connection.GetSubscriber().PublishAsync(_channel, remote.ToString(CultureInfo.InvariantCulture));
        }

        SetShared(remote);
    }

    /// <summary>
    /// Brings the epoch up to the one of Garnet before a key is built for a removal, so that a node that has not read yet,
    /// or missed a message, does not remove the key of an old epoch. Never fails.
    /// </summary>
    public async Task RefreshAsync()
    {
        await StartAsync();
        if (_ready)
        {
            await PollAsync();
        }
    }

    private async Task PollAsync()
    {
        if (_connection is not { IsConnected: true })
        {
            return;
        }

        try
        {
            await ReadSharedAsync();
            if (_pending)
            {
                await NextAsync();
            }
        }
        catch (Exception ex) when (ex is RedisException or TimeoutException or ObjectDisposedException)
        {
            LogGarnetFailed(ex);
        }
    }

    private void OnConnectionRestored(object? sender, ConnectionFailedEventArgs e)
        => _ = Task.Run(async () =>
        {
            try
            {
                await SubscribeAsync();
                await ReadSharedAsync();
                if (_pending)
                {
                    // a new epoch made while Garnet was away is made for all nodes now
                    await NextAsync();
                }
            }
            catch (RedisException ex)
            {
                LogGarnetFailed(ex);
            }
            catch (TimeoutException ex)
            {
                LogGarnetFailed(ex);
            }
        });

    private void SetShared(long epoch)
    {
        long current;
        do
        {
            current = Interlocked.Read(ref _shared);
            if (epoch <= current)
            {
                return;
            }
        }
        while (Interlocked.CompareExchange(ref _shared, epoch, current) != current);
        Update();
    }

    private void Update()
    {
        lock (_gate)
        {
            UpdateCore();
        }
    }

    private void UpdateCore()
    {
        var shared = Interlocked.Read(ref _shared).ToString(CultureInfo.InvariantCulture);
        var local = Interlocked.Read(ref _local);
        var next = local == 0 ? shared : string.Create(CultureInfo.InvariantCulture, $"{shared}.{_nodeId}{local}");
        if (next != _current)
        {
            _current = next;
            Changed?.Invoke();
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Garnet can not be reached for the cache epoch; this node goes on alone until it can")]
    private partial void LogGarnetFailed(Exception ex);
}
