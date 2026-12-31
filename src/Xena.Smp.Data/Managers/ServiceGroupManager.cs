// Xena.Smp - .NET port of phoss-SMP (https://github.com/phax/phoss-smp). Copyright 2026 Jakub Vrbata.
// Ports the JDBC managers of phoss-smp-backend-sql, Copyright Philip Helger and contributors.
// Licensed under the Apache License, Version 2.0 (see LICENSE).

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Xena.Smp.Audit;
using Xena.Smp.Data.Entities;
using Xena.Smp.Domain;
using Xena.Smp.Extensions;
using Xena.Smp.Hooks;
using Xena.Smp.Identifiers;
using Xena.Smp.Paging;

namespace Xena.Smp.Data.Managers;

/// <summary>Reads and changes service groups.</summary>
/// <remarks>
/// Identifiers are stored and found exactly as given: callers create them with the configured
/// <see cref="SmpIdentifierFactory"/>, which brings case-insensitive ones to lower case (as phoss-SMP).
/// </remarks>
public sealed partial class ServiceGroupManager(SmpManagerServices services)
{
    /// <summary>Sort column: the participant identifier (the default).</summary>
    public const string ColumnParticipantId = "participantid";

    /// <summary>Sort column: the ID of the owner.</summary>
    public const string ColumnOwner = "owner";

