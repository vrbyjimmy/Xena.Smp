// Xena.Smp - .NET port of phoss-SMP (https://github.com/phax/phoss-smp). Copyright 2026-2027 Jakub Vrbata.
// Ports the JDBC managers of phoss-smp-backend-sql, Copyright Philip Helger and contributors.
// Licensed under the Apache License, Version 2.0 (see LICENSE).

using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Xena.Smp.Audit;
using Xena.Smp.Data.Entities;
using Xena.Smp.Domain;
using Xena.Smp.Identifiers;
using Xena.Smp.Paging;

namespace Xena.Smp.Data.Managers;

/// <summary>How much a service group has.</summary>
public sealed record SmpServiceCounts(int DocumentTypes, int Processes, int Endpoints);

/// <summary>Reads and changes service information with its processes and endpoints.</summary>
public sealed class ServiceInformationManager(SmpManagerServices services)
{
    /// <summary>Maximum length of an endpoint URL.</summary>
    public const int EndpointReferenceMaxLength = 256;

    /// <summary>Sort column: the service group (the default).</summary>
    public const string ColumnServiceGroup = "servicegroup";

    /// <summary>Sort column: the document type.</summary>
    public const string ColumnDocumentType = "doctypeid";

    /// <summary>
    /// Creates the service information, or replaces the one of the same service group and document type completely.
    /// Returns whether it is new.
    /// </summary>
    /// <exception cref="SmpNotFoundException">The service group or a referenced Access Point does not exist.</exception>
    public async Task<bool> MergeAsync(SmpServiceInformation serviceInformation, CancellationToken cancellationToken = default)
        => await MergeAsync(serviceInformation, false, cancellationToken);

    /// <summary>
    /// Creates or replaces a service information; with <paramref name="replaceRedirect"/> a redirect of the same
    /// document type is deleted in the same transaction. Returns whether it is new.
    /// </summary>
    public async Task<bool> MergeAsync(SmpServiceInformation serviceInformation, bool replaceRedirect, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(serviceInformation);
        return (await SaveAsync(serviceInformation.ParticipantId, serviceInformation.DocumentTypeId, _ => serviceInformation, replaceRedirect, cancellationToken)).Created;
    }

    /// <summary>
    /// Changes the service information of a service group and document type in one transaction: the change gets the
    /// current one (<c>null</c> if there is none or it has no endpoint) and returns the one to save, which replaces it
    /// completely. Concurrent changes of the same service group wait for each other, so none is lost. An exception
    /// of the change rolls back. Returns the saved service information and whether it is new.
    /// </summary>
    /// <exception cref="SmpNotFoundException">The service group or a referenced Access Point does not exist.</exception>
    public async Task<(SmpServiceInformation Saved, bool Created)> UpdateAsync(
        ParticipantIdentifier participantId,
        DocumentTypeIdentifier documentTypeId,
        Func<SmpServiceInformation?, SmpServiceInformation> change,
        CancellationToken cancellationToken = default)
        => await UpdateAsync(participantId, documentTypeId, change, false, cancellationToken);

    /// <summary>
    /// <see cref="UpdateAsync(ParticipantIdentifier, DocumentTypeIdentifier, Func{SmpServiceInformation?, SmpServiceInformation}, CancellationToken)"/>;
    /// with <paramref name="replaceRedirect"/> a redirect of the same document type is deleted in the same transaction.
    /// </summary>
    public async Task<(SmpServiceInformation Saved, bool Created)> UpdateAsync(
        ParticipantIdentifier participantId,
        DocumentTypeIdentifier documentTypeId,
        Func<SmpServiceInformation?, SmpServiceInformation> change,
        bool replaceRedirect,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(change);
        return await SaveAsync(participantId, documentTypeId, change, replaceRedirect, cancellationToken);
    }

    /// <summary>
    /// <see cref="UpdateAsync(ParticipantIdentifier, DocumentTypeIdentifier, Func{SmpServiceInformation?, SmpServiceInformation}, CancellationToken)"/>,
    /// refused when the document type has a redirect.
    /// </summary>
    /// <exception cref="SmpConflictException">There is a redirect.</exception>
    public async Task<(SmpServiceInformation Saved, bool Created)> UpdateUnlessRedirectedAsync(
        ParticipantIdentifier participantId,
        DocumentTypeIdentifier documentTypeId,
        Func<SmpServiceInformation?, SmpServiceInformation> change,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(change);
        return await SaveAsync(participantId, documentTypeId, change, false, cancellationToken, refuseRedirect: true);
    }

    /// <summary>The version of an endpoint, which changes with every value of it, but not with its Access Point.</summary>
    public static string GetVersion(SmpEndpoint endpoint)
    {
        ArgumentNullException.ThrowIfNull(endpoint);
        var row = ToRow(endpoint);
        return SmpRecordVersion.Of(
            [],
            row.Id, row.AccessPointId, row.EndpointReference, row.Certificate, row.RequireBusinessLevelSignature ? "signature" : null, row.MinimumAuthenticationLevel,
            row.ServiceActivation?.UtcDateTime.ToString("O", CultureInfo.InvariantCulture), row.ServiceExpiration?.UtcDateTime.ToString("O", CultureInfo.InvariantCulture),
            row.ServiceDescription, row.TechnicalContactUrl, row.TechnicalInformationUrl, row.TransportProfile, row.Extension);
    }

