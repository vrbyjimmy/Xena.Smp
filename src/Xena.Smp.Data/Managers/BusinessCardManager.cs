// Xena.Smp - .NET port of phoss-SMP (https://github.com/phax/phoss-smp). Copyright 2026-2027 Jakub Vrbata.
// Ports the JDBC managers of phoss-smp-backend-sql, Copyright Philip Helger and contributors.
// Licensed under the Apache License, Version 2.0 (see LICENSE).

using System.Globalization;
using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using Xena.Smp.Audit;
using Xena.Smp.Data.Entities;
using Xena.Smp.Domain;
using Xena.Smp.Extensions;
using Xena.Smp.Identifiers;
using Xena.Smp.Paging;

namespace Xena.Smp.Data.Managers;

/// <summary>Reads and changes business cards. Each business entity is one row; lists are JSON texts as phoss-SMP writes them.</summary>
public sealed class BusinessCardManager(SmpManagerServices services)
{
    /// <summary>
    /// Creates the business card of a participant, or replaces all entities of the existing one. Returns whether it is new.
    /// </summary>
    /// <param name="businessCard">The business card.</param>
    /// <param name="syncToDirectory">Whether listeners shall publish the change to the Peppol Directory.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <exception cref="SmpNotFoundException">The service group does not exist.</exception>
    /// <exception cref="SmpBadRequestException">The card or an entity is incomplete.</exception>
    public Task<bool> CreateOrUpdateAsync(SmpBusinessCard businessCard, bool syncToDirectory = true, CancellationToken cancellationToken = default)
        => SaveAsync(businessCard, null, syncToDirectory, cancellationToken);

    /// <summary>The version of a business card, which changes with every value of it.</summary>
    public static string GetVersion(SmpBusinessCard businessCard)
    {
        ArgumentNullException.ThrowIfNull(businessCard);
        // without the IDs of identifiers and contacts: those that were stored without one get another at each read
        return SmpRecordVersion.Of([], businessCard.Entities.SelectMany(e => (IEnumerable<string?>)
        [
            e.Id, e.CountryCode, e.GeographicalInformation, e.AdditionalInformation, e.RegistrationDate?.ToString("O", CultureInfo.InvariantCulture),
            "names", .. e.Names.SelectMany(n => new[] { n.Name, n.LanguageCode }),
            "identifiers", .. e.Identifiers.SelectMany(i => new[] { i.Scheme, i.Value }),
            "websites", .. e.WebsiteUris,
            "contacts", .. e.Contacts.SelectMany(c => new[] { c.Type, c.Name, c.PhoneNumber, c.Email }),
        ]));
    }

    /// <summary>Creates the business card of a participant that has none.</summary>
    /// <exception cref="SmpConflictException">There is one already.</exception>
    /// <inheritdoc cref="CreateOrUpdateAsync"/>
    public Task CreateAsync(SmpBusinessCard businessCard, CancellationToken cancellationToken = default)
        => SaveAsync(
            businessCard,
            current =>
            {
                if (current is not null)
                {
                    throw new SmpConflictException($"The service group '{businessCard.Id}' already has a business card");
                }
            },
            true,
            cancellationToken);

    /// <summary>Replaces all entities of an existing business card, if it still has the version.</summary>
    /// <exception cref="SmpOutdatedException">It was changed since.</exception>
    /// <inheritdoc cref="CreateOrUpdateAsync"/>
    public Task UpdateVersionAsync(SmpBusinessCard businessCard, string version, CancellationToken cancellationToken = default)
        => SaveAsync(
            businessCard,
            current => SmpRecordVersion.Check(current is not null ? GetVersion(current) : throw new SmpNotFoundException($"The service group '{businessCard.Id}' has no business card"), version),
            true,
            cancellationToken);

