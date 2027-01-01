// Xena.Smp - .NET port of phoss-SMP (https://github.com/phax/phoss-smp). Copyright 2026-2027 Jakub Vrbata.
// Licensed under the Apache License, Version 2.0 (see LICENSE).

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Options;
using Xena.Smp.Data.Managers;
using Xena.Smp.Domain;
using Xena.Smp.Identifiers;
using Xena.Smp.Paging;

namespace Xena.Smp.Server.Administration;

/// <summary>A custom property.</summary>
public sealed record CustomPropertyModel(SgCustomPropertyType Type, string Name, string Value);

/// <summary>What is entered for a service group.</summary>
public abstract record ServiceGroupRequest
{
    /// <summary>The ID of the owner.</summary>
    public required string OwnerId { get; init; }

    /// <summary>The extension: XML or JSON.</summary>
    public required string? Extension { get; init; }

    /// <summary>All custom properties.</summary>
    public required IReadOnlyList<CustomPropertyModel> CustomProperties { get; init; }
}

/// <summary>A new service group.</summary>
public sealed record NewServiceGroupRequest : ServiceGroupRequest
{
    /// <summary>The participant.</summary>
    public required IdentifierRequest Participant { get; init; }

    /// <summary>Whether to register the participant in the SML, when the SML is used.</summary>
    public required bool CreateInSml { get; init; }
}

/// <summary>A change of a service group.</summary>
public sealed record ChangeServiceGroupRequest : ServiceGroupRequest
{
    /// <summary>The version that was read before.</summary>
    public required string Version { get; init; }
}

/// <summary>A service group in the list.</summary>
public sealed record ServiceGroupSummary(
    IdentifierResponse Participant, string OwnerId, string? OwnerName, string? BusinessCardName, bool HasExtension, string? Extension, int CustomPropertyCount, int DocumentTypeCount, int ProcessCount, int EndpointCount);

/// <summary>A service group with everything below it but the content of the business card.</summary>
public sealed record ServiceGroupResponse(
    string Version,
    IdentifierResponse Participant,
    string OwnerId,
    string? OwnerName,
    DateTimeOffset? LastModified,
    string? Extension,
    IReadOnlyList<CustomPropertyModel> CustomProperties,
    bool HasBusinessCard,
    IReadOnlyList<ServiceInformationResponse> ServiceInformation,
    IReadOnlyList<RedirectSummary> Redirects);

/// <summary>The service groups. As in phoss-SMP, every user of the administration may change all of them, not only the owner.</summary>
internal static class SmpServiceGroupEndpoints
{
    public static void Map(IEndpointRouteBuilder api)
    {
        api.MapGet("/service-groups", async (
            string? search, int? skip, int? take, string? sort, bool? descending, ServiceGroupManager manager, ServiceInformationManager information, BusinessCardManager cards, UserDirectory directory, IOptions<SmpServerOptions> options,
            CancellationToken cancellationToken) =>
        {
            var page = await manager.GetPageAsync(SmpUserEndpoints.GetPaging(skip, take) with { SortColumn = sort, Descending = descending ?? false }, search, cancellationToken: cancellationToken);
            var ids = page.Items.Select(sg => sg.ParticipantId).ToList();
            var names = await directory.GetNamesAsync(page.Items.Select(sg => sg.OwnerId), cancellationToken);
            var counts = await information.GetCountsAsync(ids, cancellationToken);
            var businessCards = await cards.GetAllOfAsync(ids, cancellationToken);
            return new PagedResult<ServiceGroupSummary>(
                [.. page.Items.Select(sg =>
                {
                    var count = counts.GetValueOrDefault(sg.ParticipantId) ?? new SmpServiceCounts(0, 0, 0);
                    return new ServiceGroupSummary(
                        IdentifierResponse.Of(sg.ParticipantId), sg.OwnerId, names.GetValueOrDefault(sg.OwnerId), SmpBusinessCardEndpoints.GetName(businessCards.GetValueOrDefault(sg.ParticipantId)),
                        !sg.Extensions.IsEmpty, options.Value.Administration.ShowExtensions ? SmpFormReader.GetExtensionText(sg.Extensions) : null, sg.CustomProperties?.Count ?? 0, count.DocumentTypes, count.Processes, count.Endpoints);
                })],
                page.TotalCount);
        });

        // identifiers have slashes and other characters that do not survive in a path: they are parameters
        api.MapGet("/service-group", async (string id, SmpFormReader forms, IServiceProvider services, CancellationToken cancellationToken)
            => await GetAsync(forms.ParseParticipant(id), services, cancellationToken));

        api.MapPost("/service-groups", async (NewServiceGroupRequest request, SmpFormReader forms, ServiceGroupManager manager, IServiceProvider services, CancellationToken cancellationToken) =>
        {
            var errors = new SmpFormErrors();
            var participant = forms.ReadParticipant(request.Participant, "participant", errors);
            await CheckOwnerAsync(request.OwnerId, services, errors, cancellationToken);
            var extension = SmpFormReader.ReadExtension(request.Extension, "extension", errors);
            var properties = ReadCustomProperties(request.CustomProperties, errors);
            errors.ThrowIfAny();
            await manager.CreateAsync(request.OwnerId, participant!, extension, properties, request.CreateInSml, cancellationToken);
            return TypedResults.Created((string?)null, await GetAsync(participant!, services, cancellationToken));
        });

        api.MapPut("/service-group", async (string id, ChangeServiceGroupRequest request, SmpFormReader forms, ServiceGroupManager manager, IServiceProvider services, CancellationToken cancellationToken) =>
        {
            var participant = forms.ParseParticipant(id);
            var current = await manager.GetAsync(participant, cancellationToken) ?? throw NotFound(participant);
            var errors = new SmpFormErrors();
            if (request.OwnerId != current.OwnerId)
            {
                // the owner may be a deleted user: it stays until another one is chosen
                await CheckOwnerAsync(request.OwnerId, services, errors, cancellationToken);
            }

            var extension = SmpFormReader.ReadExtension(request.Extension, "extension", errors);
            var properties = ReadCustomProperties(request.CustomProperties, errors);
            errors.ThrowIfAny();
            await manager.UpdateVersionAsync(participant, request.Version, request.OwnerId, extension, properties, cancellationToken);
            return await GetAsync(participant, services, cancellationToken);
        });

        api.MapDelete("/service-group", async (string id, bool deleteInSml, SmpFormReader forms, ServiceGroupManager manager, CancellationToken cancellationToken) =>
        {
            await manager.DeleteAsync(forms.ParseParticipant(id), deleteInSml, cancellationToken);
            return TypedResults.NoContent();
        });

        // only the registration in the SML; the service group stays as it is
        api.MapPost("/service-group/sml", async (string id, SmpFormReader forms, ServiceGroupManager manager, CancellationToken cancellationToken) =>
        {
            await manager.SetSmlRegistrationAsync(forms.ParseParticipant(id), true, cancellationToken);
            return TypedResults.NoContent();
        });

        api.MapDelete("/service-group/sml", async (string id, SmpFormReader forms, ServiceGroupManager manager, CancellationToken cancellationToken) =>
        {
            await manager.SetSmlRegistrationAsync(forms.ParseParticipant(id), false, cancellationToken);
            return TypedResults.NoContent();
        });
    }

