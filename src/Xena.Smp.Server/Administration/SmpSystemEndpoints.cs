// Xena.Smp - .NET port of phoss-SMP (https://github.com/phax/phoss-smp). Copyright 2026-2027 Jakub Vrbata.
// Licensed under the Apache License, Version 2.0 (see LICENSE).

using System.Security.Cryptography.X509Certificates;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Xena.Smp.Data;
using Xena.Smp.Data.Managers;

namespace Xena.Smp.Server.Administration;

/// <summary>A keystore or truststore: <c>keystore</c>, <c>truststore</c>, <c>directory-keystore</c> or <c>directory-truststore</c>.</summary>
/// <param name="Kind">Which one.</param>
/// <param name="Path">Its path, <c>null</c> when none is configured.</param>
/// <param name="Error">Why it can not be used.</param>
/// <param name="Authority">The known authority that issued the certificate of a keystore.</param>
/// <param name="ExpectedChainLength">How many certificates a keystore of this authority should have: its own, and those of the authorities.</param>
/// <param name="Certificates">The certificates, of a keystore that of the key first.</param>
public sealed record CertificateStoreResponse(string Kind, string? Path, string? Error, KnownAuthorityResponse? Authority, int? ExpectedChainLength, IReadOnlyList<CertificateResponse> Certificates);

/// <summary>A known authority for the certificates of SMPs.</summary>
public sealed record KnownAuthorityResponse(string Name, bool IsDeprecated);

/// <summary>A source of the configuration; the first one that has a value wins.</summary>
public sealed record ConfigurationSourceResponse(string Name, int ValueCount);

/// <summary>A value of the configuration. <c>IsSecret</c>: it is not told.</summary>
public sealed record ConfigurationValueResponse(string Key, string? Value, bool IsSecret, string? Source);

/// <summary>The configuration of this node.</summary>
public sealed record ConfigurationResponse(IReadOnlyList<ConfigurationSourceResponse> Sources, IReadOnlyList<ConfigurationValueResponse> Values);

/// <summary>What this node was set up with: certificates, configuration and names of identifiers; and what is wrong with it.</summary>
internal static class SmpSystemEndpoints
{
    private static readonly string[] Sections = ["Smp:", "ConnectionStrings:", "Kestrel:", "Logging:", "AllowedHosts", "Urls"];
    private static readonly string[] SecretParts = ["Password", "Secret", "Token", "ConnectionString", "Credential", "ApiKey", "Headers", "Garnet"];

    public static void Map(IEndpointRouteBuilder api, IEndpointRouteBuilder administrators)
    {
        administrators.MapGet("/certificates", (SmpCertificateStores stores) => ToResponse(stores));
        administrators.MapPost("/certificates/reload", (SmpCertificateStores stores) =>
        {
            stores.Reload();
            return ToResponse(stores);
        });
        administrators.MapGet("/problems", async (SmpProblemFinder problems, CancellationToken cancellationToken) => await problems.FindAsync(cancellationToken));
        administrators.MapGet("/configuration", (IConfiguration configuration) => ReadConfiguration(configuration));

        api.MapGet("/identifier-names/{kind}", (string kind, SmpIdentifierNames names) => (kind switch
        {
            "document-types" => names.DocumentTypes,
            "processes" => names.Processes,
            _ => throw new SmpNotFoundException($"There are no names of '{kind}'"),
        }).Values.OrderBy(n => n.Name, StringComparer.OrdinalIgnoreCase).ThenBy(n => n.Id, StringComparer.Ordinal));
        administrators.MapPost("/identifier-names/reload", (SmpIdentifierNames names) =>
        {
            names.Reload();
            return TypedResults.NoContent();
        });
        api.MapPost("/transport-profiles/defaults", async (TransportProfileManager manager, CancellationToken cancellationToken) =>
        {
            var existing = (await manager.GetAllAsync(cancellationToken)).Select(p => p.Id).ToHashSet(StringComparer.Ordinal);
            foreach (var profile in SmpDatabaseInitializer.PredefinedTransportProfiles.Where(p => !existing.Contains(p.Id)))
            {
                await manager.CreateAsync(profile.Id, profile.Name, profile.IsDeprecated, cancellationToken);
            }

            return TypedResults.NoContent();
        });
    }

    /// <summary>Whether the value is not to be shown.</summary>
    internal static bool IsSecret(string key, string? value) => Array.Exists(SecretParts, s => key.Contains(s, StringComparison.OrdinalIgnoreCase))
        || (Uri.TryCreate(value, UriKind.Absolute, out var url) && url.UserInfo.Length > 0);

    internal static ConfigurationResponse ReadConfiguration(IConfiguration configuration)
    {
        var providers = (configuration as IConfigurationRoot)?.Providers.Reverse().ToList() ?? [];
        var keys = configuration.AsEnumerable().Where(p => p.Value is not null).Select(p => p.Key)
            .Where(k => Array.Exists(Sections, s => s.EndsWith(':') ? k.StartsWith(s, StringComparison.OrdinalIgnoreCase) : k.Equals(s, StringComparison.OrdinalIgnoreCase)))
            .Order(StringComparer.OrdinalIgnoreCase)
            .ToList();
        var values = keys.ConvertAll(key =>
        {
            var source = providers.Find(p => p.TryGet(key, out _));
            var value = configuration[key];
            var isSecret = IsSecret(key, value);
            return new ConfigurationValueResponse(key, isSecret ? null : value, isSecret && !string.IsNullOrEmpty(value), source?.ToString());
        });
        return new ConfigurationResponse([.. providers.Select(p => new ConfigurationSourceResponse(p.ToString() ?? p.GetType().Name, keys.Count(k => p.TryGet(k, out _))))], values);
    }

    private static IReadOnlyList<CertificateStoreResponse> ToResponse(SmpCertificateStores stores) =>
    [
        Of("keystore", stores.Keystore), Of("truststore", stores.Truststore), Of("directory-keystore", stores.DirectoryKeystore), Of("directory-truststore", stores.DirectoryTruststore),
    ];

    private static CertificateStoreResponse Of(string kind, SmpCertificateStore store)
    {
        var authority = kind.EndsWith("keystore", StringComparison.Ordinal) && store.Certificates is [{ } first, ..] ? SmpCertificateAuthority.Find(first.IssuerName) : null;
        return new CertificateStoreResponse(
            kind, store.Path, store.Error, authority is null ? null : new KnownAuthorityResponse(authority.Name, authority.IsDeprecated), authority?.ChainLength, [.. store.Certificates.Select(CertificateResponse.Of)]);
    }
}
