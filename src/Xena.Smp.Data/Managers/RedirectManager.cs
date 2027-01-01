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

/// <summary>Reads and changes redirects to other SMPs.</summary>
public sealed class RedirectManager(SmpManagerServices services)
{
    /// <summary>Sort column: the service group (the default).</summary>
    public const string ColumnServiceGroup = "servicegroup";

    /// <summary>Sort column: the document type.</summary>
    public const string ColumnDocumentType = "doctypeid";

    /// <summary>Sort column: the target URL.</summary>
    public const string ColumnTargetUrl = "targeturl";

    /// <summary>Creates the redirect of a service group and document type, or changes the existing one. Returns whether it is new.</summary>
    /// <exception cref="SmpNotFoundException">The service group does not exist.</exception>
    public async Task<bool> CreateOrUpdateAsync(SmpRedirect redirect, CancellationToken cancellationToken = default)
        => await CreateOrUpdateAsync(redirect, false, cancellationToken);

    /// <summary>
    /// Creates or updates a redirect; with <paramref name="replaceServiceInformation"/> the service information of the
    /// same document type is deleted in the same transaction. Returns whether it is new.
    /// </summary>
    public Task<bool> CreateOrUpdateAsync(SmpRedirect redirect, bool replaceServiceInformation, CancellationToken cancellationToken = default)
        => SaveAsync(redirect, replaceServiceInformation, null, cancellationToken);

    /// <summary>The version of what <see cref="UpdateVersionAsync"/> changes.</summary>
    public static string GetVersion(SmpRedirect redirect)
    {
        ArgumentNullException.ThrowIfNull(redirect);
        return SmpRecordVersion.Of([], redirect.TargetHref, redirect.SubjectUniqueIdentifier, redirect.Certificate, redirect.Extensions.ToJsonString());
    }

    /// <summary>Creates a redirect of a document type that has neither a redirect nor endpoints.</summary>
    /// <exception cref="SmpNotFoundException">The service group does not exist.</exception>
    /// <exception cref="SmpConflictException">The document type has a redirect or endpoints.</exception>
    public Task CreateAsync(SmpRedirect redirect, CancellationToken cancellationToken = default)
        => SaveAsync(
            redirect,
            false,
            async (db, current) =>
            {
                if (current is not null)
                {
                    throw new SmpConflictException("The service group already has a redirect for this document type");
                }

                if (await db.Endpoints.Of(redirect.ParticipantId)
                    .AnyAsync(x => x.DocumentTypeScheme == redirect.DocumentTypeId.Scheme && x.DocumentTypeValue == redirect.DocumentTypeId.Value, cancellationToken))
                {
                    throw new SmpConflictException("The service group has endpoints for this document type. Delete them before you create a redirect");
                }
            },
            cancellationToken);

    /// <summary>Changes an existing redirect, if it still has the version.</summary>
    /// <exception cref="SmpNotFoundException">There is no such redirect.</exception>
    /// <exception cref="SmpOutdatedException">It was changed since.</exception>
    public Task UpdateVersionAsync(SmpRedirect redirect, string version, CancellationToken cancellationToken = default)
        => SaveAsync(
            redirect,
            false,
            (_, current) =>
            {
                SmpRecordVersion.Check(GetVersion(current ?? throw new SmpNotFoundException("The redirect does not exist")), version);
                return Task.CompletedTask;
            },
            cancellationToken);

