// Xena.Smp - .NET port of phoss-SMP (https://github.com/phax/phoss-smp). Copyright 2026-2027 Jakub Vrbata.
// Licensed under the Apache License, Version 2.0 (see LICENSE).

using System.Globalization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;
using Xena.Smp.Data.Managers;
using Xena.Smp.Domain;
using Xena.Smp.Identifiers;
using Xena.Smp.Paging;
using Xena.Smp.Server.Rest;

namespace Xena.Smp.Server.Administration;

/// <summary>An endpoint in a list. <c>Url</c> is that of the Access Point when one is used.</summary>
public sealed record EndpointSummary(string Id, string TransportProfile, string? Url, string? AccessPointId, string? AccessPointName, DateOnly? ValidFrom, DateOnly? ValidTo, DateTimeOffset? CertificateNotAfter)
{
    /// <summary>The moment it becomes valid.</summary>
    public DateTimeOffset? StartsAt { get; init; }

    /// <summary>The moment it ends.</summary>
    public DateTimeOffset? EndsAt { get; init; }
}

/// <summary>A process with its endpoints.</summary>
public sealed record ProcessResponse(IdentifierResponse Process, IReadOnlyList<EndpointSummary> Endpoints);

/// <summary>A document type of a service group with its processes.</summary>
public sealed record ServiceInformationResponse(string ServiceGroupId, IdentifierResponse DocumentType, IReadOnlyList<ProcessResponse> Processes)
{
    /// <summary>The response of a service information.</summary>
    public static ServiceInformationResponse Of(SmpServiceInformation information)
    {
        ArgumentNullException.ThrowIfNull(information);
        return new ServiceInformationResponse(
            information.ServiceGroupId,
            IdentifierResponse.Of(information.DocumentTypeId),
            [.. information.Processes.Select(p => new ProcessResponse(
                IdentifierResponse.Of(p.ProcessId),
                [.. p.Endpoints.Select(e => new EndpointSummary(
                    e.Id, e.TransportProfile, e.EndpointReference, e.AccessPointId, e.AccessPoint?.Name,
                    SmpEndpointEndpoints.ToDate(e.ServiceActivation), SmpEndpointEndpoints.ToDate(e.ServiceExpiration), CertificateResponse.Of(e.Certificate)?.NotAfter)
                {
                    StartsAt = e.ServiceActivation,
                    EndsAt = e.ServiceExpiration,
                })]))]);
    }
}

/// <summary>What is entered for an endpoint. It has either an Access Point or a URL and a certificate of its own.</summary>
public record EndpointRequest
{
    /// <summary>The ID of the Access Point, or <c>null</c>.</summary>
    public required string? AccessPointId { get; init; }

    /// <summary>The own URL.</summary>
    public required string? Url { get; init; }

    /// <summary>The own certificate.</summary>
    public required string? Certificate { get; init; }

    /// <summary>The first day of the validity (UTC).</summary>
    public required DateOnly? ValidFrom { get; init; }

    /// <summary>The day at whose start the validity ends (UTC), as in phoss-SMP.</summary>
    public required DateOnly? ValidTo { get; init; }

    /// <summary>The description.</summary>
    public required string? Description { get; init; }

    /// <summary>The technical contact: a URL or an e-mail address.</summary>
    public required string? TechnicalContact { get; init; }

    /// <summary>The URL of technical information.</summary>
    public required string? TechnicalInformation { get; init; }

    /// <summary>Whether a business level signature is required (OASIS BDXR SMP).</summary>
    public required bool RequireBusinessLevelSignature { get; init; }

    /// <summary>The minimum authentication level (OASIS BDXR SMP).</summary>
    public required string? MinimumAuthenticationLevel { get; init; }

    /// <summary>The extension: XML or JSON.</summary>
    public required string? Extension { get; init; }
}

/// <summary>A new endpoint.</summary>
public sealed record NewEndpointRequest : EndpointRequest
{
    /// <summary>The ID of the service group.</summary>
    public required string ServiceGroupId { get; init; }

