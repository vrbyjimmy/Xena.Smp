// Xena.Smp - .NET port of phoss-SMP (https://github.com/phax/phoss-smp). Copyright 2026-2027 Jakub Vrbata.
// Licensed under the Apache License, Version 2.0 (see LICENSE).

using Microsoft.Extensions.Options;
using StackExchange.Redis;

namespace Xena.Smp.Server.Caching;

/// <summary>
/// The one connection of a node to Garnet (or Redis), shared by the second cache level, the backplane and the epoch.
/// It is made on first use; while Garnet can not be reached it keeps trying in the background, and a failed attempt
/// to make it is repeated on the next use.
/// </summary>
public sealed class SmpGarnetConnection : IAsyncDisposable
{
    private readonly ConfigurationOptions? _configuration;
    private readonly Lock _gate = new();
    private Task<IConnectionMultiplexer>? _connection;

    /// <summary>Creates the connection of the configured address; none when no address is configured.</summary>
    public SmpGarnetConnection(IOptions<SmpServerOptions> options)
    {
        ArgumentNullException.ThrowIfNull(options);
        var cache = options.Value.Cache;
        if (!string.IsNullOrWhiteSpace(cache.Garnet))
        {
            var configuration = ConfigurationOptions.Parse(cache.Garnet);
            configuration.AbortOnConnectFail = false;
            var timeout = (int)Math.Max(100, cache.GarnetTimeout.TotalMilliseconds);
            configuration.ConnectTimeout = Math.Max(timeout * 4, 1000);
            configuration.SyncTimeout = timeout;
            configuration.AsyncTimeout = timeout;
            configuration.ClientName ??= "xena-smp";
            _configuration = configuration;
        }
    }

    /// <summary>Whether Garnet is configured.</summary>
    public bool IsConfigured => _configuration is not null;

    /// <summary>Whether the connection is made and up.</summary>
    public bool IsConnected
    {
        get
        {
            lock (_gate)
            {
                return _connection is { IsCompletedSuccessfully: true } connection && connection.Result.IsConnected;
            }
        }
    }

    /// <summary>The connection; only when <see cref="IsConfigured"/>. A failed attempt is made again on the next call.</summary>
    public Task<IConnectionMultiplexer> GetAsync()
    {
        var configuration = _configuration ?? throw new InvalidOperationException("No Garnet is configured");
        lock (_gate)
        {
            if (_connection is null || _connection.IsFaulted || _connection.IsCanceled)
            {
                _connection = ConnectAsync(configuration);
            }

            return _connection;
        }
    }

    private static async Task<IConnectionMultiplexer> ConnectAsync(ConfigurationOptions configuration)
        => await ConnectionMultiplexer.ConnectAsync(configuration);

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        Task<IConnectionMultiplexer>? task;
        lock (_gate)
        {
            task = _connection;
        }

        if (task is not null)
        {
            try
            {
                var connection = await task;
                await connection.DisposeAsync();
            }
            catch (Exception ex) when (ex is RedisException or TimeoutException or System.Net.Sockets.SocketException or ArgumentException)
            {
                // nothing to close
            }
        }
    }
}