    private async Task<bool> SaveAsync(SmpBusinessCard businessCard, Action<SmpBusinessCard?>? check, bool syncToDirectory, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(businessCard);
        if (FindIncomplete(businessCard) is { } error)
        {
            throw new SmpBadRequestException(error);
        }

        bool created;
        try
        {
            await using var db = await services.CreateContextAsync(cancellationToken);
            await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

            // the lock keeps two changes of one card apart; the last modification is that of the metadata, not of the card
            if (!await services.LockServiceGroupAsync(db, businessCard.ParticipantId, cancellationToken))
            {
                throw new SmpNotFoundException($"The service group with ID {businessCard.Id} does not exist!");
            }

            var pid = businessCard.Id;
            if (check is not null)
            {
                var rows = await db.BusinessEntities.AsNoTracking().Where(x => x.ParticipantId == pid).OrderBy(x => x.Id).ToListAsync(cancellationToken);
                check(rows.Count == 0 ? null : new SmpBusinessCard(businessCard.ParticipantId, rows.Select(ToDomain)));
            }

            created = await db.BusinessEntities.Where(x => x.ParticipantId == pid).ExecuteDeleteAsync(cancellationToken) == 0;
            db.BusinessEntities.AddRange(businessCard.Entities.Select(e => ToRow(pid, e)));
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(CancellationToken.None);
        }
        catch (Exception ex)
        {
            await services.Auditor.AuditAsync(AuditActionType.Modify, false, AuditObjectTypes.BusinessCard, "set-all", businessCard.Id);
            if (ex is SmpServerException or OperationCanceledException)
            {
                throw;
            }

            if (ex.IsInvalidValue())
            {
                throw new SmpBadRequestException("A value of the business card is too long or has an invalid character", ex);
            }

            throw new SmpInternalErrorException($"Failed to save the business card '{businessCard.Id}'", ex);
        }

        await (created
            ? services.Auditor.AuditAsync(AuditActionType.Create, true, AuditObjectTypes.BusinessCard, businessCard.Id, businessCard.Entities.Count)
            : services.Auditor.AuditAsync(AuditActionType.Modify, true, AuditObjectTypes.BusinessCard, "set-all", businessCard.Id, businessCard.Entities.Count));
        await services.NotifyAsync(l => l.BusinessCardSavedAsync(businessCard, syncToDirectory));
        return created;
    }

    /// <summary>Why the business card can not be saved (incomplete, a value too long), or <c>null</c>; nothing is saved.</summary>
    public async Task<string?> FindErrorAsync(SmpBusinessCard businessCard, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(businessCard);
        if (FindIncomplete(businessCard) is { } error)
        {
            return error;
        }

        foreach (var entity in businessCard.Entities)
        {
            await using var db = await services.CreateContextAsync(cancellationToken);
            if (SmpRowChecker.FindError(db, ToRow(businessCard.Id, entity)) is { } invalid)
            {
                return invalid;
            }
        }

        return null;
    }

    internal static string? FindIncomplete(SmpBusinessCard businessCard)
    {
        if (businessCard.Entities.Count == 0)
        {
            // the entities are the rows: a card of none could not be told from no card
            return "A business card needs at least one business entity";
        }

        if (businessCard.Entities.Exists(e => e.Names.Count == 0 || string.IsNullOrEmpty(e.CountryCode)))
        {
            return "Every business entity needs a name and a country code";
        }

        // as the schema of the published card wants them
        return businessCard.Entities.Exists(e => e.CountryCode.Length != 2 || e.Names.Exists(n => n.LanguageCode is { Length: not 2 }))
            ? "The country code and the language codes of a business entity must have 2 characters"
            : null;
    }

    /// <summary>Deletes the business card of a participant. Returns whether it was there.</summary>
    public async Task<bool> DeleteAsync(ParticipantIdentifier participantId, bool syncToDirectory = true, CancellationToken cancellationToken = default)
    {
        var pid = participantId.UriEncoded;
        int deleted;
        await using (var db = await services.CreateContextAsync(cancellationToken))
        {
            await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
            await services.LockServiceGroupAsync(db, participantId, cancellationToken);
            deleted = await db.BusinessEntities.Where(x => x.ParticipantId == pid).ExecuteDeleteAsync(cancellationToken);
            await transaction.CommitAsync(CancellationToken.None);
        }

        if (deleted == 0)
        {
            await services.Auditor.AuditAsync(AuditActionType.Delete, false, AuditObjectTypes.BusinessCard, pid, "no-such-id");
            return false;
        }

        await services.Auditor.AuditAsync(AuditActionType.Delete, true, AuditObjectTypes.BusinessCard, pid, deleted);
        await services.NotifyAsync(l => l.BusinessCardDeletedAsync(participantId, syncToDirectory));
        return true;
    }

