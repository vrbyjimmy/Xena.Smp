// Xena.Smp - .NET port of phoss-SMP (https://github.com/phax/phoss-smp). Copyright 2026-2027 Jakub Vrbata.
// Licensed under the Apache License, Version 2.0 (see LICENSE).

using System.Collections.Concurrent;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Xena.Smp.Server;

/// <summary>Work that this node repeats.</summary>
/// <param name="Name">What it does.</param>
/// <param name="Interval">How often.</param>
/// <param name="LastRun">When it last ended; <c>null</c> = not yet.</param>
/// <param name="Error">Why it failed then.</param>
public sealed record SmpPeriodicTask(string Name, TimeSpan Interval, DateTimeOffset? LastRun, string? Error);

/// <summary>What this node repeats, for the administration.</summary>
public sealed class SmpPeriodicTasks
{
    private readonly ConcurrentDictionary<string, SmpPeriodicTask> _tasks = new(StringComparer.Ordinal);

    /// <summary>The tasks by name.</summary>
    public IReadOnlyList<SmpPeriodicTask> All => [.. _tasks.Values.OrderBy(t => t.Name, StringComparer.Ordinal)];

    internal void Set(SmpPeriodicTask task) => _tasks[task.Name] = task;
}

/// <summary>Repeats its work until the server stops. A failure is logged and does not end it.</summary>
public abstract partial class SmpPeriodicService(string name, TimeSpan interval, SmpPeriodicTasks tasks, TimeProvider time, ILogger logger) : BackgroundService
{
    /// <summary>Whether the first run is at the start, not after the first interval.</summary>
    protected virtual bool RunsAtStart => false;

    /// <summary>The work.</summary>
    protected abstract Task RunAsync(CancellationToken cancellationToken);

    /// <inheritdoc/>
    protected sealed override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        tasks.Set(new SmpPeriodicTask(name, interval, null, null));
        using var timer = new PeriodicTimer(interval, time);
        try
        {
            if (!RunsAtStart)
            {
                await timer.WaitForNextTickAsync(stoppingToken);
            }

            do
            {
                string? error = null;
                try
                {
                    await RunAsync(stoppingToken);
                }
                catch (Exception ex) when (ex is not OutOfMemoryException && !stoppingToken.IsCancellationRequested)
                {
                    LogFailed(ex, name);
                    error = ex.Message;
                }

                tasks.Set(new SmpPeriodicTask(name, interval, time.GetUtcNow(), error));
            }
            while (await timer.WaitForNextTickAsync(stoppingToken));
        }
        catch (Exception ex) when (ex is OperationCanceledException || (ex is not OutOfMemoryException && stoppingToken.IsCancellationRequested))
        {
            // the server stops: what fails then is not to fail the stop
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "The task '{Name}' failed")]
    private partial void LogFailed(Exception exception, string name);
}
