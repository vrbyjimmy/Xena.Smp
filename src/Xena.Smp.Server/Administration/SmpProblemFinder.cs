// Xena.Smp - .NET port of phoss-SMP (https://github.com/phax/phoss-smp). Copyright 2026-2027 Jakub Vrbata.
// Licensed under the Apache License, Version 2.0 (see LICENSE).

using System.Globalization;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Xena.Smp.Data;
using Xena.Smp.Data.Entities;
using Xena.Smp.Data.Managers;
using Xena.Smp.Data.Security;
using Xena.Smp.Domain;
using Xena.Smp.Server.Caching;
using Xena.Smp.Server.Sml;

namespace Xena.Smp.Server.Administration;

/// <summary>How bad a problem is.</summary>
public enum SmpProblemLevel
{
    /// <summary>Something does not work.</summary>
    Error,

    /// <summary>Something will not work, or should not be so.</summary>
    Warning,

    /// <summary>Something that may be meant so.</summary>
    Info,
}

/// <summary>An endpoint with a problem.</summary>
public sealed record SmpProblemEndpoint(string ServiceGroupId, string DocumentTypeId, string ProcessId, string EndpointId);

/// <summary>Something that an administrator should look at.</summary>
/// <param name="Level">How bad it is.</param>
/// <param name="Title">What it is.</param>
/// <param name="Detail">More about it.</param>
/// <param name="ServiceGroupId">The service group it is about.</param>
/// <param name="Endpoint">The endpoint it is about.</param>
public sealed record SmpProblem(SmpProblemLevel Level, string Title, string? Detail = null, string? ServiceGroupId = null, SmpProblemEndpoint? Endpoint = null);