    private async Task<(SmpServiceInformation Saved, bool Created)> SaveAsync(
        ParticipantIdentifier participantId,
        DocumentTypeIdentifier documentTypeId,
        Func<SmpServiceInformation?, SmpServiceInformation> change,
        bool replaceRedirect,
        CancellationToken cancellationToken,
        bool refuseRedirect = false)
    {
        ArgumentNullException.ThrowIfNull(participantId);
        ArgumentNullException.ThrowIfNull(documentTypeId);
        var id = participantId.UriEncoded + "-" + documentTypeId.UriEncoded;
        SmpServiceInformation serviceInformation;
        bool created;
        var redirectDeleted = false;
        var mismatch = false;
        try
        {
            await using var db = await services.CreateContextAsync(cancellationToken);
            await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
            await services.LockForSavingEndpointsAsync(db, cancellationToken);
            await services.TouchExistingServiceGroupAsync(db, participantId, cancellationToken);
            if (refuseRedirect && await db.Redirects.Of(participantId).Of(documentTypeId).AnyAsync(cancellationToken))
            {
                throw new SmpConflictException("The service group has a redirect for this document type. Delete it before you create an endpoint");
            }

            var current = await Load(WithEndpoints(db.ServiceMetadata).Of(participantId).Of(documentTypeId)).AsNoTracking().SingleOrDefaultAsync(cancellationToken);
            serviceInformation = change(current is null ? null : ToDomain(current));
            if (serviceInformation.ParticipantId != participantId || serviceInformation.DocumentTypeId != documentTypeId)
            {
                mismatch = true;
                throw new ArgumentException("The changed service information is of another service group or document type", nameof(change));
            }

            if (!await HasAllAccessPointsAsync(db, [serviceInformation], cancellationToken))
            {
                throw new SmpNotFoundException("An Access Point referenced by an endpoint does not exist");
            }

            created = await db.ServiceMetadata.Of(participantId).Of(documentTypeId).ExecuteDeleteAsync(cancellationToken) == 0;
            db.ServiceMetadata.Add(ToRow(serviceInformation));
            await db.SaveChangesAsync(cancellationToken);
            if (replaceRedirect)
            {
                redirectDeleted = await db.Redirects.Of(participantId).Of(documentTypeId).ExecuteDeleteAsync(cancellationToken) > 0;
            }

            await transaction.CommitAsync(CancellationToken.None);
        }
        catch (Exception ex)
        {
            await services.Auditor.AuditAsync(AuditActionType.Modify, false, AuditObjectTypes.ServiceInformation, "set-all", id);
            if (mismatch || ex is SmpServerException or OperationCanceledException)
            {
                throw;
            }

            throw ex switch
            {
                _ when ex.IsInvalidValue() => new SmpBadRequestException("A value of the service information is too long or has an invalid character", ex),
                _ => new SmpInternalErrorException($"Failed to save the service information '{id}'", ex),
            };
        }

        object?[] details =
        [
            serviceInformation.Id, serviceInformation.ServiceGroupId, serviceInformation.DocumentTypeId.UriEncoded,
            serviceInformation.Processes.Count, serviceInformation.TotalEndpointCount, serviceInformation.Extensions.ToJsonString(),
        ];
        await (created
            ? services.Auditor.AuditAsync(AuditActionType.Create, true, AuditObjectTypes.ServiceInformation, details)
            : services.Auditor.AuditAsync(AuditActionType.Modify, true, AuditObjectTypes.ServiceInformation, ["set-all", .. details]));
        await services.NotifyAsync(l => l.ServiceInformationSavedAsync(serviceInformation, created));
        if (redirectDeleted)
        {
            await services.Auditor.AuditAsync(AuditActionType.Delete, true, AuditObjectTypes.Redirect, id);
            await services.NotifyAsync(l => l.RedirectDeletedAsync(participantId, documentTypeId));
        }

        return (serviceInformation, created);
    }

    /// <summary>Deletes a service information. Returns whether it was there.</summary>
    public async Task<bool> DeleteAsync(ParticipantIdentifier participantId, DocumentTypeIdentifier documentTypeId, CancellationToken cancellationToken = default)
    {
        await using var db = await services.CreateContextAsync(cancellationToken);
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await services.LockServiceGroupAsync(db, participantId, cancellationToken);
        var deleted = await db.ServiceMetadata.Of(participantId).Of(documentTypeId).ExecuteDeleteAsync(cancellationToken) > 0;
        if (deleted)
        {
            await services.TouchServiceGroupAsync(db, participantId, cancellationToken);
        }

        await transaction.CommitAsync(CancellationToken.None);
        var id = participantId.UriEncoded + "-" + documentTypeId.UriEncoded;
        if (!deleted)
        {
            await services.Auditor.AuditAsync(AuditActionType.Delete, false, AuditObjectTypes.ServiceInformation, "no-such-id", id);
            return false;
        }

        await services.Auditor.AuditAsync(AuditActionType.Delete, true, AuditObjectTypes.ServiceInformation, id);
        await services.NotifyAsync(l => l.ServiceInformationDeletedAsync(participantId, documentTypeId));
        return true;
    }

