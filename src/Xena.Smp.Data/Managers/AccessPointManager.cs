// Xena.Smp - .NET port of phoss-SMP (https://github.com/phax/phoss-smp). Copyright 2026-2027 Jakub Vrbata.
// Ports the JDBC managers of phoss-smp-backend-sql, Copyright Philip Helger and contributors.
// Licensed under the Apache License, Version 2.0 (see LICENSE).

using Microsoft.EntityFrameworkCore;
using Xena.Smp.Audit;
using Xena.Smp.Data.Entities;
using Xena.Smp.Domain;
using Xena.Smp.Paging;

namespace Xena.Smp.Data.Managers;

/// <summary>
/// Reads and changes Access Points. A change of the URL or certificate is effective at once for all endpoints that
/// reference the Access Point.
/// </summary>
public sealed class AccessPointManager(SmpManagerServices services, ServiceInformationManager serviceInformation)
{
    /// <summary>Sort column: the name (the default).</summary>
    public const string ColumnName = "name";

    /// <summary>Sort column: the endpoint URL.</summary>
    public const string ColumnEndpointReference = "endpointreference";

    /// <summary>Creates an Access Point.</summary>
    /// <exception cref="SmpBadRequestException">The name or the URL is invalid.</exception>
    /// <exception cref="SmpConflictException">The name is in use (ignoring case).</exception>
    public async Task<SmpAccessPoint> CreateAsync(string name, string? endpointReference, string? certificate, CancellationToken cancellationToken = default)
    {
        Check(name, endpointReference);
        await using var db = await services.CreateContextAsync(cancellationToken);
        await using var transaction = await BeginChangeAsync(db, cancellationToken);
        if (await FindByNameAsync(db, name, cancellationToken) is not null)
        {
            // the audit takes a connection of its own: the lock and this connection are given back first
            await transaction.RollbackAsync(cancellationToken);
            await services.Auditor.AuditAsync(AuditActionType.Create, false, AuditObjectTypes.AccessPoint, "name-already-in-use", name);
            throw NameInUse(name);
        }

        var row = new AccessPointRow { Id = SmpAccessPointHelper.CreateUniqueId(), Name = name, EndpointReference = endpointReference, Certificate = certificate };
        db.AccessPoints.Add(row);
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(CancellationToken.None);
        await services.Auditor.AuditAsync(AuditActionType.Create, true, AuditObjectTypes.AccessPoint, row.Id, name, endpointReference);
        return ToDomain(row);
    }

    /// <summary>Changes an Access Point. Returns whether anything changed.</summary>
    /// <exception cref="SmpNotFoundException">There is no such Access Point.</exception>
    /// <exception cref="SmpBadRequestException">The name or the URL is invalid.</exception>
    /// <exception cref="SmpConflictException">The name is in use by another Access Point (ignoring case).</exception>
    public Task<bool> UpdateAsync(string id, string name, string? endpointReference, string? certificate, CancellationToken cancellationToken = default)
        => UpdateCoreAsync(id, null, name, endpointReference, certificate, cancellationToken);

    /// <summary>The version of an Access Point, which changes with every value of it.</summary>
    public static string GetVersion(SmpAccessPoint accessPoint)
    {
        ArgumentNullException.ThrowIfNull(accessPoint);
        return SmpRecordVersion.Of([], accessPoint.Name, accessPoint.EndpointReference, accessPoint.Certificate);
    }

    /// <summary>As <see cref="UpdateAsync"/>, if the Access Point still has the version.</summary>
    /// <exception cref="SmpOutdatedException">It was changed since.</exception>
    /// <inheritdoc cref="UpdateAsync"/>
    public Task<bool> UpdateVersionAsync(string id, string version, string name, string? endpointReference, string? certificate, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(version);
        return UpdateCoreAsync(id, version, name, endpointReference, certificate, cancellationToken);
    }