    /// <summary>
    /// Creates a service group, registering the participant in the SML first when asked. When the database fails after
    /// that, the registration is undone.
    /// </summary>
    /// <exception cref="SmpConflictException">The service group exists already.</exception>
    /// <exception cref="SmpSmlException">The SML refused the participant.</exception>
    public async Task<SmpServiceGroup> CreateAsync(
        string ownerId,
        ParticipantIdentifier participantId,
        string? extension = null,
        SgCustomPropertyList? customProperties = null,
        bool createInSml = false,
        CancellationToken cancellationToken = default)
    {
        var serviceGroup = new SmpServiceGroup(ownerId, participantId, extension, customProperties) { LastModified = services.UtcNow };
        var registered = false;
        try
        {
            await using var db = await services.CreateContextAsync(cancellationToken);
            if (await db.ServiceGroups.Of(participantId).AnyAsync(cancellationToken))
            {
                throw AlreadyExists(participantId);
            }

            if (createInSml)
            {
                // from here on nothing may be cancelled: the SML and the database have to agree
                cancellationToken.ThrowIfCancellationRequested();
                cancellationToken = CancellationToken.None;
                await services.RegistrationHook.CreateServiceGroupAsync(participantId, cancellationToken);
                registered = true;
            }

            db.ServiceGroups.Add(new ServiceGroupRow
            {
                ParticipantScheme = participantId.Scheme,
                ParticipantValue = participantId.Value,
                Extension = serviceGroup.Extensions.ToJsonString(),
                CustomProperties = SgCustomPropertyList.ToDatabaseString(customProperties),
                LastModified = serviceGroup.LastModified,
                Ownerships = [new OwnershipRow { UserName = ownerId }],
            });
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (Exception ex)
        {
            if (registered)
            {
                await UndoAsync(() => services.RegistrationHook.UndoCreateServiceGroupAsync(participantId, CancellationToken.None), participantId);
            }

            await services.Auditor.AuditAsync(AuditActionType.Create, false, AuditObjectTypes.ServiceGroup, participantId.UriEncoded, ownerId, extension, createInSml);
            if (ex is SmpServerException or OperationCanceledException)
            {
                throw;
            }

            throw ex switch
            {
                RegistrationHookException => new SmpSmlException($"Failed to create '{participantId.UriEncoded}' in SML", ex),
                DbUpdateException update when update.IsUniqueViolation() => AlreadyExists(participantId),
                _ when ex.IsInvalidValue() => new SmpBadRequestException("A value of the service group is too long or has an invalid character", ex),
                _ => new SmpInternalErrorException($"Error creating ServiceGroup '{participantId.UriEncoded}'", ex),
            };
        }

        await services.Auditor.AuditAsync(AuditActionType.Create, true, AuditObjectTypes.ServiceGroup, participantId.UriEncoded, ownerId, extension, createInSml);
        await services.NotifyAsync(l => l.ServiceGroupCreatedAsync(serviceGroup, createInSml));
        return serviceGroup;
    }

    /// <summary>Changes owner, extension and custom properties. Returns whether anything changed.</summary>
    /// <exception cref="SmpNotFoundException">The service group does not exist.</exception>
    public Task<bool> UpdateAsync(
        ParticipantIdentifier participantId,
        string newOwnerId,
        string? newExtension,
        SgCustomPropertyList? newCustomProperties,
        CancellationToken cancellationToken = default)
        => UpdateAsync(participantId, newOwnerId, newExtension, newCustomProperties, false, cancellationToken);

    /// <summary>
    /// Changes owner and extension, and the custom properties unless <paramref name="keepCustomProperties"/> (then
    /// <paramref name="newCustomProperties"/> is not used and concurrent changes of the properties are kept). Returns
    /// whether anything changed.
    /// </summary>
    /// <exception cref="SmpNotFoundException">The service group does not exist.</exception>
    public Task<bool> UpdateAsync(
        ParticipantIdentifier participantId,
        string newOwnerId,
        string? newExtension,
        SgCustomPropertyList? newCustomProperties,
        bool keepCustomProperties,
        CancellationToken cancellationToken = default)
        => UpdateAsync(participantId, newOwnerId, newExtension, newCustomProperties, keepCustomProperties, null, cancellationToken);

    /// <summary>
    /// <see cref="UpdateAsync(ParticipantIdentifier, string, string?, SgCustomPropertyList?, bool, CancellationToken)"/>,
    /// only while <paramref name="requiredOwnerId"/> (if given) owns the service group, checked in the same transaction.
    /// </summary>
    /// <exception cref="SmpNotFoundException">The service group does not exist.</exception>
    /// <exception cref="SmpUnauthorizedException">The service group is not of <paramref name="requiredOwnerId"/>.</exception>
    public async Task<bool> UpdateAsync(
        ParticipantIdentifier participantId,
        string newOwnerId,
        string? newExtension,
        SgCustomPropertyList? newCustomProperties,
        bool keepCustomProperties,
        string? requiredOwnerId,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(newOwnerId);
        var changed = false;
        try
        {
            await using var db = await services.CreateContextAsync(cancellationToken);
            await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
            await services.LockServiceGroupAsync(db, participantId, cancellationToken);
            var row = await db.ServiceGroups.Of(participantId).Include(x => x.Ownerships).SingleOrDefaultAsync(cancellationToken)
                ?? throw NotFound(participantId);
            if (requiredOwnerId is not null && !row.Ownerships.Exists(o => o.UserName == requiredOwnerId))
            {
                throw new SmpUnauthorizedException($"The service group '{participantId.UriEncoded}' is owned by another user");
            }

            if (row.Ownerships.Count != 1 || row.Ownerships[0].UserName != newOwnerId)
            {
                // the user is a part of the key, so the row is replaced
                db.Ownerships.RemoveRange(row.Ownerships.Where(o => o.UserName != newOwnerId));
                if (!row.Ownerships.Exists(o => o.UserName == newOwnerId))
                {
                    row.Ownerships.Add(new OwnershipRow { ParticipantScheme = participantId.Scheme, ParticipantValue = participantId.Value, UserName = newOwnerId });
                }

                changed = true;
            }

            var newExtensions = SmpExtensionList.Of(newExtension);
            if (!newExtensions.Equals(SmpExtensionList.Of(row.Extension)))
            {
                row.Extension = newExtensions.ToJsonString();
                changed = true;
            }

            var newProperties = SgCustomPropertyList.ToDatabaseString(newCustomProperties);
            if (!keepCustomProperties && newProperties != SgCustomPropertyList.ToDatabaseString(SgCustomPropertyList.FromDatabaseString(row.CustomProperties)))
            {
                row.CustomProperties = newProperties;
                changed = true;
            }

            if (changed)
            {
                row.LastModified = services.UtcNow;
                await db.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);
            }
        }
        catch (Exception ex)
        {
            await services.Auditor.AuditAsync(AuditActionType.Modify, false, AuditObjectTypes.ServiceGroup, "set-all", participantId.UriEncoded, newOwnerId, newExtension);
            if (ex is SmpServerException or OperationCanceledException)
            {
                throw;
            }

            throw new SmpInternalErrorException($"Failed to update ServiceGroup '{participantId.UriEncoded}'", ex);
        }

        await services.Auditor.AuditAsync(AuditActionType.Modify, true, AuditObjectTypes.ServiceGroup, "set-all", participantId.UriEncoded, newOwnerId, newExtension);
        if (changed)
        {
            await services.NotifyAsync(l => l.ServiceGroupUpdatedAsync(participantId));
        }

        return changed;
    }

