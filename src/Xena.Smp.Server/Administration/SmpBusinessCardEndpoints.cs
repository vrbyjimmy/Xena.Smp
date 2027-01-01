// Xena.Smp - .NET port of phoss-SMP (https://github.com/phax/phoss-smp). Copyright 2026-2027 Jakub Vrbata.
// Licensed under the Apache License, Version 2.0 (see LICENSE).

using System.Net.Mail;
using System.Security.Claims;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;
using Xena.Smp.Data.Managers;
using Xena.Smp.Domain;
using Xena.Smp.Identifiers;
using Xena.Smp.Paging;
using Xena.Smp.Server.Caching;
using Xena.Smp.Server.PeppolDirectory;
using Xena.Smp.Server.Rest;

namespace Xena.Smp.Server.Administration;

/// <summary>A name of a business entity, in a language or without one.</summary>
public sealed record BusinessCardNameModel(string Name, string? LanguageCode);

/// <summary>A further identifier of a business entity.</summary>
public sealed record BusinessCardIdentifierModel(string Scheme, string Value);

/// <summary>A contact of a business entity.</summary>
public sealed record BusinessCardContactModel(string? Type, string? Name, string? PhoneNumber, string? Email);

/// <summary>A business entity.</summary>
public sealed record BusinessCardEntityModel
{
    /// <summary>The ID, <c>null</c> for a new one.</summary>
    public required string? Id { get; init; }

    /// <summary>The names, at least one.</summary>
    public required IReadOnlyList<BusinessCardNameModel> Names { get; init; }

    /// <summary>The country: two letters.</summary>
    public required string CountryCode { get; init; }

    /// <summary>The place, such as an address.</summary>
    public required string? GeographicalInformation { get; init; }

    /// <summary>Further identifiers.</summary>
    public required IReadOnlyList<BusinessCardIdentifierModel> Identifiers { get; init; }

    /// <summary>The URLs of web sites.</summary>
    public required IReadOnlyList<string> WebsiteUris { get; init; }

    /// <summary>The contacts.</summary>
    public required IReadOnlyList<BusinessCardContactModel> Contacts { get; init; }

    /// <summary>Anything else.</summary>
    public required string? AdditionalInformation { get; init; }

    /// <summary>The date of the registration.</summary>
    public required DateOnly? RegistrationDate { get; init; }
}

/// <summary>A new business card.</summary>
public sealed record NewBusinessCardRequest(string ServiceGroupId, IReadOnlyList<BusinessCardEntityModel> Entities);

/// <summary>A change of a business card: all entities, and the version that was read before.</summary>
public sealed record ChangeBusinessCardRequest(string Version, IReadOnlyList<BusinessCardEntityModel> Entities);

/// <summary>A business card.</summary>
public sealed record BusinessCardResponse(string Version, string ServiceGroupId, IReadOnlyList<BusinessCardEntityModel> Entities);

/// <summary>A business card in the list: its entities by name and country.</summary>
public sealed record BusinessCardSummary(string ServiceGroupId, IReadOnlyList<BusinessCardEntitySummary> Entities);

/// <summary>A business entity in the list.</summary>
public sealed record BusinessCardEntitySummary(string Name, string CountryCode, int IdentifierCount, int ContactCount);

/// <summary>A job that runs in the background; its result is among the jobs when it is done.</summary>
public sealed record StartedJobResponse(string JobId);

