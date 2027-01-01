// Xena.Smp - .NET port of phoss-SMP (https://github.com/phax/phoss-smp). Copyright 2026-2027 Jakub Vrbata.
// Licensed under the Apache License, Version 2.0 (see LICENSE).
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Xena.Smp.Data.Managers;
using Xena.Smp.Domain;
using Xena.Smp.Server.Rest;

namespace Xena.Smp.Server.Administration;

/// <summary>A value that a bulk change can replace.</summary>
/// <param name="Key">What finds it again: the value itself, or the SHA-256 hash of a certificate; empty when there is none, which can not be changed.</param>
/// <param name="Name">The value as it is shown.</param>
/// <param name="Certificate">The facts of a certificate.</param>
/// <param name="ServiceGroupCount">How many service groups have it.</param>
/// <param name="EndpointCount">How many endpoints have it; <c>null</c> for owners.</param>
public sealed record BulkChangeValueResponse(string Key, string Name, CertificateResponse? Certificate, int ServiceGroupCount, int? EndpointCount);

/// <summary>One value with what is needed to change it.</summary>
/// <param name="Value">The value.</param>
/// <param name="Text">The value as the change takes it: of a certificate its text.</param>
/// <param name="ServiceGroupIds">The service groups that have it.</param>
public sealed record BulkChangeDetailResponse(BulkChangeValueResponse Value, string Text, IReadOnlyList<string> ServiceGroupIds);

/// <summary>
/// The bulk changes of endpoints and of the owners of service groups, for administrators: what there is to change
/// (<c>PageSecureEndpointChange…</c> and <c>PageSecureServiceGroupChangeOwner</c> of phoss-SMP), and the start of a
/// change with the fields of the REST API (<see cref="SmpBulkChangeApi"/>).
/// </summary>
internal static class SmpBulkChangeEndpoints
{
    public static void Map(IEndpointRouteBuilder administrators)
    {
        var api = administrators.MapGroup("/bulk-changes/{kind}");
        api.MapGet(string.Empty, async (string kind, ServiceInformationManager information, ServiceGroupManager serviceGroups, UserDirectory users, CancellationToken cancellationToken) =>
        {
            if (kind == SmpBulkChangeApi.OwnerKind)
            {
                var counts = await serviceGroups.GetCountsOfOwnersAsync(cancellationToken);
                var names = await users.GetNamesAsync(counts.Keys, cancellationToken);
                return counts.Select(c => new BulkChangeValueResponse(c.Key, names.GetValueOrDefault(c.Key, c.Key), null, c.Value, null)).OrderBy(v => v.Name, StringComparer.OrdinalIgnoreCase).ToList();
            }

            return (await GetUsageAsync(kind, information, cancellationToken)).Select(u => ToResponse(kind, u.Key, u.Value)).OrderBy(v => v.Name, StringComparer.Ordinal).ToList();
        });
        api.MapGet("/value", async (string kind, string key, ServiceInformationManager information, ServiceGroupManager serviceGroups, UserDirectory users, CancellationToken cancellationToken) =>
        {
            if (kind == SmpBulkChangeApi.OwnerKind)
            {
                var ids = (await serviceGroups.GetAllOfOwnerAsync(key, cancellationToken)).Select(g => g.Id).ToList();
                return ids.Count == 0
                    ? throw NotUsed()
                    : new BulkChangeDetailResponse(
                        new BulkChangeValueResponse(key, (await users.GetNamesAsync([key], cancellationToken)).GetValueOrDefault(key, key), null, ids.Count, null), key, ids);
            }

            if (key.Length == 0)
            {
                throw NotUsed();
            }

            var (text, usage) = (await GetUsageAsync(kind, information, cancellationToken)).FirstOrDefault(u => GetKey(kind, u.Key) == key);
            return usage is null ? throw NotUsed() : new BulkChangeDetailResponse(ToResponse(kind, text, usage), text, [.. usage.ServiceGroupIds.Order(StringComparer.Ordinal)]);
        });
        api.MapPost(string.Empty, async (string kind, JsonObject request, SmpBulkChangeApi changes, ClaimsPrincipal user, CancellationToken cancellationToken)
            => TypedResults.Accepted((string?)null, new StartedJobResponse(await changes.StartAsync(kind, request, SmpMigrationEndpoints.GetApiUser(user).Id, cancellationToken))));
    }

    private static Task<IReadOnlyDictionary<string, EndpointUsageInfo>> GetUsageAsync(string kind, ServiceInformationManager information, CancellationToken cancellationToken) => kind switch
    {
        "url" => information.GetEndpointUrlUsageAsync(cancellationToken),
        "technicalcontacturl" => information.GetEndpointTechnicalContactUrlUsageAsync(cancellationToken),
        "servicevalidity" => information.GetEndpointDocumentTypeUsageAsync(cancellationToken),
        "certificate" => information.GetEndpointCertificateUsageAsync(cancellationToken),
        _ => throw new SmpNotFoundException($"There is no bulk change '{kind}'"),
    };

    private static SmpNotFoundException NotUsed() => new("Nothing has this value any more");

    private static string GetKey(string kind, string value) => kind == "certificate" && value.Length > 0 ? Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value))) : value;

    private static BulkChangeValueResponse ToResponse(string kind, string value, EndpointUsageInfo usage)
    {
        var certificate = kind == "certificate" ? CertificateResponse.Of(value) : null;
        return new BulkChangeValueResponse(GetKey(kind, value), kind == "certificate" ? certificate?.Subject ?? "Invalid certificate" : value, certificate, usage.ServiceGroupIds.Count, usage.EndpointCount);
    }
}
