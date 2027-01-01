// Xena.Smp - .NET port of phoss-SMP (https://github.com/phax/phoss-smp). Copyright 2026-2027 Jakub Vrbata.
// Licensed under the Apache License, Version 2.0 (see LICENSE).

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;
using Xena.Smp.Data;
using Xena.Smp.Data.Managers;
using Xena.Smp.Domain;
using Xena.Smp.Server.Rest;

namespace Xena.Smp.Server.Administration;

/// <summary>What is entered for an Access Point.</summary>
public record AccessPointRequest
{
    /// <summary>The name.</summary>
    public required string? Name { get; init; }

    /// <summary>The URL of its endpoint.</summary>
    public required string? Url { get; init; }

    /// <summary>Its certificate.</summary>
    public required string? Certificate { get; init; }
}

/// <summary>A change of an Access Point.</summary>
public sealed record ChangeAccessPointRequest : AccessPointRequest
{
    /// <summary>The version that was read before.</summary>
    public required string Version { get; init; }
}

/// <summary>An Access Point.</summary>
public sealed record AccessPointResponse(string Id, string Version, string Name, string? Url, string? Certificate, CertificateResponse? CertificateInfo)
{
    /// <summary>The response of an Access Point.</summary>
    public static AccessPointResponse Of(SmpAccessPoint accessPoint)
    {
        ArgumentNullException.ThrowIfNull(accessPoint);
        return new AccessPointResponse(
            accessPoint.Id, AccessPointManager.GetVersion(accessPoint), accessPoint.Name, accessPoint.EndpointReference, accessPoint.Certificate, CertificateResponse.Of(accessPoint.Certificate));
    }
}

/// <summary>Which endpoints shall use the Access Point: those with its certificate, and its URL too unless this is off.</summary>
public sealed record MatchingEndpointsRequest(bool RequireSameUrl);

/// <summary>A number of endpoints.</summary>
public sealed record EndpointCountResponse(long Count);

/// <summary>A transport profile. <c>IsPredefined</c>: it can not be deleted.</summary>
public sealed record TransportProfileResponse(string Id, string Name, bool IsDeprecated, bool IsPredefined);

/// <summary>A change of a transport profile.</summary>
public sealed record TransportProfileRequest(string? Name, bool IsDeprecated);

/// <summary>A new transport profile.</summary>
public sealed record NewTransportProfileRequest(string? Id, string? Name, bool IsDeprecated);

/// <summary>The Access Points, which only administrators change as by the REST API, and the transport profiles.</summary>
internal static class SmpSharedDataEndpoints
{
    private const int TransportProfileMaxLength = 256;