    /// <summary>Deletes all service information of a service group. Returns how many there were.</summary>
    public async Task<int> DeleteAllOfServiceGroupAsync(ParticipantIdentifier participantId, CancellationToken cancellationToken = default)
    {
        await using var db = await services.CreateContextAsync(cancellationToken);
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await services.TouchServiceGroupAsync(db, participantId, cancellationToken);
        var documentTypes = await db.ServiceMetadata.Of(participantId)
            .Select(x => new DocumentTypeIdentifier(x.DocumentTypeScheme, x.DocumentTypeValue)).ToListAsync(cancellationToken);
        if (documentTypes.Count == 0)
        {
            // nothing changed: the last modification stays
            await transaction.RollbackAsync(cancellationToken);
            await services.Auditor.AuditAsync(AuditActionType.Delete, false, AuditObjectTypes.ServiceInformation, "no-such-id", participantId.UriEncoded);
            return 0;
        }

        var count = await db.ServiceMetadata.Of(participantId).ExecuteDeleteAsync(cancellationToken);
        await transaction.CommitAsync(CancellationToken.None);
        await services.Auditor.AuditAsync(AuditActionType.Delete, true, AuditObjectTypes.ServiceInformation, participantId.UriEncoded, count);
        foreach (var documentType in documentTypes)
        {
            await services.NotifyAsync(l => l.ServiceInformationDeletedAsync(participantId, documentType));
        }

        return count;
    }

    /// <summary>Deletes one process of a service information. Returns whether it was there.</summary>
    public async Task<bool> DeleteProcessAsync(
        ParticipantIdentifier participantId,
        DocumentTypeIdentifier documentTypeId,
        ProcessIdentifier processId,
        CancellationToken cancellationToken = default)
    {
        await using var db = await services.CreateContextAsync(cancellationToken);
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await services.LockServiceGroupAsync(db, participantId, cancellationToken);
        var deleted = await db.Processes
            .Where(x => x.ParticipantScheme == participantId.Scheme && x.ParticipantValue == participantId.Value &&
                        x.DocumentTypeScheme == documentTypeId.Scheme && x.DocumentTypeValue == documentTypeId.Value &&
                        x.ProcessScheme == processId.Scheme && x.ProcessValue == processId.Value)
            .ExecuteDeleteAsync(cancellationToken) > 0;
        if (deleted)
        {
            await services.TouchServiceGroupAsync(db, participantId, cancellationToken);
        }

        await transaction.CommitAsync(CancellationToken.None);
        await services.Auditor.AuditAsync(
            AuditActionType.Delete, deleted, AuditObjectTypes.ServiceInformation, participantId.UriEncoded, documentTypeId.UriEncoded, processId.UriEncoded);
        if (deleted)
        {
            await services.NotifyAsync(l => l.ServiceGroupUpdatedAsync(participantId));
        }

        return deleted;
    }

    /// <summary>
    /// Deletes one endpoint, and with the last one of a process or document type also these. Returns whether it was there.
    /// </summary>
    public async Task<bool> DeleteEndpointAsync(
        ParticipantIdentifier participantId,
        DocumentTypeIdentifier documentTypeId,
        ProcessIdentifier processId,
        string endpointId,
        CancellationToken cancellationToken = default)
    {
        await using var db = await services.CreateContextAsync(cancellationToken);
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await services.LockServiceGroupAsync(db, participantId, cancellationToken);
        var deleted = await db.Endpoints.Of(participantId)
            .Where(x => x.Id == endpointId && x.DocumentTypeScheme == documentTypeId.Scheme && x.DocumentTypeValue == documentTypeId.Value &&
                        x.ProcessScheme == processId.Scheme && x.ProcessValue == processId.Value)
            .ExecuteDeleteAsync(cancellationToken) > 0;
        var documentTypeDeleted = false;
        if (deleted)
        {
            await services.TouchServiceGroupAsync(db, participantId, cancellationToken);
            await db.Processes
                .Where(x => x.ParticipantScheme == participantId.Scheme && x.ParticipantValue == participantId.Value &&
                            x.DocumentTypeScheme == documentTypeId.Scheme && x.DocumentTypeValue == documentTypeId.Value &&
                            x.ProcessScheme == processId.Scheme && x.ProcessValue == processId.Value && !x.Endpoints.Any())
                .ExecuteDeleteAsync(cancellationToken);
            documentTypeDeleted = await db.ServiceMetadata.Of(participantId).Of(documentTypeId)
                .Where(x => !x.Processes.Any(p => p.Endpoints.Any())).ExecuteDeleteAsync(cancellationToken) > 0;
        }

        await transaction.CommitAsync(CancellationToken.None);
        await services.Auditor.AuditAsync(
            AuditActionType.Delete, deleted, AuditObjectTypes.ServiceInformation, participantId.UriEncoded, documentTypeId.UriEncoded, processId.UriEncoded, endpointId);
        if (documentTypeDeleted)
        {
            await services.NotifyAsync(l => l.ServiceInformationDeletedAsync(participantId, documentTypeId));
        }
        else if (deleted)
        {
            await services.NotifyAsync(l => l.ServiceGroupUpdatedAsync(participantId));
        }

        return deleted;
    }

    /// <summary>How many document types, processes and endpoints each of the participants has; those without endpoints are left out.</summary>
    public async Task<IReadOnlyDictionary<ParticipantIdentifier, SmpServiceCounts>> GetCountsAsync(
        IReadOnlyCollection<ParticipantIdentifier> participantIds, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(participantIds);
        var schemes = participantIds.Select(p => p.Scheme).Distinct().ToArray();
        var values = participantIds.Select(p => p.Value).ToArray();
        await using var db = await services.CreateContextAsync(cancellationToken);
        var rows = await db.Endpoints
            .Where(x => schemes.Contains(x.ParticipantScheme) && values.Contains(x.ParticipantValue))
            .GroupBy(x => new { x.ParticipantScheme, x.ParticipantValue, x.DocumentTypeScheme, x.DocumentTypeValue, x.ProcessScheme, x.ProcessValue })
            .Select(g => new { g.Key, Count = g.Count() })
            .ToListAsync(cancellationToken);
        return rows.GroupBy(r => new ParticipantIdentifier(r.Key.ParticipantScheme, r.Key.ParticipantValue)).ToDictionary(
            g => g.Key,
            g => new SmpServiceCounts(g.Select(r => (r.Key.DocumentTypeScheme, r.Key.DocumentTypeValue)).Distinct().Count(), g.Count(), g.Sum(r => r.Count)));
    }

