// Xena.Smp - .NET port of phoss-SMP (https://github.com/phax/phoss-smp). Copyright 2026-2027 Jakub Vrbata.
// Licensed under the Apache License, Version 2.0 (see LICENSE).

using System.Collections.Concurrent;
using Microsoft.Extensions.Hosting;

namespace Xena.Smp.Server;

/// <summary>
/// Work that goes on after its request was answered. A node that stops waits for it, so that a change is stored,
/// audited and told to the other nodes together; only when the shutdown timeout of the host is over it is cancelled.
/// </summary>
public sealed class SmpBackgroundWork : IHostedService, IDisposable
{
    private readonly ConcurrentDictionary<Task, bool> _running = new();
    private readonly CancellationTokenSource _cancelled = new();

    /// <summary>Starts the work, which must not throw.</summary>
    public void Run(Func<CancellationToken, Task> work)
    {
        ArgumentNullException.ThrowIfNull(work);
        var token = _cancelled.Token;
        var task = Task.Run(() => work(token), CancellationToken.None);
        _running[task] = true;
        _ = task.ContinueWith(t => _running.TryRemove(t, out _), CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
    }

    /// <inheritdoc/>
    public Task StartAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    /// <inheritdoc/>
    public async Task StopAsync(CancellationToken cancellationToken)
    {
        using var registration = cancellationToken.Register(_cancelled.Cancel);
        await Task.WhenAll(_running.Keys).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
    }

    /// <inheritdoc/>
    public void Dispose() => _cancelled.Dispose();
}