    private async Task<bool> SaveAsync(SmpRedirect redirect, bool replaceServiceInformation, Func<SmpDbContext, SmpRedirect?, Task>? check, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(redirect);
        bool created;
        var serviceInformationDeleted = false;
        try
        {
            await using var db = await services.CreateContextAsync(cancellationToken);
            await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
            await services.TouchExistingServiceGroupAsync(db, redirect.ParticipantId, cancellationToken);
            var row = await db.Redirects.Of(redirect.ParticipantId).Of(redirect.DocumentTypeId).SingleOrDefaultAsync(cancellationToken);
            if (check is not null)
            {
                await check(db, row is null ? null : ToDomain(row));
            }

            created = row is null;
            if (row is null)
            {
                row = NewRow(redirect);
                db.Redirects.Add(row);
            }

            Fill(row, redirect);
            await db.SaveChangesAsync(cancellationToken);
            if (replaceServiceInformation)
            {
                serviceInformationDeleted = await db.ServiceMetadata.Of(redirect.ParticipantId).Of(redirect.DocumentTypeId).ExecuteDeleteAsync(cancellationToken) > 0;
            }

            await transaction.CommitAsync(CancellationToken.None);
        }
        catch (Exception ex)
        {
            await services.Auditor.AuditAsync(AuditActionType.Modify, false, AuditObjectTypes.Redirect, "set-all", redirect.Id);
            if (ex is SmpServerException or OperationCanceledException)
            {
                throw;
            }

            if (ex.IsInvalidValue())
            {
                throw new SmpBadRequestException("A value of the redirect is too long or has an invalid character", ex);
            }

            throw new SmpInternalErrorException($"Failed to save the redirect '{redirect.Id}'", ex);
        }

        object?[] details =
        [
            redirect.Id, redirect.ServiceGroupId, redirect.DocumentTypeId.UriEncoded, redirect.TargetHref,
            redirect.SubjectUniqueIdentifier, redirect.Certificate, redirect.Extensions.ToJsonString(),
        ];
        await (created
            ? services.Auditor.AuditAsync(AuditActionType.Create, true, AuditObjectTypes.Redirect, details)
            : services.Auditor.AuditAsync(AuditActionType.Modify, true, AuditObjectTypes.Redirect, ["set-all", .. details]));
        await services.NotifyAsync(l => l.RedirectSavedAsync(redirect, created));
        if (serviceInformationDeleted)
        {
            await services.Auditor.AuditAsync(AuditActionType.Delete, true, AuditObjectTypes.ServiceInformation, redirect.Id);
            await services.NotifyAsync(l => l.ServiceInformationDeletedAsync(redirect.ParticipantId, redirect.DocumentTypeId));
        }

        return created;
    }

    /// <summary>Why the redirect can not be saved (a value too long), or <c>null</c>; nothing is saved.</summary>
    public async Task<string?> FindErrorAsync(SmpRedirect redirect, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(redirect);
        await using var db = await services.CreateContextAsync(cancellationToken);
        return SmpRowChecker.FindError(db, ToRow(redirect));
    }

    internal static RedirectRow ToRow(SmpRedirect redirect)
    {
        var row = NewRow(redirect);
        Fill(row, redirect);
        return row;
    }

    private static RedirectRow NewRow(SmpRedirect redirect) => new()
    {
        ParticipantScheme = redirect.ParticipantId.Scheme,
        ParticipantValue = redirect.ParticipantId.Value,
        DocumentTypeScheme = redirect.DocumentTypeId.Scheme,
        DocumentTypeValue = redirect.DocumentTypeId.Value,
    };

    private static void Fill(RedirectRow row, SmpRedirect redirect)
    {
        row.RedirectionUrl = redirect.TargetHref;
        row.CertificateUid = redirect.SubjectUniqueIdentifier;
        row.Certificate = redirect.Certificate;
        row.Extension = redirect.Extensions.ToJsonString();
    }

    /// <summary>Deletes a redirect. Returns whether it was there.</summary>
    public async Task<bool> DeleteAsync(ParticipantIdentifier participantId, DocumentTypeIdentifier documentTypeId, CancellationToken cancellationToken = default)
    {
        await using var db = await services.CreateContextAsync(cancellationToken);
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await services.LockServiceGroupAsync(db, participantId, cancellationToken);
        var deleted = await db.Redirects.Of(participantId).Of(documentTypeId).ExecuteDeleteAsync(cancellationToken) > 0;
        if (deleted)
        {
            await services.TouchServiceGroupAsync(db, participantId, cancellationToken);
        }

        await transaction.CommitAsync(CancellationToken.None);
        var id = participantId.UriEncoded + "-" + documentTypeId.UriEncoded;
        await (deleted
            ? services.Auditor.AuditAsync(AuditActionType.Delete, true, AuditObjectTypes.Redirect, id)
            : services.Auditor.AuditAsync(AuditActionType.Delete, false, AuditObjectTypes.Redirect, "no-such-id", id));
        if (deleted)
        {
            await services.NotifyAsync(l => l.RedirectDeletedAsync(participantId, documentTypeId));
        }

        return deleted;
    }

    /// <summary>Deletes all redirects of a service group. Returns how many there were.</summary>
    public async Task<int> DeleteAllOfServiceGroupAsync(ParticipantIdentifier participantId, CancellationToken cancellationToken = default)
    {
        var count = 0;
        foreach (var redirect in await GetAllOfServiceGroupAsync(participantId, cancellationToken))
        {
            count += await DeleteAsync(participantId, redirect.DocumentTypeId, cancellationToken) ? 1 : 0;
        }

        return count;
    }