    /// <summary>The service information of a service group and document type, or <c>null</c>.</summary>
    public async Task<SmpServiceInformation?> GetAsync(ParticipantIdentifier? participantId, DocumentTypeIdentifier? documentTypeId, CancellationToken cancellationToken = default)
    {
        if (participantId is null || documentTypeId is null)
        {
            return null;
        }

        await using var db = await services.CreateContextAsync(cancellationToken);
        await using var transaction = await BeginReadAsync(db, cancellationToken);
        var row = await Load(WithEndpoints(db.ServiceMetadata).Of(participantId).Of(documentTypeId)).SingleOrDefaultAsync(cancellationToken);
        return row is null ? null : ToDomain(row);
    }

    /// <summary>All service information of a service group, by document type.</summary>
    public async Task<IReadOnlyList<SmpServiceInformation>> GetAllOfServiceGroupAsync(ParticipantIdentifier participantId, CancellationToken cancellationToken = default)
    {
        await using var db = await services.CreateContextAsync(cancellationToken);
        await using var transaction = await BeginReadAsync(db, cancellationToken);
        var rows = await Load(WithEndpoints(db.ServiceMetadata).Of(participantId)).OrderBy(x => x.DocumentTypeScheme).ThenBy(x => x.DocumentTypeValue).ToListAsync(cancellationToken);
        return rows.ConvertAll(ToDomain);
    }

    /// <summary>
    /// A service group with its service information and redirects at one moment, <c>null</c> when it does not exist: a
    /// document type that changes from one to the other meanwhile is in exactly one of them.
    /// </summary>
    public async Task<(SmpServiceGroup ServiceGroup, IReadOnlyList<SmpServiceInformation> ServiceInformation, IReadOnlyList<SmpRedirect> Redirects)?> GetCompleteAsync(
        ParticipantIdentifier participantId, CancellationToken cancellationToken = default)
    {
        await using var db = await services.CreateContextAsync(cancellationToken);
        await using var transaction = await BeginReadAsync(db, cancellationToken);
        var serviceGroup = await db.ServiceGroups.AsNoTracking().Of(participantId).Include(x => x.Ownerships).SingleOrDefaultAsync(cancellationToken);
        if (serviceGroup is null)
        {
            return null;
        }

        var information = await Load(WithEndpoints(db.ServiceMetadata).Of(participantId)).OrderBy(x => x.DocumentTypeScheme).ThenBy(x => x.DocumentTypeValue).ToListAsync(cancellationToken);
        var redirects = await db.Redirects.AsNoTracking().Of(participantId).OrderBy(x => x.DocumentTypeScheme).ThenBy(x => x.DocumentTypeValue).ToListAsync(cancellationToken);
        return (ServiceGroupManager.ToDomain(serviceGroup), information.ConvertAll(ToDomain), redirects.ConvertAll(RedirectManager.ToDomain));
    }

    /// <summary>All document types of a service group that have service information.</summary>
    public async Task<IReadOnlyList<DocumentTypeIdentifier>> GetDocumentTypesOfServiceGroupAsync(ParticipantIdentifier participantId, CancellationToken cancellationToken = default)
    {
        await using var db = await services.CreateContextAsync(cancellationToken);
        return await WithEndpoints(db.ServiceMetadata).Of(participantId).OrderBy(x => x.DocumentTypeScheme).ThenBy(x => x.DocumentTypeValue)
            .Select(x => new DocumentTypeIdentifier(x.DocumentTypeScheme, x.DocumentTypeValue)).ToListAsync(cancellationToken);
    }

    /// <summary>One page of the service information whose service group or document type contains the search text (ignoring case).</summary>
    public async Task<PagedResult<SmpServiceInformation>> GetPageAsync(PagingSpec paging, string? searchText = null, CancellationToken cancellationToken = default)
    {
        await using var db = await services.CreateContextAsync(cancellationToken);
        await using var transaction = await BeginReadAsync(db, cancellationToken);
        var query = WithEndpoints(db.ServiceMetadata);
        if (QueryHelper.ContainsPattern(searchText) is { } pattern)
        {
            query = query.Where(x =>
                EF.Functions.ILike(x.ParticipantScheme + SmpIdentifierHelper.UrlSchemeValueSeparator + x.ParticipantValue, pattern, QueryHelper.Escape) ||
                EF.Functions.ILike(x.DocumentTypeScheme + SmpIdentifierHelper.UrlSchemeValueSeparator + x.DocumentTypeValue, pattern, QueryHelper.Escape));
        }

        var total = await query.LongCountAsync(cancellationToken);
        if (paging.IsEmptyPage || total == 0)
        {
            return new PagedResult<SmpServiceInformation>([], total);
        }

        var ordered = (paging.SortColumn == ColumnDocumentType, paging.Descending) switch
        {
            (true, false) => query.OrderBy(x => x.DocumentTypeScheme).ThenBy(x => x.DocumentTypeValue).ThenBy(x => x.ParticipantScheme).ThenBy(x => x.ParticipantValue),
            (true, true) => query.OrderByDescending(x => x.DocumentTypeScheme).ThenByDescending(x => x.DocumentTypeValue).ThenBy(x => x.ParticipantScheme).ThenBy(x => x.ParticipantValue),
            (false, false) => query.OrderBy(x => x.ParticipantScheme).ThenBy(x => x.ParticipantValue).ThenBy(x => x.DocumentTypeScheme).ThenBy(x => x.DocumentTypeValue),
            (false, true) => query.OrderByDescending(x => x.ParticipantScheme).ThenByDescending(x => x.ParticipantValue).ThenBy(x => x.DocumentTypeScheme).ThenBy(x => x.DocumentTypeValue),
        };
        var rows = await Load(ordered.Skip(paging.Skip).Take(paging.Take)).ToListAsync(cancellationToken);
        return new PagedResult<SmpServiceInformation>(rows.ConvertAll(ToDomain), total);
    }

