// Xena.Smp - .NET port of phoss-SMP (https://github.com/phax/phoss-smp). Copyright 2026 Jakub Vrbata.
// Licensed under the Apache License, Version 2.0 (see LICENSE).

using System.Security.Claims;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Options;
using Xena.Smp.Data.Managers;
using Xena.Smp.Domain;
using Xena.Smp.Paging;
using Xena.Smp.Server.Sml;
using Xena.Smp.Sml;

namespace Xena.Smp.Server.Administration;

/// <summary>What is entered for an SML.</summary>
public record SmlRequest
{
    /// <summary>The name.</summary>
    public required string? DisplayName { get; init; }

    /// <summary>The DNS zone of the participants.</summary>
    public required string? DnsZone { get; init; }

    /// <summary>The URL of its services.</summary>
    public required string? ManagementServiceUrl { get; init; }

    /// <summary>What follows the URL for the service managing SMPs; may be empty.</summary>
    public required string? UrlSuffixManageSmp { get; init; }

    /// <summary>What follows the URL for the service managing participants; may be empty.</summary>
    public required string? UrlSuffixManageParticipant { get; init; }

    /// <summary>Whether it asks for the certificate of the SMP.</summary>
    public required bool ClientCertificateRequired { get; init; }
}

/// <summary>A change of an SML.</summary>
public sealed record ChangeSmlRequest : SmlRequest
{
    /// <summary>The version that was read before.</summary>
    public required string Version { get; init; }
}

/// <summary>An SML.</summary>
/// <param name="Id">The ID.</param>
/// <param name="Version">The version for a change.</param>
/// <param name="DisplayName">The name.</param>
/// <param name="DnsZone">The DNS zone of the participants.</param>
/// <param name="ManagementServiceUrl">The URL of its services.</param>
/// <param name="UrlSuffixManageSmp">What follows the URL for the service managing SMPs.</param>
/// <param name="UrlSuffixManageParticipant">What follows the URL for the service managing participants.</param>
/// <param name="ClientCertificateRequired">Whether it asks for the certificate of the SMP.</param>
/// <param name="IsDeprecated">Whether it is the former one of Peppol, which OpenPeppol has replaced.</param>
/// <param name="IsSelected">Whether the settings select it: it can not be deleted then.</param>
public sealed record SmlResponse(
    string Id, string Version, string DisplayName, string DnsZone, string ManagementServiceUrl, string UrlSuffixManageSmp, string UrlSuffixManageParticipant,
    bool ClientCertificateRequired, bool IsDeprecated, bool IsSelected);

/// <summary>The registration of this SMP in the SML.</summary>
/// <param name="SmlEnabled">Whether the settings use the SML.</param>
/// <param name="SmlId">The ID of the SML of the settings.</param>
/// <param name="SmlName">Its name.</param>
/// <param name="SmpId">The ID of this SMP in the SML, from the configuration.</param>
/// <param name="DefaultLogicalAddress">The address to register when no other is entered.</param>
/// <param name="Registration">What the SML says; <c>null</c> when it is not used or not configured.</param>
public sealed record SmlRegistrationResponse(bool SmlEnabled, string? SmlId, string? SmlName, string? SmpId, string? DefaultLogicalAddress, SmlRegistration? Registration);

/// <summary>The address of this SMP for its registration.</summary>
public sealed record SmlAddressRequest(string? LogicalAddress);

/// <summary>How many participants the first page of the SML has, and whether there are more.</summary>
public sealed record SmlParticipantCountResponse(int Count, bool HasMore);

/// <summary>The next certificate of this SMP, and the day from which it is used.</summary>
public sealed record SmlCertificateRequest(string? Certificate, DateOnly? MigrationDate);

/// <summary>A comparison with the SML. <c>Summary</c> is missing when it failed; <c>Failure</c> tells why.</summary>
public sealed record SmlComparisonResponse(JobResponse Job, SmlSyncResult? Summary, string? Failure);

/// <summary>What to repair: <c>null</c> = all participants of the list.</summary>
public sealed record SmlRepairRequest(SmlRepairAction Action, IReadOnlyList<string>? Participants);