/// <summary>Looks for what is wrong with the setup and the data (<c>PageSecureTasksProblems</c> of phoss-SMP).</summary>
public sealed class SmpProblemFinder(
    IDbContextFactory<SmpDbContext> contextFactory,
    IOptions<SmpServerOptions> options,
    SmpCertificateStores stores,
    SmpSigningKey signingKey,
    SmpIdentifierNames names,
    SmpPublicDataCache cache,
    SmlPublisherRegistration registration,
    ServiceInformationManager information,
    TransportProfileManager transportProfiles,
    UserManager<SmpUser> users,
    TimeProvider time)
{
    // of one kind: more would hide the others
    private const int MaxOfOneKind = 500;
    private const int ExpiresSoonMonths = 3;

    private readonly List<SmpProblem> _problems = [];

    /// <summary>The problems, the worst first.</summary>
    public async Task<IReadOnlyList<SmpProblem>> FindAsync(CancellationToken cancellationToken = default)
    {
        _problems.Clear();
        CheckConfiguration();
        await CheckPasswordsAsync(cancellationToken);
        var settings = await cache.GetSettingsAsync(cancellationToken);
        await CheckSmlAsync(settings, cancellationToken);
        CheckDirectory(settings);
        await CheckServiceGroupsAsync(cancellationToken);
        await CheckEndpointsAsync(cancellationToken);
        await CheckEndpointCertificatesAsync(cancellationToken);
        return [.. _problems.OrderBy(p => p.Level)];
    }

    private void Add(SmpProblemLevel level, string title, string? detail = null) => _problems.Add(new SmpProblem(level, title, detail));

    private void CheckConfiguration()
    {
        var url = options.Value.PublicUrl;
        if (string.IsNullOrWhiteSpace(url))
        {
            Add(SmpProblemLevel.Warning, "The public URL is not configured", "Without Smp:PublicUrl the addresses in the responses come from the requests.");
        }
        else if (!Uri.TryCreate(url, UriKind.Absolute, out var parsed) || parsed.Scheme is not ("http" or "https"))
        {
            Add(SmpProblemLevel.Error, "The public URL is invalid", url);
        }

        if (signingKey.Signer is null)
        {
            Add(SmpProblemLevel.Error, "There is no key to sign the responses", "Service metadata is answered with an error until Smp:Keystore is configured.");
        }

        foreach (var (name, store) in new[] { ("keystore", stores.Keystore), ("truststore", stores.Truststore), ("keystore for the Peppol Directory", stores.DirectoryKeystore), ("truststore for the Peppol Directory", stores.DirectoryTruststore) })
        {
            if (store.Error is not null)
            {
                Add(SmpProblemLevel.Error, $"The {name} can not be loaded", $"{store.Path}: {store.Error}");
            }

            foreach (var certificate in store.Certificates)
            {
                CheckValidity(certificate, $"A certificate of the {name}", certificate.Subject);
            }
        }

        foreach (var (path, error) in names.Errors)
        {
            Add(SmpProblemLevel.Warning, "The file of the names of identifiers can not be read", $"{path}: {error}");
        }

        if (stores.Keystore.Certificates is [{ } own, ..] && SmpCertificateAuthority.Find(own.IssuerName) is { } authority)
        {
            if (authority.IsDeprecated)
            {
                Add(SmpProblemLevel.Warning, "The certificate of this SMP is of an authority that is not to be used any more", authority.Name);
            }

            if (stores.Keystore.Certificates.Count < authority.ChainLength)
            {
                Add(SmpProblemLevel.Warning, "The keystore has not all certificates of the authorities", $"{authority.Name}: {authority.ChainLength} certificates are expected, it has {stores.Keystore.Certificates.Count}.");
            }
        }
    }

    private void CheckValidity(X509Certificate2 certificate, string what, string detail)
    {
        var now = time.GetUtcNow();
        if (certificate.NotAfter.ToUniversalTime() <= now.UtcDateTime)
        {
            Add(SmpProblemLevel.Error, what + " has expired", $"{detail} (on {Format(certificate.NotAfter)})");
        }
        else if (certificate.NotBefore.ToUniversalTime() > now.UtcDateTime)
        {
            Add(SmpProblemLevel.Error, what + " is not valid yet", $"{detail} (from {Format(certificate.NotBefore)})");
        }
        else if (certificate.NotAfter.ToUniversalTime() <= now.AddMonths(ExpiresSoonMonths).UtcDateTime)
        {
            Add(SmpProblemLevel.Warning, what + " expires soon", $"{detail} (on {Format(certificate.NotAfter)})");
        }
    }

    private async Task CheckPasswordsAsync(CancellationToken cancellationToken)
    {
        // a database that was taken over may still have the user that phoss-SMP creates
        var known = new List<(string Name, string Password, string Text)> { ("admin@helger.com", "password", "It is the one that everybody knows from phoss-SMP.") };
        if (options.Value.InitialAdministrator is { UserName.Length: > 0, Password.Length: > 0 } first)
        {
            known.Add((first.UserName, first.Password, "It is still the one of the configuration (Smp:InitialAdministrator)."));
        }

        foreach (var (name, password, text) in known)
        {
            cancellationToken.ThrowIfCancellationRequested();

            // only verified: UserManager.CheckPasswordAsync could store a new hash
            if (await users.FindByNameAsync(name) is { PasswordHash: { } hash } user && !user.Disabled
                && users.PasswordHasher.VerifyHashedPassword(user, hash, password) != PasswordVerificationResult.Failed)
            {
                Add(SmpProblemLevel.Error, $"Change the password of the user {user.UserName}", text);
            }
        }
    }

    private async Task CheckSmlAsync(SmpSettings settings, CancellationToken cancellationToken)
    {
        if (!settings.SmlEnabled)
        {
            if (settings.SmlRequired)
            {
                Add(SmpProblemLevel.Error, "The SML is needed, but it is switched off", "New service groups are not registered in it.");
            }

            return;
        }

        if (string.IsNullOrEmpty(settings.SmlInfoId))
        {
            Add(SmpProblemLevel.Error, "No SML is selected", "Choose one in the settings.");
            return;
        }

        switch (await registration.GetRegistrationAsync(cancellationToken))
        {
            case null:
                Add(SmpProblemLevel.Error, "The connection to the SML is not configured", "It needs the ID of this SMP (Smp:Sml:SmpId) and a certificate.");
                break;
            case { State: SmlRegistrationState.NotRegistered } r:
                Add(SmpProblemLevel.Error, "This SMP is not registered in the SML", $"{r.SmpId} in {r.SmlId}");
                break;
            case { State: SmlRegistrationState.CheckFailed } r:
                Add(SmpProblemLevel.Warning, "The SML did not say whether this SMP is registered", r.Error);
                break;
            case { } r when registration.DefaultLogicalAddress is { } expected && !string.Equals(r.LogicalAddress?.TrimEnd('/'), expected.TrimEnd('/'), StringComparison.OrdinalIgnoreCase):
                Add(SmpProblemLevel.Warning, "The SML has another address of this SMP", $"There: {r.LogicalAddress}, here: {expected}");
                break;
        }
    }

    private void CheckDirectory(SmpSettings settings)
    {
        if (!settings.DirectoryIntegrationEnabled)
        {
            if (settings.DirectoryIntegrationRequired)
            {
                Add(SmpProblemLevel.Error, "The Peppol Directory is needed, but it is switched off", "Business cards are not told to it.");
            }

            return;
        }

        if (string.IsNullOrWhiteSpace(settings.DirectoryHostName))
        {
            Add(SmpProblemLevel.Error, "The Peppol Directory is switched on, but its address is missing");
        }
    }

    private async Task CheckServiceGroupsAsync(CancellationToken cancellationToken)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        if (!await db.ServiceGroups.AnyAsync(cancellationToken))
        {
            Add(SmpProblemLevel.Warning, "There is no service group", "So far nobody can find anything in this SMP.");
            return;
        }

        var empty = await db.ServiceGroups
            .Where(g => !db.Endpoints.Any(e => e.ParticipantScheme == g.ParticipantScheme && e.ParticipantValue == g.ParticipantValue)
                && !db.Redirects.Any(r => r.ParticipantScheme == g.ParticipantScheme && r.ParticipantValue == g.ParticipantValue))
            .OrderBy(g => g.ParticipantScheme).ThenBy(g => g.ParticipantValue)
            .Select(g => g.ParticipantScheme + "::" + g.ParticipantValue)
            .Take(MaxOfOneKind + 1).ToListAsync(cancellationToken);
        AddAll(empty.ConvertAll(id => new SmpProblem(SmpProblemLevel.Info, "A service group has no endpoint and no redirect", ServiceGroupId: id)));
    }

    private async Task CheckEndpointsAsync(CancellationToken cancellationToken)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        var now = time.GetUtcNow();
        var soon = now.AddMonths(ExpiresSoonMonths);
        var profiles = (await transportProfiles.GetAllAsync(cancellationToken)).Select(p => p.Id).ToArray();

        await FindAsync(db.Endpoints.Where(e => (e.AccessPoint != null ? e.AccessPoint.EndpointReference : e.EndpointReference) == null || (e.AccessPoint != null ? e.AccessPoint.EndpointReference : e.EndpointReference) == ""), SmpProblemLevel.Error, "An endpoint has no URL", null);
        await FindAsync(db.Endpoints.Where(e => !profiles.Contains(e.TransportProfile)), SmpProblemLevel.Warning, "An endpoint has a transport profile that is not in the list", e => e.Profile);
        await FindAsync(db.Endpoints.Where(e => e.ServiceExpiration != null && e.ServiceExpiration <= now), SmpProblemLevel.Error, "An endpoint is not valid any more", e => "It ended on " + Format(e.End));
        await FindAsync(db.Endpoints.Where(e => e.ServiceActivation != null && e.ServiceActivation > now), SmpProblemLevel.Warning, "An endpoint is not valid yet", e => "It starts on " + Format(e.Start));
        await FindAsync(db.Endpoints.Where(e => e.ServiceExpiration > now && e.ServiceExpiration <= soon), SmpProblemLevel.Warning, "An endpoint ends soon", e => "On " + Format(e.End));

        async Task FindAsync(IQueryable<EndpointRow> query, SmpProblemLevel level, string title, Func<(string Profile, DateTimeOffset? Start, DateTimeOffset? End), string>? getDetail)
        {
            var rows = await query.OrderBy(e => e.ParticipantScheme).ThenBy(e => e.ParticipantValue).ThenBy(e => e.Id).Take(MaxOfOneKind + 1)
                .Select(e => new
                {
                    Participant = e.ParticipantScheme + "::" + e.ParticipantValue,
                    DocumentType = e.DocumentTypeScheme + "::" + e.DocumentTypeValue,
                    Process = e.ProcessScheme + "::" + e.ProcessValue,
                    e.Id,
                    e.TransportProfile,
                    e.ServiceActivation,
                    e.ServiceExpiration,
                })
                .ToListAsync(cancellationToken);
            AddAll(rows.ConvertAll(r => new SmpProblem(
                level, title, getDetail?.Invoke((r.TransportProfile, r.ServiceActivation, r.ServiceExpiration)), r.Participant, new SmpProblemEndpoint(r.Participant, r.DocumentType, r.Process, r.Id))));
        }
    }

    private async Task CheckEndpointCertificatesAsync(CancellationToken cancellationToken)
    {
        foreach (var (text, usage) in await information.GetEndpointCertificateUsageAsync(cancellationToken))
        {
            var used = string.Create(CultureInfo.InvariantCulture, $"{usage.EndpointCount} endpoints of {usage.ServiceGroupCount} service groups");
            if (string.IsNullOrWhiteSpace(text))
            {
                Add(SmpProblemLevel.Error, "Endpoints have no certificate", used);
                continue;
            }

            try
            {
                using var certificate = X509CertificateLoader.LoadCertificate(Convert.FromBase64String(text));
                CheckValidity(certificate, "A certificate of endpoints", $"{certificate.Subject}, in {used}");
            }
            catch (Exception ex) when (ex is FormatException or CryptographicException)
            {
                Add(SmpProblemLevel.Error, "The certificate of endpoints can not be read", $"{used}, e.g. {usage.ServiceGroupIds.Order(StringComparer.Ordinal).First()}");
            }
        }
    }

    // one more than are shown was read
    private void AddAll(List<SmpProblem> found)
    {
        _problems.AddRange(found.Take(MaxOfOneKind));
        if (found.Count > MaxOfOneKind)
        {
            Add(found[0].Level, found[0].Title, $"There are more than these {MaxOfOneKind}.");
        }
    }

    private static string Format(DateTime value) => value.ToUniversalTime().ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private string Format(DateTimeOffset? value) => value is { } v ? options.Value.GetTimeZone().Convert(v).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) : string.Empty;
}