    /// <summary>The number of service information.</summary>
    public async Task<long> GetCountAsync(CancellationToken cancellationToken = default)
    {
        await using var db = await services.CreateContextAsync(cancellationToken);
        return await WithEndpoints(db.ServiceMetadata).LongCountAsync(cancellationToken);
    }

    /// <summary>The number of endpoints.</summary>
    public async Task<long> GetEndpointCountAsync(CancellationToken cancellationToken = default)
    {
        await using var db = await services.CreateContextAsync(cancellationToken);
        return await db.Endpoints.LongCountAsync(cancellationToken);
    }

    /// <summary>Whether any endpoint uses the transport profile.</summary>
    public async Task<bool> ContainsAnyEndpointWithTransportProfileAsync(string? transportProfileId, CancellationToken cancellationToken = default)
    {
        await using var db = await services.CreateContextAsync(cancellationToken);
        return !string.IsNullOrEmpty(transportProfileId) && await db.Endpoints.AnyAsync(x => x.TransportProfile == transportProfileId, cancellationToken);
    }

    /// <summary>The number of endpoints that reference the Access Point.</summary>
    public async Task<int> GetEndpointCountUsingAccessPointAsync(string? accessPointId, CancellationToken cancellationToken = default)
    {
        await using var db = await services.CreateContextAsync(cancellationToken);
        return string.IsNullOrEmpty(accessPointId) ? 0 : await db.Endpoints.CountAsync(x => x.AccessPointId == accessPointId, cancellationToken);
    }

    /// <summary>The endpoint URLs in use, those of Access Points included.</summary>
    public Task<IReadOnlyDictionary<string, EndpointUsageInfo>> GetEndpointUrlUsageAsync(CancellationToken cancellationToken = default)
        => GetUsageAsync(q => q.Select(x => new UsageRow(x.AccessPoint != null ? x.AccessPoint.EndpointReference : x.EndpointReference, x.ParticipantScheme, x.ParticipantValue)), v => v, cancellationToken);

    /// <summary>The certificates in use (normalized), those of Access Points included; the empty key is "no certificate".</summary>
    public Task<IReadOnlyDictionary<string, EndpointUsageInfo>> GetEndpointCertificateUsageAsync(CancellationToken cancellationToken = default)
        => GetUsageAsync(
            q => q.Select(x => new UsageRow(x.AccessPoint != null ? x.AccessPoint.Certificate : x.Certificate, x.ParticipantScheme, x.ParticipantValue)),
            SmpCertificateHelper.GetNormalizedCertificate,
            cancellationToken,
            keepEmpty: true);

    /// <summary>The technical contact URLs in use.</summary>
    public Task<IReadOnlyDictionary<string, EndpointUsageInfo>> GetEndpointTechnicalContactUrlUsageAsync(CancellationToken cancellationToken = default)
        => GetUsageAsync(q => q.Select(x => new UsageRow(x.TechnicalContactUrl, x.ParticipantScheme, x.ParticipantValue)), v => v, cancellationToken);

    /// <summary>The document types that have endpoints.</summary>
    public Task<IReadOnlyDictionary<string, EndpointUsageInfo>> GetEndpointDocumentTypeUsageAsync(CancellationToken cancellationToken = default)
        => GetUsageAsync(
            q => q.Select(x => new UsageRow(x.DocumentTypeScheme + SmpIdentifierHelper.UrlSchemeValueSeparator + x.DocumentTypeValue, x.ParticipantScheme, x.ParticipantValue)),
            v => v,
            cancellationToken);

    /// <summary>
    /// Replaces an endpoint URL everywhere, or in one service group. Access Points with the URL are changed too, but
    /// only for all service groups at once, because an Access Point is shared. Returns the number of endpoints changed.
    /// </summary>
    public async Task<int> UpdateAllEndpointUrlsAsync(ParticipantIdentifier? participantId, string oldUrl, string newUrl, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(oldUrl);
        CheckUrl(newUrl);
        if (oldUrl == newUrl)
        {
            return 0;
        }

        return await BulkUpdateAsync(
            "endpoint-url",
            async (db, ct) =>
            {
                var direct = InServiceGroup(db.Endpoints, participantId).Where(x => x.AccessPointId == null && x.EndpointReference == oldUrl);
                var changed = await UpdateAndTouchAsync(db, direct, q => q.ExecuteUpdateAsync(s => s.SetProperty(x => x.EndpointReference, newUrl), ct), ct);
                if (participantId is null)
                {
                    // Access Points nobody uses are left alone
                    var used = await db.AccessPoints.Where(a => a.EndpointReference == oldUrl && db.Endpoints.Any(x => x.AccessPointId == a.Id)).Select(a => a.Id).ToListAsync(ct);
                    changed += await UpdateAndTouchAsync(
                        db,
                        db.Endpoints.Where(x => used.Contains(x.AccessPointId!)),
                        q => q.CountAsync(ct),
                        ct);
                    await db.AccessPoints.Where(a => used.Contains(a.Id)).ExecuteUpdateAsync(s => s.SetProperty(a => a.EndpointReference, newUrl), ct);
                }

                return changed;
            },
            [participantId?.UriEncoded, oldUrl, newUrl],
            cancellationToken);
    }