/// <summary>The business cards, and sending them to the Peppol Directory.</summary>
internal static class SmpBusinessCardEndpoints
{
    public static void Map(IEndpointRouteBuilder api)
    {
        api.MapGet("/business-cards", async (string? search, int? skip, int? take, bool? descending, BusinessCardManager manager, CancellationToken cancellationToken) =>
        {
            var page = await manager.GetPageAsync(SmpUserEndpoints.GetPaging(skip, take) with { Descending = descending ?? false }, search, cancellationToken);
            return new PagedResult<BusinessCardSummary>(
                [.. page.Items.Select(c => new BusinessCardSummary(c.Id, [.. c.Entities.Select(e => new BusinessCardEntitySummary(GetName(e), e.CountryCode, e.Identifiers.Count, e.Contacts.Count))]))],
                page.TotalCount);
        });

        api.MapGet("/business-card", async (string serviceGroupId, SmpFormReader forms, BusinessCardManager manager, CancellationToken cancellationToken)
            => await GetAsync(forms.ParseParticipant(serviceGroupId), manager, cancellationToken));

        api.MapPost("/business-cards", async (NewBusinessCardRequest request, SmpFormReader forms, ServiceGroupManager serviceGroups, BusinessCardManager manager, CancellationToken cancellationToken) =>
        {
            var errors = new SmpFormErrors();
            var participant = await SmpEndpointEndpoints.ReadServiceGroupAsync(request.ServiceGroupId, forms, serviceGroups, errors, cancellationToken);
            var entities = ReadEntities(request.Entities, [], errors);
            errors.ThrowIfAny();
            await manager.CreateAsync(new SmpBusinessCard(participant!, entities), cancellationToken);
            return TypedResults.Created((string?)null, await GetAsync(participant!, manager, cancellationToken));
        });

        api.MapPut("/business-card", async (string serviceGroupId, ChangeBusinessCardRequest request, SmpFormReader forms, BusinessCardManager manager, CancellationToken cancellationToken) =>
        {
            var participant = forms.ParseParticipant(serviceGroupId);
            var current = await manager.GetAsync(participant, cancellationToken) ?? throw NotFound(participant);
            var errors = new SmpFormErrors();
            var entities = ReadEntities(request.Entities, [.. current.Entities.Select(e => e.Id)], errors);
            errors.ThrowIfAny();
            await manager.UpdateVersionAsync(new SmpBusinessCard(participant, entities), request.Version, cancellationToken);
            return await GetAsync(participant, manager, cancellationToken);
        });

        api.MapDelete("/business-card", async (string serviceGroupId, SmpFormReader forms, BusinessCardManager manager, CancellationToken cancellationToken) =>
        {
            var participant = forms.ParseParticipant(serviceGroupId);
            return await manager.DeleteAsync(participant, cancellationToken: cancellationToken) ? TypedResults.NoContent() : throw NotFound(participant);
        });

        api.MapPost("/business-card/push", async (
            string serviceGroupId, SmpFormReader forms, BusinessCardManager manager, SmpPublicDataCache cache, SmpDirectoryClient directory, CancellationToken cancellationToken) =>
        {
            var participant = forms.ParseParticipant(serviceGroupId);
            var settings = await SmpDirectoryPush.GetSettingsAsync(cache, cancellationToken);
            if (!await manager.ContainsAsync(participant, cancellationToken))
            {
                throw NotFound(participant);
            }

            try
            {
                await directory.AddAsync(settings, participant, cancellationToken);
            }
            catch (SmpDirectoryException ex)
            {
                // the reason is the Directory's, and the user can do something about it
                throw new SmpAdminException(StatusCodes.Status502BadGateway, "DirectoryFailed", ex.Message);
            }

            return TypedResults.NoContent();
        });

        api.MapPost("/business-cards/push", async (SmpDirectoryPush push, ClaimsPrincipal user, CancellationToken cancellationToken)
            => TypedResults.Accepted((string?)null, new StartedJobResponse(await push.StartAsync(user.FindFirstValue(ClaimTypes.NameIdentifier)!, cancellationToken))));
    }

    /// <summary>The name that stands for the card in lists: the first name of the first entity.</summary>
    public static string? GetName(SmpBusinessCard? card) => card is { Entities.Count: > 0 } ? GetName(card.Entities[0]) : null;

    private static string GetName(SmpBusinessCardEntity entity) => entity.Names.Count == 0 ? string.Empty : entity.Names[0].Name;

    private static SmpNotFoundException NotFound(ParticipantIdentifier id) => new($"The service group '{id.UriEncoded}' has no business card");

    private static async Task<BusinessCardResponse> GetAsync(ParticipantIdentifier participant, BusinessCardManager manager, CancellationToken cancellationToken)
    {
        var card = await manager.GetAsync(participant, cancellationToken) ?? throw NotFound(participant);
        return new BusinessCardResponse(
            BusinessCardManager.GetVersion(card),
            card.Id,
            [.. card.Entities.Select(e => new BusinessCardEntityModel
            {
                Id = e.Id,
                Names = [.. e.Names.Select(n => new BusinessCardNameModel(n.Name, n.LanguageCode))],
                CountryCode = e.CountryCode,
                GeographicalInformation = e.GeographicalInformation,
                Identifiers = [.. e.Identifiers.Select(i => new BusinessCardIdentifierModel(i.Scheme, i.Value))],
                WebsiteUris = e.WebsiteUris,
                Contacts = [.. e.Contacts.Select(c => new BusinessCardContactModel(c.Type, c.Name, c.PhoneNumber, c.Email))],
                AdditionalInformation = e.AdditionalInformation,
                RegistrationDate = e.RegistrationDate,
            })]);
    }