    /// <summary>The document type.</summary>
    public required IdentifierRequest DocumentType { get; init; }

    /// <summary>The process.</summary>
    public required IdentifierRequest Process { get; init; }

    /// <summary>The ID of the transport profile.</summary>
    public required string TransportProfile { get; init; }
}

/// <summary>A change of an endpoint. What it is for stays.</summary>
public sealed record ChangeEndpointRequest : EndpointRequest
{
    /// <summary>The version that was read before.</summary>
    public required string Version { get; init; }
}

/// <summary>An endpoint with all its values.</summary>
public sealed record EndpointResponse : EndpointRequest
{
    /// <summary>The version, for a change.</summary>
    public required string Version { get; init; }

    /// <summary>The ID.</summary>
    public required string Id { get; init; }

    /// <summary>The ID of the service group.</summary>
    public required string ServiceGroupId { get; init; }

    /// <summary>The document type.</summary>
    public required IdentifierResponse DocumentType { get; init; }

    /// <summary>The process.</summary>
    public required IdentifierResponse Process { get; init; }

    /// <summary>The ID of the transport profile.</summary>
    public required string TransportProfile { get; init; }

    /// <summary>The Access Point, when one is used.</summary>
    public required AccessPointResponse? AccessPoint { get; init; }

    /// <summary>What is in the own certificate.</summary>
    public required CertificateResponse? CertificateInfo { get; init; }
}

/// <summary>A redirect in a list.</summary>
public sealed record RedirectSummary(string ServiceGroupId, IdentifierResponse DocumentType, string TargetUrl)
{
    /// <summary>The response of a redirect.</summary>
    public static RedirectSummary Of(SmpRedirect redirect)
    {
        ArgumentNullException.ThrowIfNull(redirect);
        return new RedirectSummary(redirect.ServiceGroupId, IdentifierResponse.Of(redirect.DocumentTypeId), redirect.TargetHref);
    }
}

/// <summary>What is entered for a redirect.</summary>
public record RedirectRequest
{
    /// <summary>The URL of the document type at the other SMP.</summary>
    public required string? TargetUrl { get; init; }

    /// <summary>The unique identifier of the subject of the certificate of the other SMP.</summary>
    public required string? SubjectUniqueIdentifier { get; init; }

    /// <summary>The certificate of the other SMP (OASIS BDXR SMP).</summary>
    public required string? Certificate { get; init; }

    /// <summary>The extension: XML or JSON.</summary>
    public required string? Extension { get; init; }
}

/// <summary>A new redirect.</summary>
public sealed record NewRedirectRequest : RedirectRequest
{
    /// <summary>The ID of the service group.</summary>
    public required string ServiceGroupId { get; init; }

    /// <summary>The document type.</summary>
    public required IdentifierRequest DocumentType { get; init; }
}

/// <summary>A change of a redirect.</summary>
public sealed record ChangeRedirectRequest : RedirectRequest
{
    /// <summary>The version that was read before.</summary>
    public required string Version { get; init; }
}

/// <summary>A redirect with all its values.</summary>
public sealed record RedirectResponse : RedirectRequest
{
    /// <summary>The version, for a change.</summary>
    public required string Version { get; init; }

    /// <summary>The ID of the service group.</summary>
    public required string ServiceGroupId { get; init; }

    /// <summary>The document type.</summary>
    public required IdentifierResponse DocumentType { get; init; }

    /// <summary>What is in the certificate.</summary>
    public required CertificateResponse? CertificateInfo { get; init; }
}