/// <summary>The known SMLs, and what this SMP does in the selected one. Every user sees the SMLs, as the settings name one of them.</summary>
internal static class SmpSmlEndpoints
{
    // of the columns
    private const int NameMaxLength = 256;
    private const int UrlMaxLength = 500;

    public static void Map(IEndpointRouteBuilder api, IEndpointRouteBuilder administrators)
    {
        api.MapGet("/smls", async (SmlInfoManager manager, SettingsManager settings, CancellationToken cancellationToken) =>
        {
            var selected = (await settings.GetAsync(cancellationToken)).SmlInfoId;
            return (await manager.GetAllAsync(cancellationToken)).Select(s => ToResponse(s, selected));
        });
        api.MapGet("/smls/{id}", (string id, SmlInfoManager manager, SettingsManager settings, CancellationToken cancellationToken) => GetAsync(id, manager, settings, cancellationToken));
        administrators.MapPost("/smls", async (SmlRequest request, SmlInfoManager manager, CancellationToken cancellationToken)
            => TypedResults.Created((string?)null, ToResponse(await manager.CreateAsync(Read(string.Empty, request), cancellationToken), null)));
        administrators.MapPut("/smls/{id}", async (string id, ChangeSmlRequest request, SmlInfoManager manager, SettingsManager settings, CancellationToken cancellationToken)
            => await manager.UpdateVersionAsync(Read(id, request), request.Version, cancellationToken) ? await GetAsync(id, manager, settings, cancellationToken) : throw NoSml());
        administrators.MapDelete("/smls/{id}", async (string id, SmlInfoManager manager, CancellationToken cancellationToken)
            => await manager.DeleteAsync(id, cancellationToken) ? TypedResults.NoContent() : throw NoSml());

        MapRegistration(administrators.MapGroup("/sml"));
        MapComparisons(administrators.MapGroup("/sml/comparisons"));
    }

    private static void MapRegistration(IEndpointRouteBuilder api)
    {
        api.MapGet("/registration", GetRegistrationAsync);
        api.MapPost("/registration", async (SmlAddressRequest request, SmlPublisherRegistration registration, IServiceProvider services, CancellationToken cancellationToken) =>
        {
            await registration.RegisterAsync(ReadAddress(request), cancellationToken);
            return await GetRegistrationAsync(registration, services, cancellationToken);
        });
        api.MapPut("/registration", async (SmlAddressRequest request, SmlPublisherRegistration registration, IServiceProvider services, CancellationToken cancellationToken) =>
        {
            await registration.UpdateAsync(ReadAddress(request), cancellationToken);
            return await GetRegistrationAsync(registration, services, cancellationToken);
        });
        api.MapDelete("/registration", async (SmlPublisherRegistration registration, IServiceProvider services, CancellationToken cancellationToken) =>
        {
            await registration.UnregisterAsync(cancellationToken);
            return await GetRegistrationAsync(registration, services, cancellationToken);
        });
        api.MapGet("/participant-count", async (SmlPublisherRegistration registration, CancellationToken cancellationToken) =>
        {
            var (count, hasMore) = await registration.CountFirstPageAsync(cancellationToken);
            return new SmlParticipantCountResponse(count, hasMore);
        });
        api.MapPost("/certificate", async (SmlCertificateRequest request, SmlPublisherRegistration registration, TimeProvider time, CancellationToken cancellationToken) =>
        {
            var errors = new SmpFormErrors();
            var certificate = SmpFormReader.ReadRequired(request.Certificate, "certificate", "The certificate", errors);
            if (errors.Count == 0)
            {
                if (SmlPublisherRegistration.ReadNewCertificate(certificate, request.MigrationDate, time.GetUtcNow(), out var read) is { } error)
                {
                    errors.Add(error.IsDate ? "migrationDate" : "certificate", error.IsDate ? "InvalidDate" : "InvalidCertificate", error.Message);
                }

                read?.Dispose();
            }

            errors.ThrowIfAny();
            await registration.PrepareCertificateChangeAsync(certificate, request.MigrationDate, cancellationToken);
            return TypedResults.NoContent();
        });
    }