    private async Task<bool> UpdateCoreAsync(string id, string? version, string name, string? endpointReference, string? certificate, CancellationToken cancellationToken)
    {
        Check(name, endpointReference);
        bool dataChanged;
        await using (var db = await services.CreateContextAsync(cancellationToken))
        {
            await using var transaction = await BeginChangeAsync(db, cancellationToken);
            var row = await db.AccessPoints.SingleOrDefaultAsync(x => x.Id == id, cancellationToken);
            if (row is null)
            {
                await transaction.RollbackAsync(cancellationToken);
                await services.Auditor.AuditAsync(AuditActionType.Modify, false, AuditObjectTypes.AccessPoint, "set-all", id, "no-such-id");
                throw NotFound(id);
            }

            if (version is not null)
            {
                SmpRecordVersion.Check(GetVersion(ToDomain(row)), version);
            }

            if (await FindByNameAsync(db, name, cancellationToken) is { } other && other.Id != id)
            {
                await transaction.RollbackAsync(cancellationToken);
                await services.Auditor.AuditAsync(AuditActionType.Modify, false, AuditObjectTypes.AccessPoint, "set-all", id, "name-already-in-use", name);
                throw NameInUse(name);
            }

            dataChanged = row.EndpointReference != endpointReference || row.Certificate != certificate;
            if (!dataChanged && row.Name == name)
            {
                return false;
            }

            row.Name = name;
            row.EndpointReference = endpointReference;
            row.Certificate = certificate;
            if (dataChanged)
            {
                // the metadata of every service group using the Access Point changes with it
                await serviceInformation.UpdateAndTouchAsync(db, db.Endpoints.Where(x => x.AccessPointId == id), _ => Task.FromResult(0), cancellationToken);
            }

            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(CancellationToken.None);
        }

        await services.Auditor.AuditAsync(AuditActionType.Modify, true, AuditObjectTypes.AccessPoint, "set-all", id, name, endpointReference);
        if (dataChanged)
        {
            await services.NotifyAsync(l => l.EndpointsChangedAsync());
        }

        return true;
    }

    /// <summary>Deletes an Access Point. Returns whether it was there.</summary>
    /// <exception cref="SmpConflictException">Endpoints reference it.</exception>
    public async Task<bool> DeleteAsync(string id, CancellationToken cancellationToken = default)
    {
        int deleted;
        await using (var db = await services.CreateContextAsync(cancellationToken))
        {
            // no endpoint is saved while the lock is held, so that none can start to use the Access Point after the check
            await using var transaction = await BeginChangeAsync(db, cancellationToken);
            if (await db.Endpoints.AnyAsync(x => x.AccessPointId == id, cancellationToken))
            {
                await transaction.RollbackAsync(cancellationToken);
                await services.Auditor.AuditAsync(AuditActionType.Delete, false, AuditObjectTypes.AccessPoint, id, "in-use");
                throw new SmpConflictException("The Access Point is used by endpoints and can not be deleted");
            }

            deleted = await db.AccessPoints.Where(x => x.Id == id).ExecuteDeleteAsync(cancellationToken);
            await transaction.CommitAsync(CancellationToken.None);
        }

        await (deleted > 0
            ? services.Auditor.AuditAsync(AuditActionType.Delete, true, AuditObjectTypes.AccessPoint, id)
            : services.Auditor.AuditAsync(AuditActionType.Delete, false, AuditObjectTypes.AccessPoint, id, "no-such-id"));
        return deleted > 0;
    }