/// <summary>The endpoints of the service groups.</summary>
internal static class SmpEndpointEndpoints
{
    public static void Map(IEndpointRouteBuilder api)
    {
        // a page has whole document types, each with all its endpoints
        api.MapGet("/endpoints", async (string? search, int? skip, int? take, string? sort, bool? descending, ServiceInformationManager manager, CancellationToken cancellationToken) =>
        {
            var page = await manager.GetPageAsync(SmpUserEndpoints.GetPaging(skip, take) with { SortColumn = sort, Descending = descending ?? false }, search, cancellationToken);
            return new PagedResult<ServiceInformationResponse>([.. page.Items.Select(ServiceInformationResponse.Of)], page.TotalCount);
        });

        api.MapGet("/endpoint", async (
            string serviceGroupId, string documentTypeId, string processId, string endpointId, SmpFormReader forms, ServiceInformationManager manager, CancellationToken cancellationToken) =>
        {
            var (participant, documentType, process) = (forms.ParseParticipant(serviceGroupId), forms.ParseDocumentType(documentTypeId), forms.ParseProcess(processId));
            return GetResponse(await manager.GetAsync(participant, documentType, cancellationToken), process, endpointId);
        });

        api.MapPost("/endpoints", async (
            NewEndpointRequest request, SmpFormReader forms, ServiceGroupManager serviceGroups, TransportProfileManager profiles, AccessPointManager accessPoints, ServiceInformationManager manager,
            CancellationToken cancellationToken) =>
        {
            var errors = new SmpFormErrors();
            var participant = await ReadServiceGroupAsync(request.ServiceGroupId, forms, serviceGroups, errors, cancellationToken);
            var documentType = forms.ReadDocumentType(request.DocumentType, "documentType", errors);
            var process = forms.ReadProcess(request.Process, "process", errors);
            var profile = SmpFormReader.ReadRequired(request.TransportProfile, "transportProfile", "The transport profile", errors);
            if (profile.Length > 0 && await profiles.GetAsync(profile, cancellationToken) is null)
            {
                errors.Add("transportProfile", "UnknownTransportProfile", $"The transport profile '{profile}' does not exist");
            }

            var endpoint = await ReadAsync(SmpEndpoint.CreateUniqueId(), profile, null, request, forms.TimeZone, accessPoints, errors, cancellationToken);
            errors.ThrowIfAny();
            var (saved, _) = await manager.UpdateUnlessRedirectedAsync(
                participant!,
                documentType!,
                current =>
                {
                    var information = current ?? new SmpServiceInformation(participant!, documentType!);
                    if (information.GetProcessOfId(process!) is not { } existing)
                    {
                        information.AddProcess(existing = new SmpProcess(process!));
                    }

                    CheckOverlap(existing, endpoint!);
                    existing.AddEndpoint(endpoint!);
                    return information;
                },
                cancellationToken);
            return TypedResults.Created((string?)null, GetResponse(saved, process!, endpoint!.Id));
        });

        api.MapPut("/endpoint", async (
            string serviceGroupId, string documentTypeId, string processId, string endpointId, ChangeEndpointRequest request, SmpFormReader forms, AccessPointManager accessPoints,
            ServiceInformationManager manager, CancellationToken cancellationToken) =>
        {
            var (participant, documentType, process) = (forms.ParseParticipant(serviceGroupId), forms.ParseDocumentType(documentTypeId), forms.ParseProcess(processId));
            var before = Find(await manager.GetAsync(participant, documentType, cancellationToken), process, endpointId).Endpoint;
            var errors = new SmpFormErrors();
            var endpoint = await ReadAsync(before.Id, before.TransportProfile, before, request, forms.TimeZone, accessPoints, errors, cancellationToken);
            errors.ThrowIfAny();
            var (saved, _) = await manager.UpdateAsync(
                participant,
                documentType,
                current =>
                {
                    var (existing, old) = Find(current, process, endpointId);
                    SmpRecordVersion.Check(ServiceInformationManager.GetVersion(old), request.Version);
                    CheckOverlap(existing, endpoint!);
                    existing.CreateOrUpdateEndpoint(endpoint!);
                    return current!;
                },
                cancellationToken);
            return GetResponse(saved, process, endpointId);
        });

        api.MapDelete("/endpoint", async (
            string serviceGroupId, string documentTypeId, string processId, string endpointId, SmpFormReader forms, ServiceInformationManager manager, CancellationToken cancellationToken) =>
            await manager.DeleteEndpointAsync(forms.ParseParticipant(serviceGroupId), forms.ParseDocumentType(documentTypeId), forms.ParseProcess(processId), endpointId, cancellationToken)
                ? TypedResults.NoContent() : throw NoEndpoint());

        // a process, or without one the document type, with all its endpoints
        api.MapDelete("/endpoints", async (
            string serviceGroupId, string documentTypeId, string? processId, SmpFormReader forms, ServiceInformationManager manager, CancellationToken cancellationToken) =>
        {
            var (participant, documentType) = (forms.ParseParticipant(serviceGroupId), forms.ParseDocumentType(documentTypeId));
            return await (processId is null
                ? manager.DeleteAsync(participant, documentType, cancellationToken)
                : manager.DeleteProcessAsync(participant, documentType, forms.ParseProcess(processId), cancellationToken))
                ? TypedResults.NoContent() : throw NoEndpoint();
        });
    }

