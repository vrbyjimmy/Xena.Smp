// Xena.Smp - .NET port of phoss-SMP (https://github.com/phax/phoss-smp). Copyright 2026-2027 Jakub Vrbata.
// Licensed under the Apache License, Version 2.0 (see LICENSE).

using Microsoft.Extensions.Logging;
using ZiggyCreatures.Caching.Fusion;
using ZiggyCreatures.Caching.Fusion.Backplane;
using ZiggyCreatures.Caching.Fusion.Backplane.StackExchangeRedis;

namespace Xena.Smp.Server.Caching;

/// <summary>
/// The backplane over Garnet, also when Garnet can not be reached at the start of the node. <see cref="RedisBackplane"/>
/// keeps a connection that is not up yet and never subscribes by it: the node would not hear of changes until its next
/// start. Here it gets a connection only when that is up, and the subscription is repeated until it succeeds.
/// </summary>
internal sealed partial class SmpGarnetBackplane : IFusionCacheBackplane
{
    private static readonly TimeSpan RetryInterval = TimeSpan.FromSeconds(1);

    private readonly RedisBackplane _inner;
    private readonly Action _subscribedLater;
    private readonly ILogger _logger;
    private readonly CancellationTokenSource _stopping = new();

    /// <summary>Creates it; <paramref name="subscribedLater"/> is called when messages may have been missed before the subscription.</summary>
    public SmpGarnetBackplane(SmpGarnetConnection garnet, Action subscribedLater, ILoggerFactory loggerFactory)
    {
        _subscribedLater = subscribedLater;
        _logger = loggerFactory.CreateLogger<SmpGarnetBackplane>();
        _inner = new RedisBackplane(
            new RedisBackplaneOptions
            {
                ConnectionMultiplexerFactory = async () =>
                {
                    var connection = await garnet.GetAsync();
                    return connection.IsConnected ? connection : throw new FusionCacheBackplaneException("Garnet is not connected");
                },
            },
            loggerFactory.CreateLogger<RedisBackplane>());
    }

    /// <inheritdoc/>
    public void Subscribe(BackplaneSubscriptionOptions options)
    {
        try
        {
            _inner.Subscribe(options);
        }
        catch (Exception ex) when (ex is not FusionCacheInvalidOptionsException)
        {
            LogNotSubscribed(ex);
            _ = SubscribeLaterAsync(options);
        }
    }

    /// <inheritdoc/>
    public async ValueTask SubscribeAsync(BackplaneSubscriptionOptions options)
    {
        try
        {
            await _inner.SubscribeAsync(options);
        }
        catch (Exception ex) when (ex is not FusionCacheInvalidOptionsException)
        {
            LogNotSubscribed(ex);
            _ = SubscribeLaterAsync(options);
        }
    }

    /// <inheritdoc/>
    public void Unsubscribe()
    {
        _stopping.Cancel();
        _inner.Unsubscribe();
    }

    /// <inheritdoc/>
    public async ValueTask UnsubscribeAsync()
    {
        await _stopping.CancelAsync();
        await _inner.UnsubscribeAsync();
    }

    /// <inheritdoc/>
    public void Publish(BackplaneMessage message, FusionCacheEntryOptions options, CancellationToken token = default) => _inner.Publish(message, options, token);

    /// <inheritdoc/>
    public ValueTask PublishAsync(BackplaneMessage message, FusionCacheEntryOptions options, CancellationToken token = default) => _inner.PublishAsync(message, options, token);

    private async Task SubscribeLaterAsync(BackplaneSubscriptionOptions options)
    {
        while (!_stopping.IsCancellationRequested)
        {
            try
            {
                await Task.Delay(RetryInterval, _stopping.Token);
                await _inner.SubscribeAsync(options);
                _subscribedLater();
                LogSubscribed();
                return;
            }
            catch (Exception ex)
            {
                // Garnet is still away, or the node stops
                LogStillNotSubscribed(ex);
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Garnet can not be reached: this node hears of the changes of other nodes only when it can")]
    private partial void LogNotSubscribed(Exception exception);

    [LoggerMessage(Level = LogLevel.Debug, Message = "Garnet can still not be reached")]
    private partial void LogStillNotSubscribed(Exception exception);

    [LoggerMessage(Level = LogLevel.Information, Message = "Garnet can be reached now: this node hears of the changes of other nodes")]
    private partial void LogSubscribed();
}