    /// <summary>
    /// Replaces a certificate in all endpoints and Access Points, comparing without PEM header and white space.
    /// Returns the number of endpoints changed.
    /// </summary>
    public Task<int> UpdateAllEndpointCertificatesAsync(string oldCertificate, string newCertificate, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(newCertificate);
        var normalized = SmpCertificateHelper.GetNormalizedCertificate(oldCertificate);
        ArgumentException.ThrowIfNullOrEmpty(normalized, nameof(oldCertificate));
        return BulkUpdateAsync(
            "endpoint-certificate",
            async (db, ct) =>
            {
                // the stored texts differ in PEM headers and line breaks, so the distinct ones are compared here
                var stored = await db.Endpoints.Where(x => x.AccessPointId == null && x.Certificate != null).Select(x => x.Certificate!).Distinct().ToListAsync(ct);
                stored.RemoveAll(c => SmpCertificateHelper.GetNormalizedCertificate(c) != normalized);
                var changed = await UpdateAndTouchAsync(
                    db,
                    db.Endpoints.Where(x => x.AccessPointId == null && stored.Contains(x.Certificate!)),
                    q => q.ExecuteUpdateAsync(s => s.SetProperty(x => x.Certificate, newCertificate), ct),
                    ct);

                var accessPoints = await db.AccessPoints.Where(a => a.Certificate != null).Select(a => new { a.Id, a.Certificate }).ToListAsync(ct);
                var ids = accessPoints.Where(a => SmpCertificateHelper.GetNormalizedCertificate(a.Certificate) == normalized).Select(a => a.Id).ToList();
                changed += await UpdateAndTouchAsync(db, db.Endpoints.Where(x => ids.Contains(x.AccessPointId!)), q => q.CountAsync(ct), ct);
                await db.AccessPoints.Where(a => ids.Contains(a.Id)).ExecuteUpdateAsync(s => s.SetProperty(a => a.Certificate, newCertificate), ct);
                return changed;
            },
            [],
            cancellationToken);
    }

    /// <summary>Replaces a technical contact URL everywhere, or in one service group. Returns the number of endpoints changed.</summary>
    public Task<int> UpdateAllEndpointTechnicalContactUrlsAsync(ParticipantIdentifier? participantId, string oldUrl, string newUrl, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(oldUrl);
        CheckUrl(newUrl);
        return BulkUpdateAsync(
            "endpoint-technical-contact-url",
            (db, ct) => UpdateAndTouchAsync(
                db,
                InServiceGroup(db.Endpoints, participantId).Where(x => x.TechnicalContactUrl == oldUrl),
                q => q.ExecuteUpdateAsync(s => s.SetProperty(x => x.TechnicalContactUrl, newUrl), ct),
                ct),
            [participantId?.UriEncoded, oldUrl, newUrl],
            cancellationToken);
    }

    /// <summary>
    /// Changes the validity of all endpoints of a document type, everywhere or in one service group. Returns the
    /// number of endpoints changed.
    /// </summary>
    public Task<int> UpdateAllEndpointValidityAsync(
        DocumentTypeIdentifier documentTypeId,
        ParticipantIdentifier? participantId,
        bool changeActivation,
        DateTimeOffset? newActivation,
        bool changeExpiration,
        DateTimeOffset? newExpiration,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(documentTypeId);
        if (!changeActivation && !changeExpiration)
        {
            throw new ArgumentException("At least one date must be changed", nameof(changeActivation));
        }

        return BulkUpdateAsync(
            "endpoint-validity",
            (db, ct) => UpdateAndTouchAsync(
                db,
                InServiceGroup(db.Endpoints, participantId).Where(x => x.DocumentTypeScheme == documentTypeId.Scheme && x.DocumentTypeValue == documentTypeId.Value),
                q => q.ExecuteUpdateAsync(
                    s => s.SetProperty(x => x.ServiceActivation, x => changeActivation ? newActivation : x.ServiceActivation)
                        .SetProperty(x => x.ServiceExpiration, x => changeExpiration ? newExpiration : x.ServiceExpiration),
                    ct),
                ct),
            [documentTypeId.UriEncoded, participantId?.UriEncoded, changeActivation, newActivation, changeExpiration, newExpiration],
            cancellationToken);
    }

