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

/// <summary>Reads and changes transport profiles.</summary>
public sealed class TransportProfileManager(SmpManagerServices services)
{
    /// <summary>Creates a transport profile.</summary>
    /// <exception cref="SmpConflictException">The ID is in use.</exception>
    public async Task<SmpTransportProfile> CreateAsync(string id, string name, bool isDeprecated = false, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(id);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        try
        {
            await using var db = await services.CreateContextAsync(cancellationToken);
            db.TransportProfiles.Add(new TransportProfileRow { Id = id, Name = name, IsDeprecated = isDeprecated });
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (ex.IsUniqueViolation())
        {
            await services.Auditor.AuditAsync(AuditActionType.Create, false, AuditObjectTypes.TransportProfile, id, "id-already-in-use");
            throw new SmpConflictException($"The transport profile '{id}' already exists");
        }

        await services.Auditor.AuditAsync(AuditActionType.Create, true, AuditObjectTypes.TransportProfile, id, name, isDeprecated);
        return new SmpTransportProfile(id, name, isDeprecated);
    }

    /// <summary>Changes a transport profile. Returns whether it is there.</summary>
    public async Task<bool> UpdateAsync(string id, string name, bool isDeprecated, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        await using var db = await services.CreateContextAsync(cancellationToken);
        var found = await db.TransportProfiles.Where(x => x.Id == id)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.Name, name).SetProperty(x => x.IsDeprecated, isDeprecated), cancellationToken) > 0;
        await services.Auditor.AuditAsync(AuditActionType.Modify, found, AuditObjectTypes.TransportProfile, "set-all", id, name, isDeprecated);
        return found;
    }

    /// <summary>Deletes a transport profile. Returns whether it was there.</summary>
    /// <exception cref="SmpConflictException">Endpoints use it.</exception>
    public async Task<bool> DeleteAsync(string id, CancellationToken cancellationToken = default)
    {
        await using var db = await services.CreateContextAsync(cancellationToken);
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await services.LockSharedEndpointDataAsync(db, cancellationToken);
        if (await db.Endpoints.AnyAsync(x => x.TransportProfile == id, cancellationToken))
        {
            await transaction.RollbackAsync(cancellationToken);
            await services.Auditor.AuditAsync(AuditActionType.Delete, false, AuditObjectTypes.TransportProfile, id, "in-use");
            throw new SmpConflictException($"The transport profile '{id}' is used by endpoints and can not be deleted");
        }

        var deleted = await db.TransportProfiles.Where(x => x.Id == id).ExecuteDeleteAsync(cancellationToken) > 0;
        await transaction.CommitAsync(CancellationToken.None);
        await services.Auditor.AuditAsync(AuditActionType.Delete, deleted, AuditObjectTypes.TransportProfile, id);
        return deleted;
    }

    /// <summary>All transport profiles, by ID.</summary>
    public async Task<IReadOnlyList<SmpTransportProfile>> GetAllAsync(CancellationToken cancellationToken = default)
    {
        await using var db = await services.CreateContextAsync(cancellationToken);
        return await db.TransportProfiles.OrderBy(x => x.Id).Select(x => new SmpTransportProfile(x.Id, x.Name, x.IsDeprecated)).ToListAsync(cancellationToken);
    }

    /// <summary>The transport profile of the ID, or <c>null</c>.</summary>
    public async Task<SmpTransportProfile?> GetAsync(string? id, CancellationToken cancellationToken = default)
    {
        await using var db = await services.CreateContextAsync(cancellationToken);
        return await db.TransportProfiles.Where(x => x.Id == id).Select(x => new SmpTransportProfile(x.Id, x.Name, x.IsDeprecated)).SingleOrDefaultAsync(cancellationToken);
    }
}