    /// <summary>The business card of a participant, or <c>null</c>.</summary>
    public async Task<SmpBusinessCard?> GetAsync(ParticipantIdentifier? participantId, CancellationToken cancellationToken = default)
    {
        if (participantId is null)
        {
            return null;
        }

        var pid = participantId.UriEncoded;
        await using var db = await services.CreateContextAsync(cancellationToken);
        var rows = await db.BusinessEntities.AsNoTracking().Where(x => x.ParticipantId == pid).OrderBy(x => x.Id).ToListAsync(cancellationToken);
        return rows.Count == 0 ? null : new SmpBusinessCard(participantId, rows.Select(ToDomain));
    }

    /// <summary>The business cards among those of the participants.</summary>
    public async Task<IReadOnlyDictionary<ParticipantIdentifier, SmpBusinessCard>> GetAllOfAsync(
        IEnumerable<ParticipantIdentifier> participantIds, CancellationToken cancellationToken = default)
    {
        var ids = participantIds.ToDictionary(p => p.UriEncoded, StringComparer.Ordinal);
        var keys = ids.Keys.ToArray();
        await using var db = await services.CreateContextAsync(cancellationToken);
        var rows = await db.BusinessEntities.AsNoTracking().Where(x => keys.Contains(x.ParticipantId)).OrderBy(x => x.Id).ToListAsync(cancellationToken);
        return rows.GroupBy(x => x.ParticipantId).ToDictionary(g => ids[g.Key], g => new SmpBusinessCard(ids[g.Key], g.Select(ToDomain)));
    }

    /// <summary>Whether the participant has a business card.</summary>
    public async Task<bool> ContainsAsync(ParticipantIdentifier participantId, CancellationToken cancellationToken = default)
    {
        var pid = participantId.UriEncoded;
        await using var db = await services.CreateContextAsync(cancellationToken);
        return await db.BusinessEntities.AnyAsync(x => x.ParticipantId == pid, cancellationToken);
    }

    /// <summary>The participant identifiers (URI form) of all business cards.</summary>
    public async Task<IReadOnlyList<string>> GetAllIdsAsync(CancellationToken cancellationToken = default)
    {
        await using var db = await services.CreateContextAsync(cancellationToken);
        return await db.BusinessEntities.Select(x => x.ParticipantId).Distinct().OrderBy(x => x).ToListAsync(cancellationToken);
    }

    /// <summary>
    /// One page of the business cards whose participant identifier or any entity name contains the search text (ignoring
    /// case), by participant identifier. A found card has all its entities.
    /// </summary>
    public async Task<PagedResult<SmpBusinessCard>> GetPageAsync(PagingSpec paging, string? searchText = null, CancellationToken cancellationToken = default)
    {
        await using var db = await services.CreateContextAsync(cancellationToken);
        var query = db.BusinessEntities.AsNoTracking();
        if (QueryHelper.ContainsPattern(searchText) is { } pattern)
        {
            query = query.Where(x => EF.Functions.ILike(x.ParticipantId, pattern, QueryHelper.Escape) || EF.Functions.ILike(x.Name!, pattern, QueryHelper.Escape) || EF.Functions.ILike(x.Names!, pattern, QueryHelper.Escape));
        }

        var ids = query.Select(x => x.ParticipantId).Distinct();
        var total = await ids.LongCountAsync(cancellationToken);
        if (paging.IsEmptyPage || total == 0)
        {
            return new PagedResult<SmpBusinessCard>([], total);
        }

        var page = await (paging.Descending ? ids.OrderByDescending(x => x) : ids.OrderBy(x => x)).Skip(paging.Skip).Take(paging.Take).ToListAsync(cancellationToken);
        var rows = (await db.BusinessEntities.AsNoTracking().Where(x => page.Contains(x.ParticipantId)).OrderBy(x => x.Id).ToListAsync(cancellationToken))
            .ToLookup(x => x.ParticipantId);
        return new PagedResult<SmpBusinessCard>(
            [.. page.Select(id => (Id: SmpIdentifierHelper.ParseParticipant(id), Rows: rows[id])).Where(x => x.Id is not null).Select(x => new SmpBusinessCard(x.Id!, x.Rows.Select(ToDomain)))],
            total);
    }

