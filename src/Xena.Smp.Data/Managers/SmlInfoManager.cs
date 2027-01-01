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

/// <summary>Reads and changes the known SMLs.</summary>
public sealed class SmlInfoManager(SmpManagerServices services, SettingsManager settings)
{
    /// <summary>Creates an SML with a new ID.</summary>
    public async Task<SmlInfo> CreateAsync(SmlInfo info, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(info);
        var created = info with { Id = Guid.NewGuid().ToString() };
        await using var db = await services.CreateContextAsync(cancellationToken);
        db.SmlInfos.Add(ToRow(created));
        await db.SaveChangesAsync(cancellationToken);
        await services.Auditor.AuditAsync(AuditActionType.Create, true, AuditObjectTypes.SmlInfo, Details(created));
        return created;
    }

    /// <summary>The version of an SML, which changes with every value of it.</summary>
    public static string GetVersion(SmlInfo info)
    {
        ArgumentNullException.ThrowIfNull(info);
        return SmpRecordVersion.Of([], info.DisplayName, info.DnsZone, info.ManagementServiceUrl, info.UrlSuffixManageSmp, info.UrlSuffixManageParticipant, info.ClientCertificateRequired ? "1" : "0");
    }

    /// <summary>Changes an SML. Returns whether it is there.</summary>
    public async Task<bool> UpdateAsync(SmlInfo info, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(info);
        bool found;
        await using (var db = await services.CreateContextAsync(cancellationToken))
        {
            found = await UpdateAsync(db, info, cancellationToken);
        }

        await AuditUpdatedAsync(info, found);
        return found;
    }

    /// <summary>As <see cref="UpdateAsync(SmlInfo, CancellationToken)"/>, if the SML still has the version.</summary>
    /// <exception cref="SmpOutdatedException">It was changed since.</exception>
    public async Task<bool> UpdateVersionAsync(SmlInfo info, string version, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(info);
        bool found;
        await using (var db = await services.CreateContextAsync(cancellationToken))
        {
            await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
            var rows = await db.SmlInfos.FromSql($"SELECT * FROM smp_sml_info WHERE id = {info.Id} FOR UPDATE").AsNoTracking().ToListAsync(cancellationToken);
            if (rows.Count > 0)
            {
                SmpRecordVersion.Check(GetVersion(ToDomain(rows[0])), version);
            }

            found = await UpdateAsync(db, info, cancellationToken);
            await transaction.CommitAsync(CancellationToken.None);
        }

        await AuditUpdatedAsync(info, found);
        return found;
    }

    private Task AuditUpdatedAsync(SmlInfo info, bool found) => services.Auditor.AuditAsync(AuditActionType.Modify, found, AuditObjectTypes.SmlInfo, ["set-all", .. Details(info)]);

    private static async Task<bool> UpdateAsync(SmpDbContext db, SmlInfo info, CancellationToken cancellationToken)
    {
        return await db.SmlInfos.Where(x => x.Id == info.Id).ExecuteUpdateAsync(
            s => s.SetProperty(x => x.DisplayName, info.DisplayName)
                .SetProperty(x => x.DnsZone, info.DnsZone)
                .SetProperty(x => x.ServiceUrl, info.ManagementServiceUrl)
                .SetProperty(x => x.ManageSmp, info.UrlSuffixManageSmp)
                .SetProperty(x => x.ManageParticipant, info.UrlSuffixManageParticipant)
                .SetProperty(x => x.ClientCertificateRequired, info.ClientCertificateRequired),
            cancellationToken) > 0;
    }

    /// <summary>Deletes an SML. Returns whether it was there.</summary>
    /// <exception cref="SmpConflictException">It is the one selected in the settings.</exception>
    public async Task<bool> DeleteAsync(string id, CancellationToken cancellationToken = default)
    {
        bool isSelected;
        var deleted = false;
        await using (var db = await services.CreateContextAsync(cancellationToken))
        await using (var transaction = await db.Database.BeginTransactionAsync(cancellationToken))
        {
            // also the one of the configuration, as long as nothing else is stored
            isSelected = (await settings.GetLockedAsync(db, cancellationToken)).SmlInfoId == id;
            if (!isSelected)
            {
                deleted = await db.SmlInfos.Where(x => x.Id == id).ExecuteDeleteAsync(cancellationToken) > 0;
                await transaction.CommitAsync(CancellationToken.None);
            }
        }

        if (isSelected)
        {
            await services.Auditor.AuditAsync(AuditActionType.Delete, false, AuditObjectTypes.SmlInfo, id, "in-use");
            throw new SmpConflictException("The SML is selected in the settings and can not be deleted");
        }

        await services.Auditor.AuditAsync(AuditActionType.Delete, deleted, AuditObjectTypes.SmlInfo, id);
        return deleted;
    }

    /// <summary>All SMLs, by name.</summary>
    public async Task<IReadOnlyList<SmlInfo>> GetAllAsync(CancellationToken cancellationToken = default)
    {
        await using var db = await services.CreateContextAsync(cancellationToken);
        return (await db.SmlInfos.AsNoTracking().OrderBy(x => x.DisplayName).ThenBy(x => x.Id).ToListAsync(cancellationToken)).ConvertAll(ToDomain);
    }

    /// <summary>The SML of the ID, or <c>null</c>.</summary>
    public async Task<SmlInfo?> GetAsync(string? id, CancellationToken cancellationToken = default)
    {
        await using var db = await services.CreateContextAsync(cancellationToken);
        return await db.SmlInfos.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, cancellationToken) is { } row ? ToDomain(row) : null;
    }

    internal static SmlInfoRow ToRow(SmlInfo info) => new()
    {
        Id = info.Id,
        DisplayName = info.DisplayName,
        DnsZone = info.DnsZone,
        ServiceUrl = info.ManagementServiceUrl,
        ManageSmp = info.UrlSuffixManageSmp,
        ManageParticipant = info.UrlSuffixManageParticipant,
        ClientCertificateRequired = info.ClientCertificateRequired,
    };

    private static SmlInfo ToDomain(SmlInfoRow row)
        => new(row.Id, row.DisplayName, row.DnsZone, row.ServiceUrl, row.ManageSmp, row.ManageParticipant, row.ClientCertificateRequired);

    private static object?[] Details(SmlInfo info)
        => [info.Id, info.DisplayName, info.DnsZone, info.ManagementServiceUrl, info.UrlSuffixManageSmp, info.UrlSuffixManageParticipant, info.ClientCertificateRequired];
}