    public static SmpNotFoundException NotFound(ParticipantIdentifier id) => new($"The service group '{id.UriEncoded}' does not exist");

    private static async Task<ServiceGroupResponse> GetAsync(ParticipantIdentifier participant, IServiceProvider services, CancellationToken cancellationToken)
    {
        var (sg, information, redirects) = await services.GetRequiredService<ServiceInformationManager>().GetCompleteAsync(participant, cancellationToken) ?? throw NotFound(participant);
        var names = await services.GetRequiredService<UserDirectory>().GetNamesAsync([sg.OwnerId], cancellationToken);
        return new ServiceGroupResponse(
            ServiceGroupManager.GetVersion(sg),
            IdentifierResponse.Of(sg.ParticipantId),
            sg.OwnerId,
            names.GetValueOrDefault(sg.OwnerId),
            sg.LastModified,
            SmpFormReader.GetExtensionText(sg.Extensions),
            [.. (sg.CustomProperties ?? []).Select(p => new CustomPropertyModel(p.Type, p.Name, p.Value))],
            await services.GetRequiredService<BusinessCardManager>().ContainsAsync(participant, cancellationToken),
            [.. information.Select(ServiceInformationResponse.Of)],
            [.. redirects.Select(RedirectSummary.Of)]);
    }

    private static async Task CheckOwnerAsync(string ownerId, IServiceProvider services, SmpFormErrors errors, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(ownerId))
        {
            errors.Add("ownerId", "Required", "The owner is missing");
        }
        else if (await services.GetRequiredService<UserDirectory>().GetAsync(ownerId, cancellationToken) is null)
        {
            errors.Add("ownerId", "UnknownUser", "The owner does not exist");
        }
    }

    private static SgCustomPropertyList ReadCustomProperties(IReadOnlyList<CustomPropertyModel> models, SmpFormErrors errors)
    {
        var list = new SgCustomPropertyList();
        for (var i = 0; i < models.Count; i++)
        {
            var field = $"customProperties[{i}]";
            var model = models[i] ?? throw new SmpBadRequestException("A custom property is missing");
            var name = model.Name.Trim();
            var isNameValid = SgCustomProperty.IsValidName(name);
            if (!isNameValid)
            {
                errors.Add(field + ".name", "InvalidName", $"The name must have 1 to {SgCustomProperty.NameMaxLength} letters, digits, dots, dashes or underscores");
            }
            else if (list.Contains(name))
            {
                errors.Add(field + ".name", "Duplicate", $"There is another custom property '{name}'");
            }

            if (!SgCustomProperty.IsValidValue(model.Value))
            {
                errors.Add(field + ".value", "InvalidValue", $"The value may have at most {SgCustomProperty.ValueMaxLength} characters and no line breaks");
            }
            else if (SgPredefinedCustomProperty.Of(name) is { } predefined && !predefined.IsValueValid(model.Value))
            {
                errors.Add(field + ".value", "InvalidValue", $"The value is not valid for '{predefined.DisplayName}': {predefined.ValueRule}");
            }
            else if (isNameValid)
            {
                list.Add(new SgCustomProperty(model.Type, name, model.Value));
            }
        }

        return list;
    }
}