    public static DateOnly? ToDate(DateTimeOffset? time) => time is { } t ? DateOnly.FromDateTime(t.DateTime) : null;

    /// <summary>The participant of an existing service group.</summary>
    public static async Task<ParticipantIdentifier?> ReadServiceGroupAsync(
        string serviceGroupId, SmpFormReader forms, ServiceGroupManager serviceGroups, SmpFormErrors errors, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(serviceGroupId))
        {
            errors.Add("serviceGroupId", "Required", "The service group is missing");
            return null;
        }

        // as it is stored, or as somebody types it
        foreach (var factory in new[] { SimpleIdentifierFactory.Instance, forms.Identifiers })
        {
            if (factory.ParseParticipantIdentifier(serviceGroupId.Trim()) is { } participant && await serviceGroups.ContainsAsync(participant, cancellationToken))
            {
                return participant;
            }
        }

        errors.Add("serviceGroupId", "UnknownServiceGroup", $"The service group '{serviceGroupId.Trim()}' does not exist");
        return null;
    }

    private static async Task<SmpEndpoint?> ReadAsync(
        string id, string transportProfile, SmpEndpoint? before, EndpointRequest request, SmpTimeZone zone, AccessPointManager accessPoints, SmpFormErrors errors, CancellationToken cancellationToken)
    {
        SmpAccessPoint? accessPoint = null;
        var (url, certificate) = (string.Empty, string.Empty);
        if (request.AccessPointId is not null)
        {
            accessPoint = await accessPoints.GetAsync(request.AccessPointId, cancellationToken);
            if (accessPoint is null)
            {
                errors.Add("accessPointId", request.AccessPointId.Length == 0 ? "Required" : "UnknownAccessPoint", request.AccessPointId.Length == 0 ? "The Access Point is missing" : "The Access Point does not exist");
            }
            else if (string.IsNullOrEmpty(accessPoint.EndpointReference) || string.IsNullOrEmpty(accessPoint.Certificate))
            {
                errors.Add("accessPointId", "IncompleteAccessPoint", $"The Access Point '{accessPoint.Name}' has no URL or no certificate");
            }

            if (!string.IsNullOrWhiteSpace(request.Url) || !string.IsNullOrWhiteSpace(request.Certificate))
            {
                errors.Add("accessPointId", "AccessPointAndOwnData", "An endpoint has either an Access Point or a URL and a certificate of its own");
            }
        }
        else
        {
            url = SmpFormReader.ReadUrl(request.Url, "url", "The URL", ServiceInformationManager.EndpointReferenceMaxLength, errors);
            certificate = SmpFormReader.ReadCertificate(request.Certificate, "certificate", errors);
        }

        if (request.ValidFrom > request.ValidTo)
        {
            errors.Add("validTo", "InvalidPeriod", "The validity ends before it starts");
        }

        var description = SmpFormReader.ReadRequired(request.Description, "description", "The description", errors);
        var contact = SmpFormReader.ReadRequired(request.TechnicalContact, "technicalContact", "The technical contact", errors);
        var extension = SmpFormReader.ReadExtension(request.Extension, "extension", errors);
        if (errors.Count > 0)
        {
            return null;
        }

        var endpoint = accessPoint is null ? new SmpEndpoint(id, transportProfile, url, certificate) : new SmpEndpoint(id, transportProfile, accessPoint);
        endpoint.ServiceActivation = ToTime(zone, request.ValidFrom, before?.ServiceActivation);
        endpoint.ServiceExpiration = ToTime(zone, request.ValidTo, before?.ServiceExpiration);
        endpoint.ServiceDescription = description;
        endpoint.TechnicalContactUrl = contact;
        endpoint.TechnicalInformationUrl = SmpFormReader.Trim(request.TechnicalInformation);
        endpoint.RequireBusinessLevelSignature = request.RequireBusinessLevelSignature;
        endpoint.MinimumAuthenticationLevel = SmpFormReader.Trim(request.MinimumAuthenticationLevel);
        endpoint.Extensions.SetExtensionAsString(extension);
        return endpoint;
    }

    // the REST API may have set a time, which the form does not show: it stays with its day
    private static DateTimeOffset? ToTime(SmpTimeZone zone, DateOnly? date, DateTimeOffset? before)
        => date is null ? null : date == ToDate(before) ? before : zone.StartOf(date.Value);

    private static void CheckOverlap(SmpProcess process, SmpEndpoint endpoint)
    {
        if (process.GetAllEndpointsOfTransportProfile(endpoint.TransportProfile).FirstOrDefault(e => e.Id != endpoint.Id && SmpServiceGroupApi.Overlaps(e, endpoint)) is { } other)
        {
            throw new SmpConflictException(
                "There is another endpoint for the same document type, process and transport profile, and its validity overlaps: "
                + $"{ToDate(other.ServiceActivation)?.ToString("O", CultureInfo.InvariantCulture) ?? "…"} – {ToDate(other.ServiceExpiration)?.ToString("O", CultureInfo.InvariantCulture) ?? "…"}");
        }
    }

    private static (SmpProcess Process, SmpEndpoint Endpoint) Find(SmpServiceInformation? information, ProcessIdentifier processId, string endpointId)
        => information?.GetProcessOfId(processId) is { } process && process.GetEndpointOfId(endpointId) is { } endpoint ? (process, endpoint) : throw NoEndpoint();

    private static SmpNotFoundException NoEndpoint() => new("The endpoint does not exist");

    private static EndpointResponse GetResponse(SmpServiceInformation? information, ProcessIdentifier processId, string endpointId)
    {
        var (process, e) = Find(information, processId, endpointId);
        return new EndpointResponse
        {
            Version = ServiceInformationManager.GetVersion(e),
            Id = e.Id,
            ServiceGroupId = information!.ServiceGroupId,
            DocumentType = IdentifierResponse.Of(information.DocumentTypeId),
            Process = IdentifierResponse.Of(process.ProcessId),
            TransportProfile = e.TransportProfile,
            AccessPointId = e.AccessPointId,
            AccessPoint = e.AccessPoint is null ? null : AccessPointResponse.Of(e.AccessPoint),
            Url = e.DirectEndpointReference,
            Certificate = e.DirectCertificate,
            CertificateInfo = CertificateResponse.Of(e.DirectCertificate),
            ValidFrom = ToDate(e.ServiceActivation),
            ValidTo = ToDate(e.ServiceExpiration),
            Description = e.ServiceDescription,
            TechnicalContact = e.TechnicalContactUrl,
            TechnicalInformation = e.TechnicalInformationUrl,
            RequireBusinessLevelSignature = e.RequireBusinessLevelSignature,
            MinimumAuthenticationLevel = e.MinimumAuthenticationLevel,
            Extension = SmpFormReader.GetExtensionText(e.Extensions),
        };
    }
}

