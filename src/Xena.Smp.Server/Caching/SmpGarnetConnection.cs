// Xena.Smp - .NET port of phoss-SMP (https://github.com/phax/phoss-smp). Copyright 2026 Jakub Vrbata.
// Licensed under the Apache License, Version 2.0 (see LICENSE).

using Microsoft.Extensions.Options;
using StackExchange.Redis;

namespace Xena.Smp.Server.Caching;

/// <summary>
/// The one connection of a node to Garnet (or Redis), shared by the second cache level, the backplane and the epoch.
/// It is made on first use and never fails: while Garnet can not be reached it keeps trying in the background.
/// </summary>
public sealed class SmpGarnetConnection : IAsyncDisposable
{
    private readonly Lazy<Task<IConnectionMultiplexer>>? _connection;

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
            _connection = new Lazy<Task<IConnectionMultiplexer>>(async () => await ConnectionMultiplexer.ConnectAsync(configuration));
        }
    }

    /// <summary>Whether Garnet is configured.</summary>
    public bool IsConfigured => _connection is not null;

    /// <summary>The connection; only when <see cref="IsConfigured"/>.</summary>
    public Task<IConnectionMultiplexer> GetAsync()
        => _connection?.Value ?? throw new InvalidOperationException("No Garnet is configured");

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        if (_connection is { IsValueCreated: true })
        {
            try
            {
                var connection = await _connection.Value;
                await connection.DisposeAsync();
            }
            catch (RedisException)
            {
                // nothing to close
            }
        }
    }
}
