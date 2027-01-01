// Xena.Smp - .NET port of phoss-SMP (https://github.com/phax/phoss-smp). Copyright 2026 Jakub Vrbata.
// Licensed under the Apache License, Version 2.0 (see LICENSE).
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Xena.Smp.Server;

/// <summary>
/// Loads the certificates and the names of identifiers again when their files were replaced, on every node for itself:
/// a new certificate needs no restart.
/// </summary>
public sealed partial class SmpFileWatcher(SmpCertificateStores stores, SmpIdentifierNames names, TimeProvider time, ILogger<SmpFileWatcher> logger) : BackgroundService
{
    // changes of mounted files, as secrets of Kubernetes, are not told by the system
    private static readonly TimeSpan Interval = TimeSpan.FromMinutes(1);

    /// <inheritdoc/>
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Interval, time);
        try
        {
            while (await timer.WaitForNextTickAsync(stoppingToken))
            {
                try
                {
                    stores.ReloadIfChanged();
                    names.ReloadIfChanged();
                }
                catch (Exception ex) when (ex is not OutOfMemoryException)
                {
                    LogFailed(ex);
                }
            }
        }
        catch (OperationCanceledException)
        {
            // the server stops
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Looking for changed files failed")]
    private partial void LogFailed(Exception exception);
}