/// <summary>The redirects of the service groups.</summary>
internal static class SmpRedirectEndpoints
{
    public static void Map(IEndpointRouteBuilder api)
    {
        api.MapGet("/redirects", async (string? search, int? skip, int? take, string? sort, bool? descending, RedirectManager manager, CancellationToken cancellationToken) =>
        {
            var page = await manager.GetPageAsync(SmpUserEndpoints.GetPaging(skip, take) with { SortColumn = sort, Descending = descending ?? false }, search, cancellationToken);
            return new PagedResult<RedirectSummary>([.. page.Items.Select(RedirectSummary.Of)], page.TotalCount);
        });

        api.MapGet("/redirect", async (string serviceGroupId, string documentTypeId, SmpFormReader forms, RedirectManager manager, CancellationToken cancellationToken)
            => await GetAsync(forms.ParseParticipant(serviceGroupId), forms.ParseDocumentType(documentTypeId), manager, cancellationToken));

        api.MapPost("/redirects", async (NewRedirectRequest request, SmpFormReader forms, ServiceGroupManager serviceGroups, RedirectManager manager, CancellationToken cancellationToken) =>
        {
            var errors = new SmpFormErrors();
            var participant = await SmpEndpointEndpoints.ReadServiceGroupAsync(request.ServiceGroupId, forms, serviceGroups, errors, cancellationToken);
            var documentType = forms.ReadDocumentType(request.DocumentType, "documentType", errors);
            var create = Read(request, errors);
            errors.ThrowIfAny();
            await manager.CreateAsync(create(participant!, documentType!), cancellationToken);
            return TypedResults.Created((string?)null, await GetAsync(participant!, documentType!, manager, cancellationToken));
        });

        api.MapPut("/redirect", async (string serviceGroupId, string documentTypeId, ChangeRedirectRequest request, SmpFormReader forms, RedirectManager manager, CancellationToken cancellationToken) =>
        {
            var (participant, documentType) = (forms.ParseParticipant(serviceGroupId), forms.ParseDocumentType(documentTypeId));
            var errors = new SmpFormErrors();
            var create = Read(request, errors);
            errors.ThrowIfAny();
            await manager.UpdateVersionAsync(create(participant, documentType), request.Version, cancellationToken);
            return await GetAsync(participant, documentType, manager, cancellationToken);
        });

        api.MapDelete("/redirect", async (string serviceGroupId, string documentTypeId, SmpFormReader forms, RedirectManager manager, CancellationToken cancellationToken) =>
            await manager.DeleteAsync(forms.ParseParticipant(serviceGroupId), forms.ParseDocumentType(documentTypeId), cancellationToken) ? TypedResults.NoContent() : throw NotFound());
    }