    /// <summary>
    /// Lets all endpoints that keep the certificate (and, when asked, the URL) of an Access Point directly reference
    /// the Access Point instead. Returns the number of endpoints changed; 0 for an Access Point without a certificate.
    /// </summary>
    /// <remarks>Without <paramref name="requireSameUrl"/> the endpoints take the URL of the Access Point.</remarks>
    public Task<int> UseAccessPointForMatchingEndpointsAsync(string accessPointId, bool requireSameUrl = true, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(accessPointId);
        return BulkUpdateAsync(
            "use-access-point",
            async (db, ct) =>
            {
                var accessPoint = await db.AccessPoints.AsNoTracking().SingleOrDefaultAsync(a => a.Id == accessPointId, ct);
                var normalized = SmpCertificateHelper.GetNormalizedCertificate(accessPoint?.Certificate);
                if (accessPoint is null || normalized.Length == 0)
                {
                    return 0;
                }

                var stored = await db.Endpoints.Where(x => x.AccessPointId == null && x.Certificate != null).Select(x => x.Certificate!).Distinct().ToListAsync(ct);
                stored.RemoveAll(c => SmpCertificateHelper.GetNormalizedCertificate(c) != normalized);
                var query = db.Endpoints.Where(x => x.AccessPointId == null && stored.Contains(x.Certificate!));
                if (requireSameUrl)
                {
                    var url = accessPoint.EndpointReference ?? string.Empty;
                    query = query.Where(x => (x.EndpointReference ?? string.Empty) == url);
                }

                return await UpdateAndTouchAsync(
                    db,
                    query,
                    q => q.ExecuteUpdateAsync(
                        s => s.SetProperty(x => x.AccessPointId, accessPointId)
                            .SetProperty(x => x.EndpointReference, (string?)null)
                            .SetProperty(x => x.Certificate, (string?)null),
                        ct),
                    ct);
            },
            [accessPointId, requireSameUrl],
            cancellationToken);
    }

    /// <summary>
    /// Sets the last modification of the service groups of the endpoints, then runs the update. The order matters: the
    /// update may take the endpoints out of the query, and the service groups are locked first as in every other change.
    /// The caller holds <see cref="SmpManagerServices.LockSharedEndpointDataAsync"/>, so no endpoint comes in between.
    /// </summary>
    internal async Task<int> UpdateAndTouchAsync(SmpDbContext db, IQueryable<EndpointRow> endpoints, Func<IQueryable<EndpointRow>, Task<int>> update, CancellationToken cancellationToken)
    {
        var serviceGroups = db.ServiceGroups
            .Where(g => endpoints.Any(x => x.ParticipantScheme == g.ParticipantScheme && x.ParticipantValue == g.ParticipantValue));

        // locks them; the time is taken after that, so that it never goes back
        await serviceGroups.ExecuteUpdateAsync(s => s.SetProperty(g => g.LastModified, g => g.LastModified), cancellationToken);
        var now = services.UtcNow;
        await serviceGroups.ExecuteUpdateAsync(s => s.SetProperty(g => g.LastModified, now), cancellationToken);
        return await update(endpoints);
    }

    private async Task<int> BulkUpdateAsync(string action, Func<SmpDbContext, CancellationToken, Task<int>> update, object?[] details, CancellationToken cancellationToken)
    {
        int changed;
        await using (var db = await services.CreateContextAsync(cancellationToken))
        {
            // it changes any number of rows, and may wait for another bulk change before
            db.Database.SetCommandTimeout(0);
            await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
            await services.LockSharedEndpointDataAsync(db, cancellationToken);
            changed = await update(db, cancellationToken);
            await transaction.CommitAsync(CancellationToken.None);
        }

        await services.Auditor.AuditAsync(AuditActionType.Modify, true, AuditObjectTypes.ServiceInformation, [action, .. details, changed]);
        if (changed > 0)
        {
            await services.NotifyAsync(l => l.EndpointsChangedAsync());
        }

        return changed;
    }

    private async Task<IReadOnlyDictionary<string, EndpointUsageInfo>> GetUsageAsync(
        Func<IQueryable<EndpointRow>, IQueryable<UsageRow>> select,
        Func<string?, string?> getKey,
        CancellationToken cancellationToken,
        bool keepEmpty = false)
    {
        await using var db = await services.CreateContextAsync(cancellationToken);
        var rows = await select(db.Endpoints).ToListAsync(cancellationToken);
        return rows
            .Select(r => (Key: getKey(r.Value) ?? string.Empty, ServiceGroupId: SmpIdentifierHelper.GetUriEncoded(r.Scheme, r.Participant)))
            .Where(r => keepEmpty || r.Key.Length > 0)
            .GroupBy(r => r.Key)
            .ToDictionary(g => g.Key, g => new EndpointUsageInfo(g.Count(), g.Select(r => r.ServiceGroupId).ToHashSet()));
    }

    private static IQueryable<EndpointRow> InServiceGroup(IQueryable<EndpointRow> query, ParticipantIdentifier? participantId)
        => participantId is null ? query : query.Of(participantId);

    /// <summary>
    /// Only what has an endpoint: a service information without any is as good as none, as in phoss-SMP, whose joins
    /// leave it out. It stays when its last process is deleted.
    /// </summary>
    private static IQueryable<ServiceMetadataRow> WithEndpoints(IQueryable<ServiceMetadataRow> query)
        => query.Where(x => x.Processes.Any(p => p.Endpoints.Any()));

    // a query for each level: one alone would repeat the extensions on the row of every endpoint. All of them see the same
    // state only in a transaction of BeginReadAsync, or with the locks of a save
    private static IQueryable<ServiceMetadataRow> Load(IQueryable<ServiceMetadataRow> query)
        => query.AsNoTracking().Include(x => x.Processes).ThenInclude(p => p.Endpoints).ThenInclude(e => e.AccessPoint).AsSplitQuery();

    private static Task<IDbContextTransaction> BeginReadAsync(DbContext db, CancellationToken cancellationToken)
        => db.Database.BeginTransactionAsync(System.Data.IsolationLevel.RepeatableRead, cancellationToken);

