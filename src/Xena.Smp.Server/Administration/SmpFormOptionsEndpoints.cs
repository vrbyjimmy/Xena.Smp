// Xena.Smp - .NET port of phoss-SMP (https://github.com/phax/phoss-smp). Copyright 2026-2027 Jakub Vrbata.
// Licensed under the Apache License, Version 2.0 (see LICENSE).

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Options;
using Xena.Smp.Data.Managers;
using Xena.Smp.Domain;
using Xena.Smp.Identifiers;
using Xena.Smp.Paging;
using Xena.Smp.Server.Caching;

namespace Xena.Smp.Server.Administration;

/// <summary>The scheme of a kind of identifiers: the usual one, and whether there must be one.</summary>
public sealed record SchemeOptions(string? Default, bool IsMandatory);

/// <summary>A custom property with a meaning known to the server.</summary>
public sealed record PredefinedCustomPropertyResponse(string Name, string DisplayName, string ValueRule);

/// <summary>What the forms need to know of the configuration and the settings. <c>SmlMissing</c>, <c>DirectoryMissing</c>: it is not used, although the settings say that it is needed.</summary>
public sealed record FormOptionsResponse(
    string IdentifierType,
    string RestType,
    SchemeOptions Participant,
    SchemeOptions DocumentType,
    SchemeOptions Process,
    bool SmlEnabled,
    bool DirectoryEnabled,
    bool DirectoryAutoUpdate,
    bool SmlMissing,
    bool DirectoryMissing,
    IReadOnlyList<PredefinedCustomPropertyResponse> PredefinedCustomProperties);

/// <summary>A user who can own a service group.</summary>
public sealed record OwnerResponse(string Id, string UserName);

/// <summary>How much there is of everything.</summary>
public sealed record OverviewResponse(long ServiceGroups, long DocumentTypes, long Endpoints, long Redirects, long BusinessCards, int AccessPoints);

/// <summary>What the forms and the first page of the web application need.</summary>
internal static class SmpFormOptionsEndpoints
{
    public static void Map(IEndpointRouteBuilder api)
    {
        api.MapGet("/form-options", async (IOptions<SmpServerOptions> options, SmpFormReader forms, SmpPublicDataCache cache, CancellationToken cancellationToken) =>
        {
            var settings = await cache.GetSettingsAsync(cancellationToken);
            var ids = forms.Identifiers;
            return new FormOptionsResponse(
                ids.Type.GetId(),
                options.Value.GetRestType().ToString().ToLowerInvariant(),
                new SchemeOptions(ids.DefaultParticipantIdentifierScheme, ids.IsParticipantIdentifierSchemeMandatory),
                new SchemeOptions(ids.DefaultDocumentTypeIdentifierScheme, ids.IsDocumentTypeIdentifierSchemeMandatory),
                new SchemeOptions(ids.DefaultProcessIdentifierScheme, ids.IsProcessIdentifierSchemeMandatory),
                settings.SmlEnabled,
                settings.DirectoryIntegrationEnabled,
                settings.DirectoryIntegrationAutoUpdate,
                settings is { SmlRequired: true, SmlEnabled: false },
                settings is { DirectoryIntegrationRequired: true, DirectoryIntegrationEnabled: false },
                [.. SgPredefinedCustomProperty.All.Select(p => new PredefinedCustomPropertyResponse(p.Name, p.DisplayName, p.ValueRule))]);
        });

        // no more than ID and name: the other data of users are for administrators
        api.MapGet("/owners", async (string? search, int? skip, int? take, UserDirectory directory, CancellationToken cancellationToken) =>
        {
            var page = await directory.GetPageAsync(search, SmpUserEndpoints.GetPaging(skip, take), cancellationToken);
            return new PagedResult<OwnerResponse>([.. page.Items.Select(u => new OwnerResponse(u.User.Id, u.User.UserName))], page.TotalCount);
        });

        api.MapGet("/overview", async (
            ServiceGroupManager serviceGroups, ServiceInformationManager information, RedirectManager redirects, BusinessCardManager cards, AccessPointManager accessPoints, CancellationToken cancellationToken) =>
            new OverviewResponse(
                await serviceGroups.GetCountAsync(cancellationToken),
                await information.GetCountAsync(cancellationToken),
                await information.GetEndpointCountAsync(cancellationToken),
                await redirects.GetCountAsync(cancellationToken),
                await cards.GetCountAsync(cancellationToken),
                (await accessPoints.GetAllAsync(cancellationToken)).Count));
    }
}
