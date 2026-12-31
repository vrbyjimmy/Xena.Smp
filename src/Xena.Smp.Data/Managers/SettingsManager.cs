// Xena.Smp - .NET port of phoss-SMP (https://github.com/phax/phoss-smp). Copyright 2026 Jakub Vrbata.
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

    /// <summary>Saves all settings. Returns whether anything changed.</summary>
    public async Task<bool> UpdateAsync(SmpSettings settings, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(settings);
        var values = settings.ToDictionary();
        await using var db = await services.CreateContextAsync(cancellationToken);
        var rows = await db.Settings.Where(x => values.Keys.Contains(x.Id)).ToDictionaryAsync(x => x.Id, cancellationToken);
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
        if (changed)
        {
            await services.Auditor.AuditAsync(AuditActionType.Modify, true, AuditObjectTypes.Settings, ["set-all", .. values.Values]);
            await services.NotifyAsync(l => l.SettingsChangedAsync());
        }

        return changed;
    }
}