    /// <summary>
    /// Changes the custom properties of a service group in one transaction: the change gets a copy of the current ones
    /// (empty if there are none) and returns the new ones. Concurrent changes wait for each other, so none is lost; an
    /// exception of the change rolls back. Returns the new properties and whether they differ from the old ones.
    /// </summary>
    /// <exception cref="SmpNotFoundException">The service group does not exist.</exception>
    public async Task<(SgCustomPropertyList Properties, bool Changed)> UpdateCustomPropertiesAsync(
        ParticipantIdentifier participantId,
        Func<SgCustomPropertyList, SgCustomPropertyList> change,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(participantId);
        ArgumentNullException.ThrowIfNull(change);
        SgCustomPropertyList properties;
        bool changed;
        try
        {
            await using var db = await services.CreateContextAsync(cancellationToken);
            await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
            await services.LockServiceGroupAsync(db, participantId, cancellationToken);
            var row = await db.ServiceGroups.Of(participantId).SingleOrDefaultAsync(cancellationToken)
                ?? throw NotFound(participantId);
            var old = SgCustomPropertyList.ToDatabaseString(SgCustomPropertyList.FromDatabaseString(row.CustomProperties));
            properties = change(SgCustomPropertyList.FromDatabaseString(row.CustomProperties) ?? new SgCustomPropertyList());
            var value = SgCustomPropertyList.ToDatabaseString(properties);
            changed = value != old;
            if (changed)
            {
                row.CustomProperties = value;
                row.LastModified = services.UtcNow;
                await db.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);
            }
        }
        catch (Exception ex)
        {
            await services.Auditor.AuditAsync(AuditActionType.Modify, false, AuditObjectTypes.ServiceGroup, "custom-properties", participantId.UriEncoded);
            if (ex is SmpServerException or OperationCanceledException)
            {
                throw;
            }

            throw ex switch
            {
                _ when ex.IsInvalidValue() => new SmpBadRequestException("A custom property has an invalid character", ex),
                _ => new SmpInternalErrorException($"Failed to update ServiceGroup '{participantId.UriEncoded}'", ex),
            };
        }

        if (changed)
        {
            await services.Auditor.AuditAsync(AuditActionType.Modify, true, AuditObjectTypes.ServiceGroup, "custom-properties", participantId.UriEncoded, SgCustomPropertyList.ToDatabaseString(properties));
            await services.NotifyAsync(l => l.ServiceGroupUpdatedAsync(participantId));
        }

