// Xena.Smp - .NET port of phoss-SMP (https://github.com/phax/phoss-smp). Copyright 2026-2027 Jakub Vrbata.
// Ports the JDBC managers of phoss-smp-backend-sql, Copyright Philip Helger and contributors.
// Licensed under the Apache License, Version 2.0 (see LICENSE).

using Microsoft.EntityFrameworkCore;
using Xena.Smp.Audit;
using Xena.Smp.Data.Entities;
using Xena.Smp.Domain;
using Xena.Smp.Identifiers;
using Xena.Smp.Paging;

namespace Xena.Smp.Data.Managers;

/// <summary>Reads and changes the settings of the SMP.</summary>
public sealed class SettingsManager(SmpManagerServices services, SmpSettingsDefaults defaults)
{
    /// <summary>The settings; what was never saved has its default.</summary>
    public async Task<SmpSettings> GetAsync(CancellationToken cancellationToken = default)
    {
        await using var db = await services.CreateContextAsync(cancellationToken);
        return SmpSettings.FromDictionary(await db.Settings.ToDictionaryAsync(x => x.Id, x => x.Value, cancellationToken), defaults.Settings);
    }

    /// <summary>The settings in the transaction of <paramref name="db"/>; nobody changes them until it ends.</summary>
    internal async Task<SmpSettings> GetLockedAsync(SmpDbContext db, CancellationToken cancellationToken)
    {
        await db.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock({SmpClusterLock.Settings})", cancellationToken);
        return SmpSettings.FromDictionary(await db.Settings.ToDictionaryAsync(x => x.Id, x => x.Value, cancellationToken), defaults.Settings);
    }

    /// <summary>The version of the settings, for <see cref="UpdateAsync"/>.</summary>
    public static string GetVersion(SmpSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        return SmpRecordVersion.Of(settings.ToDictionary().Select(x => $"{x.Key}={x.Value}"));
    }

    /// <summary>
    /// Saves all settings, with a <paramref name="version"/> only when they still have it. Returns whether anything changed.
    /// </summary>
    /// <exception cref="SmpOutdatedException">They were changed since.</exception>
    public async Task<bool> UpdateAsync(SmpSettings settings, string? version = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(settings);
        var values = settings.ToDictionary();
        await using var db = await services.CreateContextAsync(cancellationToken);
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await db.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock({SmpClusterLock.Settings})", cancellationToken);
        var rows = await db.Settings.Where(x => values.Keys.Contains(x.Id)).ToDictionaryAsync(x => x.Id, cancellationToken);
        if (version is not null)
        {
            SmpRecordVersion.Check(GetVersion(SmpSettings.FromDictionary(rows.ToDictionary(x => x.Key, x => x.Value.Value), defaults.Settings)), version);
        }

        foreach (var (key, value) in values)
        {
            if (rows.TryGetValue(key, out var row))
            {
                row.Value = value;
            }
            else
            {
                db.Settings.Add(new SettingRow { Id = key, Value = value });
            }
        }

        var changed = await db.SaveChangesAsync(cancellationToken) > 0;
        await transaction.CommitAsync(CancellationToken.None);
        if (changed)
        {
            await services.Auditor.AuditAsync(AuditActionType.Modify, true, AuditObjectTypes.Settings, ["set-all", .. values.Values]);
            await services.NotifyAsync(l => l.SettingsChangedAsync());
        }

        return changed;
    }
}