    /// <summary>The number of business cards.</summary>
    public async Task<long> GetCountAsync(CancellationToken cancellationToken = default)
    {
        await using var db = await services.CreateContextAsync(cancellationToken);
        return await db.BusinessEntities.Select(x => x.ParticipantId).Distinct().LongCountAsync(cancellationToken);
    }

    internal static BusinessEntityRow ToRow(string participantId, SmpBusinessCardEntity entity) => new()
    {
        Id = entity.Id,
        ParticipantId = participantId,
        Name = entity.IsSingleNameWithoutLanguage ? entity.Names[0].Name : null,
        Names = entity.IsSingleNameWithoutLanguage ? null : SmpJson.Write(entity.NamesToJson()),
        CountryCode = entity.CountryCode,
        GeographicalInformation = entity.GeographicalInformation,
        Identifiers = SmpJson.Write(new JsonArray([.. entity.Identifiers.Select(i => (JsonNode)CreateObject(("id", i.Id), ("scheme", i.Scheme), ("value", i.Value)))])),
        WebsiteUris = SmpJson.Write(new JsonArray([.. entity.WebsiteUris.Select(u => (JsonNode)JsonValue.Create(u))])),
        Contacts = SmpJson.Write(new JsonArray([.. entity.Contacts.Select(c => (JsonNode)CreateObject(
            ("id", c.Id), ("type", c.Type), ("name", c.Name), ("phone", c.PhoneNumber), ("email", c.Email)))])),
        AdditionalInformation = entity.AdditionalInformation,
        RegistrationDate = entity.RegistrationDate,
    };

    private static JsonObject CreateObject(params (string Name, string? Value)[] members)
        => new(members.Where(m => m.Value is not null).Select(m => KeyValuePair.Create<string, JsonNode?>(m.Name, m.Value)));

    private static SmpBusinessCardEntity ToDomain(BusinessEntityRow row)
    {
        var entity = new SmpBusinessCardEntity(row.Id)
        {
            CountryCode = row.CountryCode,
            GeographicalInformation = row.GeographicalInformation,
            AdditionalInformation = row.AdditionalInformation,
            RegistrationDate = row.RegistrationDate,
        };
        if (!string.IsNullOrEmpty(row.Names))
        {
            entity.Names.AddRange(Objects(row.Names).Select(SmpBusinessCardName.FromJson).OfType<SmpBusinessCardName>());
        }
        else if (!string.IsNullOrEmpty(row.Name))
        {
            entity.Names.Add(new SmpBusinessCardName(row.Name, null));
        }

        entity.Identifiers.AddRange(Objects(row.Identifiers).Select(o => new SmpBusinessCardIdentifier(
            SmpJson.GetString(o, "id") ?? Guid.NewGuid().ToString(), SmpJson.GetString(o, "scheme") ?? string.Empty, SmpJson.GetString(o, "value") ?? string.Empty)));
        entity.WebsiteUris.AddRange((SmpJson.TryParse(row.WebsiteUris) as JsonArray)?.OfType<JsonValue>().Select(v => v.ToString()) ?? []);
        entity.Contacts.AddRange(Objects(row.Contacts).Select(o => new SmpBusinessCardContact(
            SmpJson.GetString(o, "id") ?? Guid.NewGuid().ToString(), SmpJson.GetString(o, "type"), SmpJson.GetString(o, "name"), SmpJson.GetString(o, "phone"), SmpJson.GetString(o, "email"))));
        return entity;
    }

    private static IEnumerable<JsonObject> Objects(string? json) => (SmpJson.TryParse(json) as JsonArray)?.OfType<JsonObject>() ?? [];
}