        return (properties, changed);
    }

    /// <summary>
    /// Deletes a service group with its service information, redirects, business card and participant migrations,
    /// removing the participant from the SML first when asked.
    /// </summary>
    /// <exception cref="SmpNotFoundException">The service group does not exist.</exception>
    /// <exception cref="SmpSmlException">The SML refused.</exception>
    public async Task DeleteAsync(ParticipantIdentifier participantId, bool deleteInSml = false, CancellationToken cancellationToken = default)
    {
        var unregistered = false;
        var cardDeleted = false;
        try
        {
            await using var db = await services.CreateContextAsync(cancellationToken);
            await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
            await services.TouchExistingServiceGroupAsync(db, participantId, cancellationToken);
            if (deleteInSml)
            {
                // from here on nothing may be cancelled: the SML and the database have to agree
                cancellationToken.ThrowIfCancellationRequested();
                cancellationToken = CancellationToken.None;
                await services.RegistrationHook.DeleteServiceGroupAsync(participantId, cancellationToken);
                unregistered = true;
            }

            var pid = participantId.UriEncoded;
            await db.ServiceGroups.Of(participantId).ExecuteDeleteAsync(cancellationToken);
            cardDeleted = await db.BusinessEntities.Where(x => x.ParticipantId == pid).ExecuteDeleteAsync(cancellationToken) > 0;
            await db.ParticipantMigrations.Where(x => x.ParticipantId == pid).ExecuteDeleteAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        catch (Exception ex)
        {
            if (unregistered)
            {
                await UndoAsync(() => services.RegistrationHook.UndoDeleteServiceGroupAsync(participantId, CancellationToken.None), participantId);
            }

            await services.Auditor.AuditAsync(AuditActionType.Delete, false, AuditObjectTypes.ServiceGroup, participantId.UriEncoded, ex is SmpNotFoundException ? "no-such-id" : "database-error");
            if (ex is SmpServerException or OperationCanceledException)
            {
                throw;
            }

            throw ex switch
            {
                RegistrationHookException => new SmpSmlException($"Failed to delete '{participantId.UriEncoded}' in SML", ex),
                _ => new SmpInternalErrorException($"Failed to delete ServiceGroup '{participantId.UriEncoded}'", ex),
            };
        }

        await services.Auditor.AuditAsync(AuditActionType.Delete, true, AuditObjectTypes.ServiceGroup, participantId.UriEncoded, deleteInSml);
        if (cardDeleted)
        {
            await services.Auditor.AuditAsync(AuditActionType.Delete, true, AuditObjectTypes.BusinessCard, participantId.UriEncoded);
            await services.NotifyAsync(l => l.BusinessCardDeletedAsync(participantId, true));
        }

        await services.NotifyAsync(l => l.ServiceGroupDeletedAsync(participantId, deleteInSml));
    }

    /// <summary>The service group of the participant, or <c>null</c>.</summary>
    public async Task<SmpServiceGroup?> GetAsync(ParticipantIdentifier? participantId, CancellationToken cancellationToken = default)
    {
        if (participantId is null)
        {
            return null;
        }

        await using var db = await services.CreateContextAsync(cancellationToken);
        var row = await db.ServiceGroups.AsNoTracking().Of(participantId).Include(x => x.Ownerships).SingleOrDefaultAsync(cancellationToken);
        return row is null ? null : ToDomain(row);
    }

    /// <summary>Whether the service group exists.</summary>
    public async Task<bool> ContainsAsync(ParticipantIdentifier? participantId, CancellationToken cancellationToken = default)
    {
        if (participantId is null)
        {
            return false;
        }

        await using var db = await services.CreateContextAsync(cancellationToken);
        return await db.ServiceGroups.Of(participantId).AnyAsync(cancellationToken);
    }

    /// <summary>All service groups, by participant identifier.</summary>
    public async Task<IReadOnlyList<SmpServiceGroup>> GetAllAsync(CancellationToken cancellationToken = default)
        => (await GetPageAsync(new PagingSpec(0, int.MaxValue), null, SmpServiceGroupFilter.All, cancellationToken)).Items;

    /// <summary>All service groups of an owner, by participant identifier.</summary>
    public async Task<IReadOnlyList<SmpServiceGroup>> GetAllOfOwnerAsync(string ownerId, CancellationToken cancellationToken = default)
    {
        await using var db = await services.CreateContextAsync(cancellationToken);
        var rows = await db.ServiceGroups.AsNoTracking().Include(x => x.Ownerships)
            .Where(x => x.Ownerships.Any(o => o.UserName == ownerId))
            .OrderBy(x => x.ParticipantScheme).ThenBy(x => x.ParticipantValue)
            .ToListAsync(cancellationToken);
        return rows.ConvertAll(ToDomain);
    }

    /// <summary>The number of service groups of an owner.</summary>
    public async Task<int> GetCountOfOwnerAsync(string ownerId, CancellationToken cancellationToken = default)
    {
        await using var db = await services.CreateContextAsync(cancellationToken);
        return await db.Ownerships.CountAsync(o => o.UserName == ownerId, cancellationToken);
    }

    /// <summary>The number of all service groups.</summary>
    public async Task<long> GetCountAsync(CancellationToken cancellationToken = default)
    {
        await using var db = await services.CreateContextAsync(cancellationToken);
        return await db.ServiceGroups.LongCountAsync(cancellationToken);
    }

    /// <summary>
    /// One page of the service groups whose participant identifier contains the search text (ignoring case).
    /// </summary>
    public async Task<PagedResult<SmpServiceGroup>> GetPageAsync(
        PagingSpec paging,
        string? searchText = null,
        SmpServiceGroupFilter filter = SmpServiceGroupFilter.All,
        CancellationToken cancellationToken = default)
    {
        await using var db = await services.CreateContextAsync(cancellationToken);
        var query = db.ServiceGroups.AsNoTracking();
        if (QueryHelper.ContainsPattern(searchText) is { } pattern)
        {
            query = query.Where(x => EF.Functions.ILike(x.ParticipantScheme + SmpIdentifierHelper.UrlSchemeValueSeparator + x.ParticipantValue, pattern, QueryHelper.Escape));
        }

        query = filter switch
        {
            SmpServiceGroupFilter.NoBusinessCard => query.Where(x => !db.BusinessEntities.Any(
                b => b.ParticipantId == x.ParticipantScheme + SmpIdentifierHelper.UrlSchemeValueSeparator + x.ParticipantValue)),
            SmpServiceGroupFilter.NoBlockingMigration => query.Where(x => !db.ParticipantMigrations.Any(
                m => m.ParticipantId == x.ParticipantScheme + SmpIdentifierHelper.UrlSchemeValueSeparator + x.ParticipantValue &&
                     m.Direction == OutboundId && m.State == InProgressId)),
            _ => query,
        };

        var total = await query.LongCountAsync(cancellationToken);
        if (paging.IsEmptyPage || total == 0)
        {
            return new PagedResult<SmpServiceGroup>([], total);
        }

        IOrderedQueryable<ServiceGroupRow> ordered = paging.SortColumn == ColumnOwner
            ? paging.Descending
                ? query.OrderByDescending(x => x.Ownerships.Min(o => o.UserName)).ThenBy(x => x.ParticipantScheme).ThenBy(x => x.ParticipantValue)
                : query.OrderBy(x => x.Ownerships.Min(o => o.UserName)).ThenBy(x => x.ParticipantScheme).ThenBy(x => x.ParticipantValue)
            : paging.Descending
                ? query.OrderByDescending(x => x.ParticipantScheme).ThenByDescending(x => x.ParticipantValue)
                : query.OrderBy(x => x.ParticipantScheme).ThenBy(x => x.ParticipantValue);
        var rows = await ordered.Skip(paging.Skip).Take(paging.Take).Include(x => x.Ownerships).ToListAsync(cancellationToken);
        return new PagedResult<SmpServiceGroup>(rows.ConvertAll(ToDomain), total);
    }

    private static readonly string OutboundId = ParticipantMigrationDirection.Outbound.GetId();
    private static readonly string InProgressId = ParticipantMigrationState.InProgress.GetId();

    private static SmpServiceGroup ToDomain(ServiceGroupRow row) => new(
        // a service group without an owner is nobody's; phoss-SMP would hide it
        row.Ownerships.Count > 0 ? row.Ownerships[0].UserName : SmpDbAuditor.SystemUserId,
        new ParticipantIdentifier(row.ParticipantScheme, row.ParticipantValue),
        row.Extension,
        SgCustomPropertyList.FromDatabaseString(row.CustomProperties)) { LastModified = row.LastModified };

    private static SmpNotFoundException NotFound(ParticipantIdentifier id) => new($"The service group with ID {id.UriEncoded} does not exist!");

    private static SmpConflictException AlreadyExists(ParticipantIdentifier id) => new($"The service group with ID {id.UriEncoded} already exists!");

    private async Task UndoAsync(Func<Task> undo, ParticipantIdentifier participantId)
    {
        try
        {
            await undo();
        }
        catch (Exception ex)
        {
            LogUndoFailed(services.Logger, ex, participantId.UriEncoded);
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Failed to undo the SML change of {ParticipantId}; the SML and this SMP differ now")]
    private static partial void LogUndoFailed(ILogger logger, Exception exception, string participantId);
}