    private static void CheckUrl(string url)
    {
        ArgumentNullException.ThrowIfNull(url);
        if (url.Length > EndpointReferenceMaxLength)
        {
            throw new SmpBadRequestException($"The URL may have at most {EndpointReferenceMaxLength} characters");
        }
    }

    /// <summary>Why the service information can not be saved (a value too long), or <c>null</c>; nothing is saved.</summary>
    public async Task<string?> FindErrorAsync(SmpServiceInformation serviceInformation, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(serviceInformation);
        await using var db = await services.CreateContextAsync(cancellationToken);
        return SmpRowChecker.FindError(db, ToRow(serviceInformation));
    }

    internal static ServiceMetadataRow ToRow(SmpServiceInformation info) => new()
    {
        ParticipantScheme = info.ParticipantId.Scheme,
        ParticipantValue = info.ParticipantId.Value,
        DocumentTypeScheme = info.DocumentTypeId.Scheme,
        DocumentTypeValue = info.DocumentTypeId.Value,
        Extension = info.Extensions.ToJsonString(),
        Processes = [.. info.Processes.Select(p => new ProcessRow
        {
            ProcessScheme = p.ProcessId.Scheme,
            ProcessValue = p.ProcessId.Value,
            Extension = p.Extensions.ToJsonString(),
            Endpoints = [.. p.Endpoints.Select(ToRow)],
        })],
    };

    /// <summary>
    /// Whether every Access Point the endpoints use exists. Asked under
    /// <see cref="SmpManagerServices.LockForSavingEndpointsAsync"/>, which keeps them until the end of the transaction:
    /// the database has no foreign key for them, as in phoss-SMP.
    /// </summary>
    internal static async Task<bool> HasAllAccessPointsAsync(SmpDbContext db, IEnumerable<SmpServiceInformation> serviceInformation, CancellationToken cancellationToken)
    {
        var ids = serviceInformation.SelectMany(i => i.AllEndpoints).Select(e => e.AccessPointId).OfType<string>().Distinct(StringComparer.Ordinal).ToArray();
        return ids.Length == 0 || await db.AccessPoints.CountAsync(a => ids.Contains(a.Id), cancellationToken) == ids.Length;
    }

    private static EndpointRow ToRow(SmpEndpoint endpoint) => new()
    {
        Id = endpoint.Id,
        AccessPointId = endpoint.AccessPointId,
        // of an endpoint with an Access Point both columns are NULL, else they are at least empty, as in phoss-SMP
        EndpointReference = endpoint.AccessPoint is null ? endpoint.DirectEndpointReference ?? string.Empty : null,
        Certificate = endpoint.AccessPoint is null ? endpoint.DirectCertificate ?? string.Empty : null,
        RequireBusinessLevelSignature = endpoint.RequireBusinessLevelSignature,
        MinimumAuthenticationLevel = NullIfEmpty(endpoint.MinimumAuthenticationLevel),
        ServiceActivation = endpoint.ServiceActivation,
        ServiceExpiration = endpoint.ServiceExpiration,
        ServiceDescription = endpoint.ServiceDescription ?? string.Empty,
        TechnicalContactUrl = endpoint.TechnicalContactUrl ?? string.Empty,
        TechnicalInformationUrl = NullIfEmpty(endpoint.TechnicalInformationUrl),
        TransportProfile = endpoint.TransportProfile,
        Extension = endpoint.Extensions.ToJsonString(),
    };

    private static SmpServiceInformation ToDomain(ServiceMetadataRow row) => new(
        new ParticipantIdentifier(row.ParticipantScheme, row.ParticipantValue),
        new DocumentTypeIdentifier(row.DocumentTypeScheme, row.DocumentTypeValue),
        row.Processes
            .Where(p => p.Endpoints.Count > 0)
            .OrderBy(p => p.ProcessScheme, StringComparer.Ordinal).ThenBy(p => p.ProcessValue, StringComparer.Ordinal)
            .Select(p => new SmpProcess(
                new ProcessIdentifier(p.ProcessScheme, p.ProcessValue),
                p.Endpoints.OrderBy(e => e.TransportProfile, StringComparer.Ordinal).ThenBy(e => e.Id, StringComparer.Ordinal).Select(ToDomain),
                p.Extension)),
        row.Extension);

    private static SmpEndpoint ToDomain(EndpointRow row)
    {
        var endpoint = row.AccessPoint is null
            ? new SmpEndpoint(row.Id, row.TransportProfile, row.EndpointReference, row.Certificate)
            : new SmpEndpoint(row.Id, row.TransportProfile, AccessPointManager.ToDomain(row.AccessPoint));
        endpoint.RequireBusinessLevelSignature = row.RequireBusinessLevelSignature;
        endpoint.MinimumAuthenticationLevel = row.MinimumAuthenticationLevel;
        endpoint.ServiceActivation = row.ServiceActivation;
        endpoint.ServiceExpiration = row.ServiceExpiration;
        endpoint.ServiceDescription = row.ServiceDescription;
        endpoint.TechnicalContactUrl = row.TechnicalContactUrl;
        endpoint.TechnicalInformationUrl = row.TechnicalInformationUrl;
        endpoint.Extensions.SetExtensionAsString(row.Extension);
        return endpoint;
    }

    private static string? NullIfEmpty(string? value) => string.IsNullOrEmpty(value) ? null : value;

    private sealed record UsageRow(string? Value, string Scheme, string Participant);
}