    private static void MapComparisons(IEndpointRouteBuilder api)
    {
        // the repairs too: both change what is known of the SML
        api.MapGet(string.Empty, async (int? skip, int? take, LongRunningJobManager jobs, UserDirectory directory, CancellationToken cancellationToken) =>
        {
            var page = await jobs.GetPageAsync(SmpUserEndpoints.GetPaging(skip, take), [SmlReconciliation.SyncJobType, SmlReconciliation.RepairJobType], cancellationToken);
            var names = await directory.GetNamesAsync(page.Items.Select(j => j.UserId), cancellationToken);
            return new PagedResult<JobResponse>([.. page.Items.Select(j => SmpMonitoringEndpoints.ToSummary(j, names))], page.TotalCount);
        });
        api.MapPost(string.Empty, async (SmlReconciliation reconciliation, ClaimsPrincipal user, CancellationToken cancellationToken)
            => TypedResults.Accepted((string?)null, new StartedJobResponse(await reconciliation.StartSyncAsync(GetId(user), cancellationToken))));
        api.MapGet("/{id}", async (string id, LongRunningJobManager jobs, UserDirectory directory, CancellationToken cancellationToken) =>
        {
            var job = await GetComparisonAsync(id, jobs, cancellationToken);
            var summary = SmlReconciliation.GetSummary(job);
            return new SmlComparisonResponse(
                SmpMonitoringEndpoints.ToSummary(job, await directory.GetNamesAsync([job.UserId], cancellationToken)), summary, summary is null ? job.Result : null);
        });
        api.MapGet("/{id}/participants", async (string id, SmpEnumParameter<SmlRepairAction> action, string? search, int? skip, int? take, LongRunningJobManager jobs, CancellationToken cancellationToken) =>
        {
            var report = await GetReportAsync(id, jobs, cancellationToken);
            var all = SmlSyncReport.ReadLines(report, action.Value.GetReportEntry());
            var found = string.IsNullOrWhiteSpace(search) ? all : [.. all.Where(p => p.Contains(search.Trim(), StringComparison.OrdinalIgnoreCase))];
            var paging = SmpUserEndpoints.GetPaging(skip, take);
            return new PagedResult<string>([.. found.Skip(paging.Skip).Take(paging.Take)], found.Count);
        });
        api.MapGet("/{id}/report", async (string id, LongRunningJobManager jobs, CancellationToken cancellationToken)
            => TypedResults.File(await GetReportAsync(id, jobs, cancellationToken), "application/zip", "sml-report.zip"));
        api.MapPost("/{id}/repair", async (string id, SmlRepairRequest request, SmlReconciliation reconciliation, ClaimsPrincipal user, CancellationToken cancellationToken) =>
        {
            if (request.Participants is { Count: 0 })
            {
                throw new SmpBadRequestException("No participant is selected");
            }

            return TypedResults.Accepted(
                (string?)null,
                new StartedJobResponse(await reconciliation.StartRepairAsync(id, request.Action, request.Participants?.ToHashSet(StringComparer.Ordinal), GetId(user), cancellationToken)));
        });
    }

    private static string GetId(ClaimsPrincipal user) => user.FindFirstValue(ClaimTypes.NameIdentifier)!;

    private static async Task<SmpJobResult> GetComparisonAsync(string id, LongRunningJobManager jobs, CancellationToken cancellationToken)
        => await jobs.GetAsync(id, cancellationToken) is { JobType: SmlReconciliation.SyncJobType } job ? job : throw new SmpNotFoundException($"There is no comparison '{id}' with the SML");

    private static async Task<byte[]> GetReportAsync(string id, LongRunningJobManager jobs, CancellationToken cancellationToken)
        => SmlReconciliation.GetReport(await GetComparisonAsync(id, jobs, cancellationToken)) ?? throw new SmpNotFoundException("The comparison failed and has no report");