    /// <summary>The redirect of a service group and document type, or <c>null</c>.</summary>
    public async Task<SmpRedirect?> GetAsync(ParticipantIdentifier? participantId, DocumentTypeIdentifier? documentTypeId, CancellationToken cancellationToken = default)
    {
        if (participantId is null || documentTypeId is null)
        {
            return null;
        }

        await using var db = await services.CreateContextAsync(cancellationToken);
        var row = await db.Redirects.AsNoTracking().Of(participantId).Of(documentTypeId).SingleOrDefaultAsync(cancellationToken);
        return row is null ? null : ToDomain(row);
    }

    /// <summary>All redirects of a service group, by document type.</summary>
    public async Task<IReadOnlyList<SmpRedirect>> GetAllOfServiceGroupAsync(ParticipantIdentifier participantId, CancellationToken cancellationToken = default)
    {
        await using var db = await services.CreateContextAsync(cancellationToken);
        var rows = await db.Redirects.AsNoTracking().Of(participantId).OrderBy(x => x.DocumentTypeScheme).ThenBy(x => x.DocumentTypeValue).ToListAsync(cancellationToken);
        return rows.ConvertAll(ToDomain);
    }

    /// <summary>One page of the redirects whose service group, document type or target contains the search text (ignoring case).</summary>
    public async Task<PagedResult<SmpRedirect>> GetPageAsync(PagingSpec paging, string? searchText = null, CancellationToken cancellationToken = default)
    {
        await using var db = await services.CreateContextAsync(cancellationToken);
        var query = db.Redirects.AsNoTracking();
        if (QueryHelper.ContainsPattern(searchText) is { } pattern)
        {
            query = query.Where(x =>
                EF.Functions.ILike(x.ParticipantScheme + SmpIdentifierHelper.UrlSchemeValueSeparator + x.ParticipantValue, pattern, QueryHelper.Escape) ||
                EF.Functions.ILike(x.DocumentTypeScheme + SmpIdentifierHelper.UrlSchemeValueSeparator + x.DocumentTypeValue, pattern, QueryHelper.Escape) ||
                EF.Functions.ILike(x.RedirectionUrl, pattern, QueryHelper.Escape));
        }

        var total = await query.LongCountAsync(cancellationToken);
        if (paging.IsEmptyPage || total == 0)
        {
            return new PagedResult<SmpRedirect>([], total);
        }

        var ordered = (paging.SortColumn, paging.Descending) switch
        {
            (ColumnTargetUrl, false) => query.OrderBy(x => x.RedirectionUrl),
            (ColumnTargetUrl, true) => query.OrderByDescending(x => x.RedirectionUrl),
            (ColumnDocumentType, false) => query.OrderBy(x => x.DocumentTypeScheme).ThenBy(x => x.DocumentTypeValue),
            (ColumnDocumentType, true) => query.OrderByDescending(x => x.DocumentTypeScheme).ThenByDescending(x => x.DocumentTypeValue),
            (_, true) => query.OrderByDescending(x => x.ParticipantScheme).ThenByDescending(x => x.ParticipantValue),
            _ => query.OrderBy(x => x.ParticipantScheme).ThenBy(x => x.ParticipantValue),
        };
        var rows = await ordered
            .ThenBy(x => x.ParticipantScheme).ThenBy(x => x.ParticipantValue).ThenBy(x => x.DocumentTypeScheme).ThenBy(x => x.DocumentTypeValue)
            .Skip(paging.Skip).Take(paging.Take).ToListAsync(cancellationToken);
        return new PagedResult<SmpRedirect>(rows.ConvertAll(ToDomain), total);
    }

    /// <summary>The number of redirects.</summary>
    public async Task<long> GetCountAsync(CancellationToken cancellationToken = default)
    {
        await using var db = await services.CreateContextAsync(cancellationToken);
        return await db.Redirects.LongCountAsync(cancellationToken);
    }

    internal static SmpRedirect ToDomain(RedirectRow row) => new(
        new ParticipantIdentifier(row.ParticipantScheme, row.ParticipantValue),
        new DocumentTypeIdentifier(row.DocumentTypeScheme, row.DocumentTypeValue),
        row.RedirectionUrl,
        row.CertificateUid,
        row.Certificate,
        row.Extension);
}