    private static List<SmpBusinessCardEntity> ReadEntities(IReadOnlyList<BusinessCardEntityModel> models, HashSet<string> existingIds, SmpFormErrors errors)
    {
        var entities = new List<SmpBusinessCardEntity>();
        if (models.Count == 0)
        {
            errors.Add("entities", "Required", "A business card needs at least one business entity");
        }

        // the entities are in the order of their IDs: with a new one all get new IDs, else it could come before those of
        // phoss-SMP. An ID belongs to this card alone, and to one of its entities.
        var ids = models.Select(m => m?.Id).ToList();
        var keepsIds = ids.TrueForAll(id => id is not null && existingIds.Contains(id)) && ids.Distinct().Count() == ids.Count;
        for (var i = 0; i < models.Count; i++)
        {
            var field = $"entities[{i}]";
            var model = models[i] ?? throw new SmpBadRequestException("A business entity is missing");

            var entity = new SmpBusinessCardEntity(keepsIds ? model.Id : null)
            {
                CountryCode = ReadLetters(model.CountryCode, field + ".countryCode", "The country code", errors)?.ToUpperInvariant() ?? string.Empty,
                GeographicalInformation = SmpFormReader.Trim(model.GeographicalInformation),
                AdditionalInformation = SmpFormReader.Trim(model.AdditionalInformation),
                RegistrationDate = model.RegistrationDate,
            };
            if (entity.CountryCode.Length == 0 && string.IsNullOrWhiteSpace(model.CountryCode))
            {
                errors.Add(field + ".countryCode", "Required", "The country code is missing");
            }

            ReadLists(model, entity, field, errors);
            entities.Add(entity);
        }

        return entities;
    }

    private static void ReadLists(BusinessCardEntityModel model, SmpBusinessCardEntity entity, string field, SmpFormErrors errors)
    {
        if (model.Names.Count == 0)
        {
            errors.Add(field + ".names", "Required", "A business entity needs a name");
        }

        for (var i = 0; i < model.Names.Count; i++)
        {
            entity.Names.Add(new SmpBusinessCardName(
                SmpFormReader.ReadRequired(model.Names[i]?.Name, $"{field}.names[{i}].name", "The name", errors),
                ReadLetters(model.Names[i]?.LanguageCode, $"{field}.names[{i}].languageCode", "The language code", errors)?.ToLowerInvariant()));
        }

        for (var i = 0; i < model.Identifiers.Count; i++)
        {
            entity.Identifiers.Add(new SmpBusinessCardIdentifier(
                SmpFormReader.ReadRequired(model.Identifiers[i]?.Scheme, $"{field}.identifiers[{i}].scheme", "The scheme of the identifier", errors),
                SmpFormReader.ReadRequired(model.Identifiers[i]?.Value, $"{field}.identifiers[{i}].value", "The value of the identifier", errors)));
        }

        for (var i = 0; i < model.WebsiteUris.Count; i++)
        {
            entity.WebsiteUris.Add(SmpFormReader.ReadUrl(model.WebsiteUris[i], $"{field}.websiteUris[{i}]", "The web site", int.MaxValue, errors));
        }

        for (var i = 0; i < model.Contacts.Count; i++)
        {
            var email = SmpFormReader.Trim(model.Contacts[i]?.Email);
            if (email is not null && !(MailAddress.TryCreate(email, out var address) && address.Address == email))
            {
                errors.Add($"{field}.contacts[{i}].email", "InvalidEmail", "The e-mail address is not valid");
            }

            var contact = new SmpBusinessCardContact(
                SmpFormReader.Trim(model.Contacts[i]?.Type), SmpFormReader.Trim(model.Contacts[i]?.Name), SmpFormReader.Trim(model.Contacts[i]?.PhoneNumber), email);

            // an empty row of the form is none
            if ((contact.Type ?? contact.Name ?? contact.PhoneNumber ?? contact.Email) is not null)
            {
                entity.Contacts.Add(contact);
            }
        }
    }

    private static string? ReadLetters(string? code, string field, string name, SmpFormErrors errors)
    {
        var value = SmpFormReader.Trim(code);
        if (value is not null && !(value.Length == 2 && value.All(char.IsAsciiLetter)))
        {
            errors.Add(field, "InvalidCode", $"{name} must have two letters");
        }

        return value;
    }
}