    public static void Map(IEndpointRouteBuilder api, IEndpointRouteBuilder administrators)
    {
        api.MapGet("/access-points", async (AccessPointManager manager, CancellationToken cancellationToken)
            => (await manager.GetAllAsync(cancellationToken)).OrderBy(a => a.Name, StringComparer.OrdinalIgnoreCase).Select(AccessPointResponse.Of));
        api.MapGet("/access-points/{id}", (string id, AccessPointManager manager, CancellationToken cancellationToken) => GetAsync(id, manager, cancellationToken));
        administrators.MapPost("/access-points", async (AccessPointRequest request, AccessPointManager manager, CancellationToken cancellationToken) =>
        {
            var (name, url, certificate) = Read(request);
            var created = await manager.CreateAsync(name, url, certificate, cancellationToken);
            return TypedResults.Created((string?)null, AccessPointResponse.Of(created));
        });
        administrators.MapPut("/access-points/{id}", async (string id, ChangeAccessPointRequest request, AccessPointManager manager, CancellationToken cancellationToken) =>
        {
            var (name, url, certificate) = Read(request);
            return await manager.UpdateVersionAsync(id, request.Version, name, url, certificate, cancellationToken) ? await GetAsync(id, manager, cancellationToken) : throw NoAccessPoint();
        });
        administrators.MapDelete("/access-points/{id}", async (string id, AccessPointManager manager, CancellationToken cancellationToken)
            => await manager.DeleteAsync(id, cancellationToken) ? TypedResults.NoContent() : throw NoAccessPoint());
        administrators.MapPost("/access-points/{id}/use-for-matching-endpoints", async (
            string id, MatchingEndpointsRequest request, AccessPointManager manager, ServiceInformationManager information, CancellationToken cancellationToken) =>
        {
            var accessPoint = await manager.GetAsync(id, cancellationToken) ?? throw NoAccessPoint();
            return string.IsNullOrEmpty(accessPoint.Certificate)
                ? throw new SmpPreconditionFailedException("The Access Point has no certificate by which endpoints could be found")
                : new EndpointCountResponse(await information.UseAccessPointForMatchingEndpointsAsync(id, request.RequireSameUrl, cancellationToken));
        });
        api.MapGet("/access-points/{id}/endpoint-count", async (string id, ServiceInformationManager information, CancellationToken cancellationToken)
            => new EndpointCountResponse(await information.GetEndpointCountUsingAccessPointAsync(id, cancellationToken)));

        api.MapGet("/transport-profiles", async (TransportProfileManager manager, CancellationToken cancellationToken) => (await manager.GetAllAsync(cancellationToken)).Select(ToResponse));

        // the ID is free text: a parameter
        api.MapPost("/transport-profiles", async (NewTransportProfileRequest request, TransportProfileManager manager, CancellationToken cancellationToken) =>
        {
            var errors = new SmpFormErrors();
            var id = ReadText(request.Id, "id", "The ID", errors);
            var name = ReadText(request.Name, "name", "The name", errors);
            errors.ThrowIfAny();
            return TypedResults.Created((string?)null, ToResponse(await manager.CreateAsync(id, name, request.IsDeprecated, cancellationToken)));
        });
        api.MapPut("/transport-profile", async (string id, TransportProfileRequest request, TransportProfileManager manager, CancellationToken cancellationToken) =>
        {
            var errors = new SmpFormErrors();
            var name = ReadText(request.Name, "name", "The name", errors);
            errors.ThrowIfAny();
            return await manager.UpdateAsync(id, name, request.IsDeprecated, cancellationToken) ? ToResponse(new SmpTransportProfile(id, name, request.IsDeprecated)) : throw NoTransportProfile();
        });
        api.MapDelete("/transport-profile", async (string id, TransportProfileManager manager, CancellationToken cancellationToken) =>
        {
            // as phoss-SMP: nothing would bring them back
            if (IsPredefined(id))
            {
                throw new SmpConflictException($"The transport profile '{id}' is predefined and can not be deleted");
            }

            return await manager.DeleteAsync(id, cancellationToken) ? TypedResults.NoContent() : throw NoTransportProfile();
        });
    }

    private static bool IsPredefined(string id) => SmpDatabaseInitializer.PredefinedTransportProfiles.Any(p => p.Id == id);

    private static TransportProfileResponse ToResponse(SmpTransportProfile profile) => new(profile.Id, profile.Name, profile.IsDeprecated, IsPredefined(profile.Id));

    private static SmpNotFoundException NoAccessPoint() => new("The Access Point does not exist");

    private static SmpNotFoundException NoTransportProfile() => new("The transport profile does not exist");

    private static async Task<AccessPointResponse> GetAsync(string id, AccessPointManager manager, CancellationToken cancellationToken)
        => AccessPointResponse.Of(await manager.GetAsync(id, cancellationToken) ?? throw NoAccessPoint());

    private static (string Name, string Url, string Certificate) Read(AccessPointRequest request)
    {
        var errors = new SmpFormErrors();
        var name = request.Name?.Trim() ?? string.Empty;
        if (!SmpAccessPointHelper.IsValidName(name))
        {
            errors.Add("name", "InvalidName", $"The name must have 1 to {SmpAccessPointHelper.NameMaxLength} letters, digits, dots, dashes or underscores");
        }

        var url = SmpFormReader.ReadUrl(request.Url, "url", "The URL", ServiceInformationManager.EndpointReferenceMaxLength, errors);
        var certificate = SmpFormReader.ReadCertificate(request.Certificate, "certificate", errors);
        errors.ThrowIfAny();
        return (name, url, certificate);
    }

    private static string ReadText(string? text, string field, string name, SmpFormErrors errors)
    {
        var value = SmpFormReader.ReadRequired(text, field, name, errors);
        if (value.Length > TransportProfileMaxLength)
        {
            errors.Add(field, "TooLong", $"{name} may have at most {TransportProfileMaxLength} characters");
        }

        return value;
    }
}
