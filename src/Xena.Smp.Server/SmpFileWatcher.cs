// Xena.Smp - .NET port of phoss-SMP (https://github.com/phax/phoss-smp). Copyright 2026-2027 Jakub Vrbata.
// Licensed under the Apache License, Version 2.0 (see LICENSE).

using Microsoft.Extensions.Logging;

namespace Xena.Smp.Server;

/// <summary>
/// Loads the certificates and the names of identifiers again when their files were replaced, on every node for itself:
/// a new certificate needs no restart. It looks for itself, as changes of mounted files, such as secrets of Kubernetes,
/// are not told by the system.
/// </summary>
public sealed class SmpFileWatcher(SmpCertificateStores stores, SmpIdentifierNames names, SmpPeriodicTasks tasks, TimeProvider time, ILogger<SmpFileWatcher> logger)
    : SmpPeriodicService("Look for replaced files of certificates and names", TimeSpan.FromMinutes(1), tasks, time, logger)
{
    /// <inheritdoc/>
    protected override Task RunAsync(CancellationToken cancellationToken)
    {
        stores.ReloadIfChanged();
        names.ReloadIfChanged();
        return Task.CompletedTask;
    }
}