    private static async Task<SmlRegistrationResponse> GetRegistrationAsync(SmlPublisherRegistration registration, IServiceProvider services, CancellationToken cancellationToken)
    {
        var settings = await services.GetRequiredService<SettingsManager>().GetAsync(cancellationToken);
        var sml = await services.GetRequiredService<SmlInfoManager>().GetAsync(settings.SmlInfoId, cancellationToken);
        return new SmlRegistrationResponse(
            settings.SmlEnabled,
            sml?.Id,
            sml?.DisplayName,
            SmpFormReader.Trim(services.GetRequiredService<IOptions<SmpServerOptions>>().Value.Sml.SmpId),
            registration.DefaultLogicalAddress,
            await registration.GetRegistrationAsync(cancellationToken));
    }

    private static string ReadAddress(SmlAddressRequest request)
    {
        var errors = new SmpFormErrors();
        var address = SmpFormReader.ReadUrl(request.LogicalAddress, "logicalAddress", "The address", int.MaxValue, errors);
        errors.ThrowIfAny();
        return address;
    }

    private static SmpNotFoundException NoSml() => new("The SML does not exist");

    private static async Task<SmlResponse> GetAsync(string id, SmlInfoManager manager, SettingsManager settings, CancellationToken cancellationToken)
        => ToResponse(await manager.GetAsync(id, cancellationToken) ?? throw NoSml(), (await settings.GetAsync(cancellationToken)).SmlInfoId);

    private static SmlResponse ToResponse(SmlInfo sml, string? selectedId) => new(
        sml.Id,
        SmlInfoManager.GetVersion(sml),
        sml.DisplayName,
        sml.DnsZone,
        sml.ManagementServiceUrl,
        sml.UrlSuffixManageSmp,
        sml.UrlSuffixManageParticipant,
        sml.ClientCertificateRequired,
        sml.DnsZone.Contains("edelivery.tech.ec.europa.eu", StringComparison.OrdinalIgnoreCase),
        sml.Id == selectedId);

    // the checks of PageSecureSMLConfiguration
    private static SmlInfo Read(string id, SmlRequest request)
    {
        var errors = new SmpFormErrors();
        var name = ReadText(request.DisplayName, "displayName", "The name", errors);
        var zone = ReadText(request.DnsZone, "dnsZone", "The DNS zone", errors);
        if (zone.Length > 0 && Uri.CheckHostName(zone.TrimEnd('.')) != UriHostNameType.Dns)
        {
            errors.Add("dnsZone", "InvalidDnsZone", "The DNS zone must be a domain name");
        }

        var url = SmpFormReader.ReadUrl(request.ManagementServiceUrl, "managementServiceUrl", "The URL", UrlMaxLength, errors);
        var manageSmp = ReadSuffix(request.UrlSuffixManageSmp, "urlSuffixManageSmp", errors);
        var manageParticipant = ReadSuffix(request.UrlSuffixManageParticipant, "urlSuffixManageParticipant", errors);
        errors.ThrowIfAny();
        return new SmlInfo(id, name, zone.ToLowerInvariant(), url, manageSmp, manageParticipant, request.ClientCertificateRequired);
    }

    private static string ReadText(string? text, string field, string name, SmpFormErrors errors)
    {
        var value = SmpFormReader.ReadRequired(text, field, name, errors);
        if (value.Length > NameMaxLength)
        {
            errors.Add(field, "TooLong", $"{name} may have at most {NameMaxLength} characters");
        }

        return value;
    }

    private static string ReadSuffix(string? text, string field, SmpFormErrors errors)
    {
        var value = SmpFormReader.Trim(text) ?? string.Empty;
        if (value.Length > NameMaxLength)
        {
            errors.Add(field, "TooLong", $"The suffix may have at most {NameMaxLength} characters");
        }
        else if (value.Length > 0 && (value.Length == 1 || value[0] != '/' || !Uri.IsWellFormedUriString(value, UriKind.Relative)))
        {
            errors.Add(field, "InvalidSuffix", "The suffix must be empty, or start with a slash and go on as a URL");
        }

        return value;
    }
}
