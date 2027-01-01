// Xena.Smp - .NET port of phoss-SMP (https://github.com/phax/phoss-smp). Copyright 2026-2027 Jakub Vrbata.
// Licensed under the Apache License, Version 2.0 (see LICENSE).

using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using StackExchange.Redis;
using Xena.Smp.Identifiers;
using Xena.Smp.Publishing;

namespace Xena.Smp.Server.Caching;

/// <summary>
/// The signed responses: in the memory of the node beside the participant they were made of, and in Garnet, so that a
/// response is signed once for all nodes.
/// </summary>
/// <remarks>
/// Garnet has a hash per participant, removed together with its data. Every response in it begins with the fingerprint
/// of the data it was made of and is used only for the same data, so a response of old data is never given out, whenever
/// it was written.
/// </remarks>
public sealed partial class SmpPublicDataCache
{
    /// <summary>The most signed responses that are kept of a participant.</summary>
    public const int MaxSignedResponses = 200;

    private const string SignedKind = "s:";
    private static readonly TimeSpan GarnetPause = TimeSpan.FromSeconds(2);

    private readonly ConditionalWeakTable<SmpPublicParticipant, SignedResponses> _signed = [];
    private long _garnetPausedUntil;

    /// <summary>The signed service metadata of a cached participant.</summary>
    /// <param name="participant">The participant, as the cache gave it.</param>
    /// <param name="documentTypeId">The document type.</param>
    /// <param name="variant">What the response depends on beside the data, e.g. the certificate.</param>
    /// <param name="sign">Makes the response.</param>
    public async Task<byte[]> GetSignedAsync(SmpPublicParticipant participant, DocumentTypeIdentifier documentTypeId, string variant, Func<byte[]> sign)
    {
        ArgumentNullException.ThrowIfNull(participant);
        ArgumentNullException.ThrowIfNull(documentTypeId);
        ArgumentNullException.ThrowIfNull(sign);
        var field = variant + ":" + documentTypeId.UriEncoded;
        var responses = _signed.GetValue(participant, static p => new SignedResponses(p));
        if (responses.Find(field) is { } known)
        {
            return known;
        }

        var isShared = _cache is not null && _garnet.IsConfigured && !_isReadOnly;
        var hasRoom = false;
        if (isShared)
        {
            (var shared, hasRoom) = await ReadSignedAsync(participant, field, responses.Fingerprint);
            if (shared is not null)
            {
                responses.Add(field, shared);
                return shared;
            }
        }

        var bytes = sign();
        responses.Add(field, bytes);
        if (hasRoom)
        {
            await WriteSignedAsync(participant, field, responses.Fingerprint, bytes);
        }

        return bytes;
    }

    private string SignedKey(SmpPublicParticipant participant)
        => _keyHead + _epoch.Current + ":" + SignedKind + ParticipantKey(participant.ParticipantId)[ParticipantKind.Length..];

    // the response in Garnet, and whether there is room for another one
    private async Task<(byte[]? Bytes, bool HasRoom)> ReadSignedAsync(SmpPublicParticipant participant, string field, byte[] fingerprint)
    {
        byte[]? value = null;
        var hasRoom = false;
        await UseGarnetAsync(async garnet =>
        {
            var key = SignedKey(participant);
            var length = garnet.HashLengthAsync(key);
            var found = garnet.HashGetAsync(key, field);
            await Task.WhenAll(length, found);
            value = await found;
            hasRoom = value is not null || await length < MaxSignedResponses;
        });
        return (value is not null && value.Length > fingerprint.Length && value.AsSpan(0, fingerprint.Length).SequenceEqual(fingerprint)
            ? value[fingerprint.Length..] : null, hasRoom);
    }

    // in one transaction, so that the hash never stays without an end; it lives from its first response on, so that one
    // of a certificate no longer used goes in the end
    private Task WriteSignedAsync(SmpPublicParticipant participant, string field, byte[] fingerprint, byte[] bytes)
        => UseGarnetAsync(async garnet =>
        {
            var key = SignedKey(participant);
            var transaction = garnet.CreateTransaction();
            var set = transaction.HashSetAsync(key, field, (byte[])[.. fingerprint, .. bytes]);
            var expire = transaction.KeyExpireAsync(key, _options.Duration, ExpireWhen.HasNoExpiry);
            if (await transaction.ExecuteAsync())
            {
                await Task.WhenAll(set, expire);
            }
        });

    private Task RemoveSignedAsync(string key)
        => _garnet.IsConfigured && !_isReadOnly ? UseGarnetAsync(garnet => garnet.KeyDeleteAsync(key)) : Task.CompletedTask;

    // without Garnet every node signs for itself; after a failure it is left alone for a moment, as FusionCache does
    private async Task UseGarnetAsync(Func<IDatabase, Task> use)
    {
        if (Environment.TickCount64 < Interlocked.Read(ref _garnetPausedUntil))
        {
            return;
        }

        try
        {
            var connection = await _garnet.GetAsync();
            if (connection.IsConnected)
            {
                await use(connection.GetDatabase());
            }
        }
        catch (Exception ex) when (ex is RedisException or TimeoutException or ObjectDisposedException)
        {
            Interlocked.Exchange(ref _garnetPausedUntil, Environment.TickCount64 + (long)GarnetPause.TotalMilliseconds);
            LogSignedFailed(ex);
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Garnet can not be reached for the signed responses; this node signs for itself until it can")]
    private partial void LogSignedFailed(Exception ex);

    /// <summary>The signed responses of a participant in the memory of the node.</summary>
    private sealed class SignedResponses(SmpPublicParticipant participant)
    {
        private readonly Lock _lock = new();
        private readonly Dictionary<string, byte[]> _responses = new(StringComparer.Ordinal);
        private readonly Lazy<byte[]> _fingerprint = new(() => SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(participant)));

        /// <summary>The hash of the data.</summary>
        public byte[] Fingerprint => _fingerprint.Value;

        public byte[]? Find(string field)
        {
            lock (_lock)
            {
                return _responses.GetValueOrDefault(field);
            }
        }

        public void Add(string field, byte[] bytes)
        {
            lock (_lock)
            {
                if (_responses.Count >= MaxSignedResponses && !_responses.ContainsKey(field))
                {
                    _responses.Remove(_responses.Keys.First());
                }

                _responses[field] = bytes;
            }
        }
    }
}
