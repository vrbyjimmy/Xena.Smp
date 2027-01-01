// Xena.Smp - .NET port of phoss-SMP (https://github.com/phax/phoss-smp). Copyright 2026-2027 Jakub Vrbata.
// Licensed under the Apache License, Version 2.0 (see LICENSE).

using Microsoft.EntityFrameworkCore;
using Xena.Smp.Audit;
using Xena.Smp.Data.Entities;

namespace Xena.Smp.Data.Managers;

/// <summary>The log levels that administrators set while the servers run; all nodes follow them.</summary>
public sealed class LogLevelManager(SmpManagerServices services)
{
    /// <summary>The levels by the start of the names of the loggers; the empty one is for all others.</summary>
    public async Task<IReadOnlyDictionary<string, string>> GetAsync(CancellationToken cancellationToken = default)
    {
        await using var db = await services.CreateContextAsync(cancellationToken);
        return await db.LogLevels.AsNoTracking().ToDictionaryAsync(l => l.Category, l => l.Level, StringComparer.OrdinalIgnoreCase, cancellationToken);
    }

    /// <summary>Sets a level, or removes it when <paramref name="level"/> is <c>null</c>: then that of the configuration counts again.</summary>
    public async Task SetAsync(string category, string? level, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(category);
        await using (var db = await services.CreateContextAsync(cancellationToken))
        {
            await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
            await db.LogLevels.Where(l => l.Category.ToLower() == EF.Parameter(category).ToLower()).ExecuteDeleteAsync(cancellationToken);
            if (level is not null)
            {
                // another node may set the same one now: the last one counts
                await db.Database.ExecuteSqlAsync($"INSERT INTO smp_log_level (category, level) VALUES ({category}, {level}) ON CONFLICT (category) DO UPDATE SET level = excluded.level", cancellationToken);
            }

            await transaction.CommitAsync(CancellationToken.None);
        }

        await services.Auditor.AuditAsync(AuditActionType.Execute, true, "set-log-level", category, level ?? "-");
    }
}