    /// <summary>The Access Point of the ID, or <c>null</c>.</summary>
    public async Task<SmpAccessPoint?> GetAsync(string? id, CancellationToken cancellationToken = default)
    {
        await using var db = await services.CreateContextAsync(cancellationToken);
        var row = string.IsNullOrEmpty(id) ? null : await db.AccessPoints.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, cancellationToken);
        return row is null ? null : ToDomain(row);
    }

    /// <summary>The Access Point of the name (ignoring case and outer spaces), or <c>null</c>.</summary>
    public async Task<SmpAccessPoint?> GetByNameAsync(string? name, CancellationToken cancellationToken = default)
    {
        await using var db = await services.CreateContextAsync(cancellationToken);
        var row = string.IsNullOrWhiteSpace(name) ? null : await FindByNameAsync(db, name, cancellationToken);
        return row is null ? null : ToDomain(row);
    }

    /// <summary>All Access Points, by name.</summary>
    public async Task<IReadOnlyList<SmpAccessPoint>> GetAllAsync(CancellationToken cancellationToken = default)
        => (await GetPageAsync(new PagingSpec(0, int.MaxValue), null, cancellationToken)).Items;

    /// <summary>One page of the Access Points whose name or URL contains the search text (ignoring case).</summary>
    public async Task<PagedResult<SmpAccessPoint>> GetPageAsync(PagingSpec paging, string? searchText = null, CancellationToken cancellationToken = default)
    {
        await using var db = await services.CreateContextAsync(cancellationToken);
        var query = db.AccessPoints.AsNoTracking();
        if (QueryHelper.ContainsPattern(searchText) is { } pattern)
        {
            query = query.Where(x => EF.Functions.ILike(x.Name, pattern, QueryHelper.Escape) || EF.Functions.ILike(x.EndpointReference!, pattern, QueryHelper.Escape));
        }

        var total = await query.LongCountAsync(cancellationToken);
        if (paging.IsEmptyPage || total == 0)
        {
            return new PagedResult<SmpAccessPoint>([], total);
        }

        var ordered = (paging.SortColumn == ColumnEndpointReference, paging.Descending) switch
        {
            (true, false) => query.OrderBy(x => x.EndpointReference).ThenBy(x => x.Name.ToLower()),
            (true, true) => query.OrderByDescending(x => x.EndpointReference).ThenBy(x => x.Name.ToLower()),
            (false, false) => query.OrderBy(x => x.Name.ToLower()),
            (false, true) => query.OrderByDescending(x => x.Name.ToLower()),
        };
        var rows = await ordered.Skip(paging.Skip).Take(paging.Take).ToListAsync(cancellationToken);
        return new PagedResult<SmpAccessPoint>(rows.ConvertAll(ToDomain), total);
    }

    internal static SmpAccessPoint ToDomain(AccessPointRow row) => new(row.Id, row.Name, row.EndpointReference, row.Certificate);

    private static Task<AccessPointRow?> FindByNameAsync(SmpDbContext db, string name, CancellationToken cancellationToken)
    {
        var key = SmpAccessPointHelper.CreateNameLookupKey(name);
        return db.AccessPoints.AsNoTracking().FirstOrDefaultAsync(x => x.Name.ToLower() == key, cancellationToken);
    }

    /// <summary>
    /// Starts a transaction in which no other one changes an Access Point. A name needs it: the unique index of phoss-SMP tells upper and lower
    /// case apart, the names must not.
    /// </summary>
    private async Task<Microsoft.EntityFrameworkCore.Storage.IDbContextTransaction> BeginChangeAsync(SmpDbContext db, CancellationToken cancellationToken)
    {
        // it changes the service groups of all endpoints that use the Access Point
        db.Database.SetCommandTimeout(0);
        var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await services.LockSharedEndpointDataAsync(db, cancellationToken);
        return transaction;
    }

    private static void Check(string name, string? endpointReference)
    {
        if (!SmpAccessPointHelper.IsValidName(name))
        {
            throw new SmpBadRequestException($"The Access Point name '{name}' is invalid");
        }

        if (endpointReference?.Length > ServiceInformationManager.EndpointReferenceMaxLength)
        {
            throw new SmpBadRequestException($"The URL may have at most {ServiceInformationManager.EndpointReferenceMaxLength} characters");
        }
    }

    private static SmpConflictException NameInUse(string name) => new($"The Access Point name '{name}' is already in use");

    private static SmpNotFoundException NotFound(string id) => new($"The Access Point with ID '{id}' does not exist");
}