    private static SmpNotFoundException NotFound() => new("The redirect does not exist");

    private static async Task<RedirectResponse> GetAsync(ParticipantIdentifier participant, DocumentTypeIdentifier documentType, RedirectManager manager, CancellationToken cancellationToken)
    {
        var redirect = await manager.GetAsync(participant, documentType, cancellationToken) ?? throw NotFound();
        return new RedirectResponse
        {
            Version = RedirectManager.GetVersion(redirect),
            ServiceGroupId = redirect.ServiceGroupId,
            DocumentType = IdentifierResponse.Of(redirect.DocumentTypeId),
            TargetUrl = redirect.TargetHref,
            SubjectUniqueIdentifier = redirect.SubjectUniqueIdentifier,
            Certificate = redirect.Certificate,
            CertificateInfo = CertificateResponse.Of(redirect.Certificate),
            Extension = SmpFormReader.GetExtensionText(redirect.Extensions),
        };
    }

    private static Func<ParticipantIdentifier, DocumentTypeIdentifier, SmpRedirect> Read(RedirectRequest request, SmpFormErrors errors)
    {
        var url = SmpFormReader.ReadUrl(request.TargetUrl, "targetUrl", "The target URL", int.MaxValue, errors);
        var subject = SmpFormReader.ReadRequired(request.SubjectUniqueIdentifier, "subjectUniqueIdentifier", "The subject unique identifier", errors);
        var certificate = string.IsNullOrWhiteSpace(request.Certificate) ? null : SmpFormReader.ReadCertificate(request.Certificate, "certificate", errors);
        var extension = SmpFormReader.ReadExtension(request.Extension, "extension", errors);
        return (participant, documentType) => new SmpRedirect(participant, documentType, url, subject, certificate, extension);
    }
}
