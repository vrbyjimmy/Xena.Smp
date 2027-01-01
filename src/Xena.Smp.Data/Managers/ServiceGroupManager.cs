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
    public Task<SmpServiceGroup> CreateAsync(
        string ownerId,
        ParticipantIdentifier participantId,
        string? extension = null,
        SgCustomPropertyList? customProperties = null,
        bool createInSml = false,
        CancellationToken cancellationToken = default)
        => CreateCoreAsync(ownerId, participantId, extension, customProperties, null, createInSml, cancellationToken);

    /// <summary>
    /// Creates a service group with everything below it in one transaction, as <see cref="ReplaceAsync"/> replaces one:
    /// when anything fails, nothing of it stays, the registration in the SML included.
    /// </summary>
    /// <exception cref="SmpConflictException">The service group exists already.</exception>
    /// <exception cref="SmpSmlException">The SML refused the participant.</exception>
    /// <exception cref="SmpBadRequestException">A value can not be saved.</exception>
    public Task<SmpServiceGroup> CreateCompleteAsync(
        SmpServiceGroup serviceGroup,
        IEnumerable<SmpServiceInformation> serviceInformation,
        IEnumerable<SmpRedirect> redirects,
        SmpBusinessCard? businessCard,
        bool createInSml = false,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(serviceGroup);
        var content = Content.Of(serviceGroup.ParticipantId, serviceInformation, redirects, businessCard);
        return CreateCoreAsync(
            serviceGroup.OwnerId, serviceGroup.ParticipantId, serviceGroup.Extensions.ToJsonString(), serviceGroup.CustomProperties, content, createInSml, cancellationToken);
    }

    private async Task<SmpServiceGroup> CreateCoreAsync(
        string ownerId,
        ParticipantIdentifier participantId,
        string? extension,
        SgCustomPropertyList? customProperties,
        Content? content,
        bool createInSml,
        CancellationToken cancellationToken)
    {
        var serviceGroup = new SmpServiceGroup(ownerId, participantId, extension, customProperties) { LastModified = services.UtcNow };
        Func<Task>? undo = null;
        IRegistration? registration = null;
        try
        {
            registration = createInSml ? await services.RegistrationHook.PrepareAsync(cancellationToken) : null;
            await using var db = await services.CreateContextAsync(cancellationToken);
            await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
            if (registration is not null)
            {
                await LockForSmlAsync(db, participantId, cancellationToken);
            }

            if (await db.ServiceGroups.Of(participantId).AnyAsync(cancellationToken))
            {
                throw AlreadyExists(participantId);
            }

            if (registration is not null)
            {
                // from here on nothing may be cancelled: the SML and the database have to agree
                cancellationToken.ThrowIfCancellationRequested();
                cancellationToken = CancellationToken.None;
                undo = await registration.CreateServiceGroupAsync(participantId, cancellationToken);
            }

            if (content is not null)
            {
                // the import is no interactive call: it waits for a bulk change as long as that takes
                db.Database.SetCommandTimeout(0);
                await services.LockForSavingEndpointsAsync(db, cancellationToken);
            }

            db.ServiceGroups.Add(ToRow(serviceGroup));
            if (content is not null)
            {
                await content.AddToAsync(db, cancellationToken);
            }

            if (content?.BusinessCard is not null)
            {
                // a card may be left from a service group that was deleted without it
                await db.BusinessEntities.Where(x => x.ParticipantId == participantId.UriEncoded).ExecuteDeleteAsync(cancellationToken);
            }

            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(CancellationToken.None);
        }
        catch (Exception ex)
        {
            if (undo is not null)
            {
                await UndoAsync(undo, participantId);
            }

            await services.Auditor.AuditAsync(AuditActionType.Create, false, AuditObjectTypes.ServiceGroup, participantId.UriEncoded, ownerId, extension, createInSml);
            if (ex is SmpServerException or OperationCanceledException)
            {
                throw;
            }

            throw ex switch
            {
                RegistrationHookException => new SmpSmlException($"Failed to create '{participantId.UriEncoded}' in SML - {ex.Message}", ex),
                DbUpdateException update when update.IsUniqueViolation() => AlreadyExists(participantId),
                _ when ex.IsInvalidValue() => new SmpBadRequestException("A value of the service group is too long or has an invalid character", ex),
                _ => new SmpInternalErrorException($"Error creating ServiceGroup '{participantId.UriEncoded}'", ex),
            };
        }
        finally
        {
            registration?.Dispose();
        }

        await services.Auditor.AuditAsync(AuditActionType.Create, true, AuditObjectTypes.ServiceGroup, participantId.UriEncoded, ownerId, extension, createInSml);
        await services.NotifyAsync(l => l.ServiceGroupCreatedAsync(serviceGroup, createInSml));
        if (content?.BusinessCard is { } card)
        {
            await services.NotifyAsync(l => l.BusinessCardSavedAsync(card, true));
        }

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

    /// <summary>The version of what <see cref="UpdateVersionAsync"/> changes.</summary>
    public static string GetVersion(SmpServiceGroup serviceGroup)
    {
        ArgumentNullException.ThrowIfNull(serviceGroup);
        return SmpRecordVersion.Of([], serviceGroup.OwnerId, serviceGroup.Extensions.ToJsonString(), SgCustomPropertyList.ToDatabaseString(serviceGroup.CustomProperties));
    }

    /// <summary>Changes owner, extension and custom properties, if the service group still has the version. Returns whether anything changed.</summary>
    /// <exception cref="SmpNotFoundException">The service group does not exist.</exception>
    /// <exception cref="SmpOutdatedException">It was changed since.</exception>
    public Task<bool> UpdateVersionAsync(
        ParticipantIdentifier participantId,
        string version,
        string newOwnerId,
        string? newExtension,
        SgCustomPropertyList? newCustomProperties,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(version);
        return UpdateAsync(participantId, newOwnerId, newExtension, newCustomProperties, false, version, cancellationToken);
    }

    private async Task<bool> UpdateAsync(
        ParticipantIdentifier participantId,
        string newOwnerId,
        string? newExtension,
        SgCustomPropertyList? newCustomProperties,
        bool keepCustomProperties,
        string? version,
        CancellationToken cancellationToken)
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
            if (version is not null)
            {
                SmpRecordVersion.Check(GetVersion(ToDomain(row)), version);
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
                await transaction.CommitAsync(CancellationToken.None);
            }
        }
        catch (Exception ex)
        {
            await services.Auditor.AuditAsync(AuditActionType.Modify, false, AuditObjectTypes.ServiceGroup, "set-all", participantId.UriEncoded, newOwnerId, newExtension);
            if (ex is SmpServerException or OperationCanceledException)
            {
                throw;
            }

            throw ex.IsInvalidValue()
                ? new SmpBadRequestException("A value of the service group is too long or has an invalid character", ex)
                : new SmpInternalErrorException($"Failed to update ServiceGroup '{participantId.UriEncoded}'", ex);
        }

        await services.Auditor.AuditAsync(AuditActionType.Modify, true, AuditObjectTypes.ServiceGroup, "set-all", participantId.UriEncoded, newOwnerId, newExtension);
        if (changed)
        {
            await services.NotifyAsync(l => l.ServiceGroupUpdatedAsync(participantId));
        }

        return changed;
    }

    /// <summary>
    /// Gives service groups of an owner to another one; the extension and the custom properties stay. Those that do not
    /// belong to the old owner (any more) are left out. Returns the number of service groups changed.
    /// </summary>
    /// <param name="oldOwnerId">The present owner.</param>
    /// <param name="newOwnerId">The new owner.</param>
    /// <param name="participantIds">The service groups (URI encoded); <c>null</c> = all of the old owner.</param>
    /// <param name="cancellationToken">Cancels before the change.</param>
    public async Task<int> ChangeOwnerAsync(string oldOwnerId, string newOwnerId, IReadOnlyCollection<string>? participantIds, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(oldOwnerId);
        ArgumentException.ThrowIfNullOrEmpty(newOwnerId);
        if (oldOwnerId == newOwnerId)
        {
            return 0;
        }

        var ids = participantIds?.Distinct(StringComparer.Ordinal).ToArray();
        var changed = new List<ParticipantIdentifier>();
        await using (var db = await services.CreateContextAsync(cancellationToken))
        {
            db.Database.SetCommandTimeout(0);
            await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

            // as every change of many service groups: two of them would lock the rows in different orders
            await services.LockSharedEndpointDataAsync(db, cancellationToken);
            var query = db.ServiceGroups.Where(g => g.Ownerships.Any(o => o.UserName == oldOwnerId));
            if (ids is not null)
            {
                query = query.Where(g => ids.Contains(g.ParticipantScheme + SmpIdentifierHelper.UrlSchemeValueSeparator + g.ParticipantValue));
            }

            // locks them as every other change does; what another change took away meanwhile is not read below
            await query.ExecuteUpdateAsync(s => s.SetProperty(g => g.LastModified, g => g.LastModified), cancellationToken);
            var rows = await query.Include(g => g.Ownerships).ToListAsync(cancellationToken);
            foreach (var row in rows)
            {
                // the user is a part of the key, so the row is replaced
                db.Ownerships.RemoveRange(row.Ownerships.Where(o => o.UserName != newOwnerId));
                if (!row.Ownerships.Exists(o => o.UserName == newOwnerId))
                {
                    row.Ownerships.Add(new OwnershipRow { ParticipantScheme = row.ParticipantScheme, ParticipantValue = row.ParticipantValue, UserName = newOwnerId });
                }

                row.LastModified = services.UtcNow;
                changed.Add(ToDomain(row).ParticipantId);
            }

            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(CancellationToken.None);
        }

        foreach (var participantId in changed)
        {
            await services.Auditor.AuditAsync(AuditActionType.Modify, true, AuditObjectTypes.ServiceGroup, "owner", participantId.UriEncoded, oldOwnerId, newOwnerId);
            await services.NotifyAsync(l => l.ServiceGroupUpdatedAsync(participantId));
        }

        return changed.Count;
    }

    /// <summary>How many service groups each owner has, by the ID of the user.</summary>
    public async Task<IReadOnlyDictionary<string, int>> GetCountsOfOwnersAsync(CancellationToken cancellationToken = default)
    {
        await using var db = await services.CreateContextAsync(cancellationToken);
        return await db.Ownerships.GroupBy(o => o.UserName).Select(g => new { g.Key, Count = g.Count() }).ToDictionaryAsync(g => g.Key, g => g.Count, cancellationToken);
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
                await transaction.CommitAsync(CancellationToken.None);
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
    /// Replaces an existing service group with everything below it in one transaction: owner, extension, custom
    /// properties, service information and redirects, and the business card when there is a new one. Its participant
    /// migrations stay. When anything fails the old data stays. Of a document type given more than once the last one
    /// is saved, and a redirect wins over service information.
    /// </summary>
    /// <exception cref="SmpNotFoundException">The service group does not exist.</exception>
    /// <exception cref="SmpBadRequestException">A value can not be saved.</exception>
    public async Task ReplaceAsync(
        SmpServiceGroup serviceGroup,
        IEnumerable<SmpServiceInformation> serviceInformation,
        IEnumerable<SmpRedirect> redirects,
        SmpBusinessCard? businessCard,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(serviceGroup);
        var participantId = serviceGroup.ParticipantId;
        var content = Content.Of(participantId, serviceInformation, redirects, businessCard);
        var id = participantId.UriEncoded;
        try
        {
            await using var db = await services.CreateContextAsync(cancellationToken);
            await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
            db.Database.SetCommandTimeout(0);
            await services.LockForSavingEndpointsAsync(db, cancellationToken);
            await services.LockServiceGroupAsync(db, participantId, cancellationToken);
            var row = await db.ServiceGroups.Of(participantId).SingleOrDefaultAsync(cancellationToken) ?? throw NotFound(participantId);
            await db.Ownerships.Where(x => x.ParticipantScheme == participantId.Scheme && x.ParticipantValue == participantId.Value).ExecuteDeleteAsync(cancellationToken);
            await db.ServiceMetadata.Of(participantId).ExecuteDeleteAsync(cancellationToken);
            await db.Redirects.Of(participantId).ExecuteDeleteAsync(cancellationToken);
            row.Extension = serviceGroup.Extensions.ToJsonString();
            row.CustomProperties = SgCustomPropertyList.ToDatabaseString(serviceGroup.CustomProperties);
            row.LastModified = services.UtcNow;
            db.Ownerships.Add(new OwnershipRow { ParticipantScheme = participantId.Scheme, ParticipantValue = participantId.Value, UserName = serviceGroup.OwnerId });
            if (businessCard is not null)
            {
                await db.BusinessEntities.Where(x => x.ParticipantId == id).ExecuteDeleteAsync(cancellationToken);
            }

            await content.AddToAsync(db, cancellationToken);
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(CancellationToken.None);
        }
        catch (Exception ex)
        {
            await services.Auditor.AuditAsync(AuditActionType.Modify, false, AuditObjectTypes.ServiceGroup, "replace", id);
            if (ex is SmpServerException or OperationCanceledException)
            {
                throw;
            }

            throw ex switch
            {
                _ when ex.IsForeignKeyViolation() => new SmpBadRequestException("Something the service group refers to does not exist", ex),
                _ when ex.IsInvalidValue() => new SmpBadRequestException("A value of the service group is too long or has an invalid character", ex),
                _ => new SmpInternalErrorException($"Failed to replace ServiceGroup '{id}'", ex),
            };
        }

        await services.Auditor.AuditAsync(
            AuditActionType.Modify, true, AuditObjectTypes.ServiceGroup, "replace", id, serviceGroup.OwnerId, content.ServiceInformation.Count, content.Redirects.Count, businessCard is not null);
        await services.NotifyAsync(l => l.ServiceGroupUpdatedAsync(participantId));
        if (businessCard is not null)
        {
            await services.NotifyAsync(l => l.BusinessCardSavedAsync(businessCard, true));
        }
    }

    /// <summary>
    /// Deletes a service group with its service information, redirects, business card and participant migrations,
    /// removing the participant from the SML first when asked. Returns whether there was a business card.
    /// </summary>
    /// <param name="participantId">The participant.</param>
    /// <param name="deleteInSml">Whether to remove it from the SML.</param>
    /// <param name="syncToDirectory">Whether the Peppol Directory is told of the deleted business card.</param>
    /// <param name="cancellationToken">Cancels until the SML is called.</param>
    /// <exception cref="SmpNotFoundException">The service group does not exist.</exception>
    /// <exception cref="SmpSmlException">The SML refused.</exception>
    public async Task<bool> DeleteAsync(ParticipantIdentifier participantId, bool deleteInSml, bool syncToDirectory, CancellationToken cancellationToken = default)
    {
        Func<Task>? undo = null;
        IRegistration? registration = null;
        var cardDeleted = false;
        try
        {
            registration = deleteInSml ? await services.RegistrationHook.PrepareAsync(cancellationToken) : null;
            await using var db = await services.CreateContextAsync(cancellationToken);
            await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
            if (registration is not null)
            {
                await LockForSmlAsync(db, participantId, cancellationToken);
            }

            await services.TouchExistingServiceGroupAsync(db, participantId, cancellationToken);
            if (registration is not null)
            {
                // from here on nothing may be cancelled: the SML and the database have to agree
                cancellationToken.ThrowIfCancellationRequested();
                cancellationToken = CancellationToken.None;
                undo = await registration.DeleteServiceGroupAsync(participantId, cancellationToken);
            }

            var pid = participantId.UriEncoded;
            await db.ServiceGroups.Of(participantId).ExecuteDeleteAsync(cancellationToken);
            cardDeleted = await db.BusinessEntities.Where(x => x.ParticipantId == pid).ExecuteDeleteAsync(cancellationToken) > 0;
            await db.ParticipantMigrations.Where(x => x.ParticipantId == pid).ExecuteDeleteAsync(cancellationToken);
            await transaction.CommitAsync(CancellationToken.None);
        }
        catch (Exception ex)
        {
            if (undo is not null)
            {
                await UndoAsync(undo, participantId);
            }

            await services.Auditor.AuditAsync(AuditActionType.Delete, false, AuditObjectTypes.ServiceGroup, participantId.UriEncoded, ex is SmpNotFoundException ? "no-such-id" : "database-error");
            if (ex is SmpServerException or OperationCanceledException)
            {
                throw;
            }

            throw ex switch
            {
                RegistrationHookException => new SmpSmlException($"Failed to delete '{participantId.UriEncoded}' in SML - {ex.Message}", ex),
                _ => new SmpInternalErrorException($"Failed to delete ServiceGroup '{participantId.UriEncoded}'", ex),
            };
        }
        finally
        {
            registration?.Dispose();
        }

        await services.Auditor.AuditAsync(AuditActionType.Delete, true, AuditObjectTypes.ServiceGroup, participantId.UriEncoded, deleteInSml);
        if (cardDeleted)
        {
            await services.Auditor.AuditAsync(AuditActionType.Delete, true, AuditObjectTypes.BusinessCard, participantId.UriEncoded);
            await services.NotifyAsync(l => l.BusinessCardDeletedAsync(participantId, syncToDirectory));
        }

        await services.NotifyAsync(l => l.ServiceGroupDeletedAsync(participantId, deleteInSml));
        return cardDeleted;
    }

    /// <summary>Deletes a service group and tells the Peppol Directory of its business card.</summary>
    /// <inheritdoc cref="DeleteAsync(ParticipantIdentifier, bool, bool, CancellationToken)"/>
    public Task DeleteAsync(ParticipantIdentifier participantId, bool deleteInSml = false, CancellationToken cancellationToken = default)
        => DeleteAsync(participantId, deleteInSml, true, cancellationToken);

    /// <summary>
    /// Registers the participant of an existing service group in the SML, or removes it from it; the service group stays
    /// as it is (<c>ACTION_REGISTER_TO_SML</c> and <c>ACTION_UNREGISTER_FROM_SML</c> of phoss-SMP).
    /// </summary>
    /// <param name="participantId">The participant.</param>
    /// <param name="register">Whether it is registered, or removed.</param>
    /// <param name="cancellationToken">Cancels until the SML is called.</param>
    /// <exception cref="SmpNotFoundException">The service group does not exist.</exception>
    /// <exception cref="SmpPreconditionFailedException">The SML is disabled.</exception>
    /// <exception cref="SmpSmlException">The SML refused, or is not configured.</exception>
    public async Task SetSmlRegistrationAsync(ParticipantIdentifier participantId, bool register, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(participantId);
        var action = register ? "register-in-sml" : "unregister-from-sml";
        try
        {
            using var registration = await services.RegistrationHook.PrepareAsync(cancellationToken)
                ?? throw new SmpPreconditionFailedException("SML Connection is not enabled hence no participant can be registered or unregistered");
            await using var db = await services.CreateContextAsync(cancellationToken);

            // the lock only: no row of the service group changes
            await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
            await LockForSmlAsync(db, participantId, cancellationToken);
            if (!await db.ServiceGroups.Of(participantId).AnyAsync(cancellationToken))
            {
                throw NotFound(participantId);
            }

            cancellationToken.ThrowIfCancellationRequested();
            await (register
                ? registration.CreateServiceGroupAsync(participantId, CancellationToken.None)
                : registration.DeleteServiceGroupAsync(participantId, CancellationToken.None));
        }
        catch (Exception ex)
        {
            await services.Auditor.AuditAsync(AuditActionType.Modify, false, AuditObjectTypes.ServiceGroup, action, participantId.UriEncoded);
            if (ex is RegistrationHookException)
            {
                throw new SmpSmlException($"Failed to {(register ? "register" : "unregister")} '{participantId.UriEncoded}' in SML - {ex.Message}", ex);
            }

            throw;
        }

        await services.Auditor.AuditAsync(AuditActionType.Modify, true, AuditObjectTypes.ServiceGroup, action, participantId.UriEncoded);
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

    /// <summary>The IDs of all service groups (URI encoded).</summary>
    public async Task<HashSet<string>> GetAllIdsAsync(CancellationToken cancellationToken = default)
    {
        await using var db = await services.CreateContextAsync(cancellationToken);
        var ids = new HashSet<string>(StringComparer.Ordinal);
        await foreach (var row in db.ServiceGroups.AsNoTracking().Select(x => new { x.ParticipantScheme, x.ParticipantValue }).AsAsyncEnumerable().WithCancellation(cancellationToken))
        {
            ids.Add(SmpIdentifierHelper.GetUriEncoded(row.ParticipantScheme, row.ParticipantValue));
        }

        return ids;
    }

    /// <summary>The participants among the given ones that have a service group.</summary>
    public async Task<HashSet<ParticipantIdentifier>> GetExistingAsync(IReadOnlyCollection<ParticipantIdentifier> participantIds, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(participantIds);
        var schemes = participantIds.Select(p => p.Scheme).Distinct().ToArray();
        var values = participantIds.Select(p => p.Value).ToArray();
        await using var db = await services.CreateContextAsync(cancellationToken);
        var rows = await db.ServiceGroups.AsNoTracking()
            .Where(x => schemes.Contains(x.ParticipantScheme) && values.Contains(x.ParticipantValue))
            .Select(x => new { x.ParticipantScheme, x.ParticipantValue })
            .ToListAsync(cancellationToken);
        var existing = rows.Select(r => new ParticipantIdentifier(r.ParticipantScheme, r.ParticipantValue)).ToHashSet();
        existing.IntersectWith(participantIds);
        return existing;
    }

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

    /// <summary>Why the service group can not be saved (a value too long), or <c>null</c>; nothing is saved.</summary>
    public async Task<string?> FindErrorAsync(SmpServiceGroup serviceGroup, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(serviceGroup);
        await using var db = await services.CreateContextAsync(cancellationToken);
        return SmpRowChecker.FindError(db, ToRow(serviceGroup));
    }

    private static ServiceGroupRow ToRow(SmpServiceGroup serviceGroup) => new()
    {
        ParticipantScheme = serviceGroup.ParticipantId.Scheme,
        ParticipantValue = serviceGroup.ParticipantId.Value,
        Extension = serviceGroup.Extensions.ToJsonString(),
        CustomProperties = SgCustomPropertyList.ToDatabaseString(serviceGroup.CustomProperties),
        LastModified = serviceGroup.LastModified,
        Ownerships = [new OwnershipRow { UserName = serviceGroup.OwnerId }],
    };

    internal static SmpServiceGroup ToDomain(ServiceGroupRow row) => new(
        // a service group without an owner is nobody's; phoss-SMP would hide it
        row.Ownerships.Count > 0 ? row.Ownerships[0].UserName : SmpDbAuditor.SystemUserId,
        new ParticipantIdentifier(row.ParticipantScheme, row.ParticipantValue),
        row.Extension,
        SgCustomPropertyList.FromDatabaseString(row.CustomProperties)) { LastModified = row.LastModified };

    private static SmpNotFoundException NotFound(ParticipantIdentifier id) => new($"The service group with ID {id.UriEncoded} does not exist!");

    private static SmpConflictException AlreadyExists(ParticipantIdentifier id) => new($"The service group with ID {id.UriEncoded} already exists!");

    /// <summary>
    /// Until the end of the transaction no other call changes the participant in the SML: one that takes its own change
    /// back would take back that of the other.
    /// </summary>
    private static async Task LockForSmlAsync(SmpDbContext db, ParticipantIdentifier participantId, CancellationToken cancellationToken)
    {
        if (!await SmpClusterLock.TryAcquireInTransactionAsync(db, SmpClusterLock.ParticipantMigration(participantId), cancellationToken))
        {
            throw new SmpConflictException($"Another call is changing the participant {participantId.UriEncoded} in the SML. Please try again later");
        }
    }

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

    /// <summary>What is below a service group: per document type one redirect or one service information, and the card.</summary>
    private sealed record Content(IReadOnlyCollection<SmpServiceInformation> ServiceInformation, IReadOnlyCollection<SmpRedirect> Redirects, SmpBusinessCard? BusinessCard)
    {
        public static Content Of(
            ParticipantIdentifier participantId, IEnumerable<SmpServiceInformation> serviceInformation, IEnumerable<SmpRedirect> redirects, SmpBusinessCard? businessCard)
        {
            ArgumentNullException.ThrowIfNull(serviceInformation);
            ArgumentNullException.ThrowIfNull(redirects);
            var redirectOf = new Dictionary<DocumentTypeIdentifier, SmpRedirect>();
            foreach (var redirect in redirects)
            {
                redirectOf[redirect.DocumentTypeId] = redirect;
            }

            var informationOf = new Dictionary<DocumentTypeIdentifier, SmpServiceInformation>();
            foreach (var information in serviceInformation.Where(i => !redirectOf.ContainsKey(i.DocumentTypeId)))
            {
                informationOf[information.DocumentTypeId] = information;
            }

            if (redirectOf.Values.Any(r => r.ParticipantId != participantId) || informationOf.Values.Any(i => i.ParticipantId != participantId)
                || (businessCard is not null && businessCard.ParticipantId != participantId))
            {
                throw new ArgumentException("The data is of another service group", nameof(participantId));
            }

            if (businessCard is not null && BusinessCardManager.FindIncomplete(businessCard) is { } incomplete)
            {
                throw new SmpBadRequestException(incomplete);
            }

            return new Content(informationOf.Values, redirectOf.Values, businessCard);
        }

        public async Task AddToAsync(SmpDbContext db, CancellationToken cancellationToken)
        {
            if (!await ServiceInformationManager.HasAllAccessPointsAsync(db, ServiceInformation, cancellationToken))
            {
                throw new SmpBadRequestException("An Access Point referenced by an endpoint does not exist");
            }

            db.ServiceMetadata.AddRange(ServiceInformation.Select(ServiceInformationManager.ToRow));
            db.Redirects.AddRange(Redirects.Select(RedirectManager.ToRow));
            if (BusinessCard is not null)
            {
                db.BusinessEntities.AddRange(BusinessCard.Entities.Select(e => BusinessCardManager.ToRow(BusinessCard.ParticipantId.UriEncoded, e)));
            }
        }
    }
}
