// Xena.Smp - .NET port of phoss-SMP (https://github.com/phax/phoss-smp).
// Copyright (C) 2014-2026 Philip Helger and contributors; .NET port Copyright 2026-2027 Jakub Vrbata.
// This Source Code Form is subject to the terms of the Mozilla Public License, v. 2.0. If a copy of the MPL
// was not distributed with this file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Xena.Smp.Audit;
using Xena.Smp.Server.Caching;
using Xena.Smp.Sml;

namespace Xena.Smp.Server.Sml;

/// <summary>Whether the SML knows this SMP.</summary>
public enum SmlRegistrationState
{
    /// <summary>It does.</summary>
    Registered,

    /// <summary>It does not.</summary>
    NotRegistered,

    /// <summary>It did not say.</summary>
    CheckFailed,
}

/// <summary>The registration of this SMP in the SML at a time.</summary>
public sealed record SmlRegistration(
    SmlRegistrationState State, string SmlId, string SmpId, DateTimeOffset CheckedAt, string? LogicalAddress = null, string? PhysicalAddress = null, string? Error = null);

/// <summary>
/// The registration of this SMP itself in the SML: what the pages "SML registration" and "SML certificate update" of
/// phoss-SMP do.
/// </summary>
public sealed partial class SmlPublisherRegistration(
    SmlConnector connector,
    SmpPublicDataCache cache,
    ISmpAuditor auditor,
    TimeProvider time,
    IOptions<SmpServerOptions> options,
    ILogger<SmlPublisherRegistration> logger)
{
    private const string Purpose = "this SMP can not be registered or changed in it";

    /// <summary>The address to register when none is given: <c>Smp:Sml:LogicalAddress</c>, else the public URL.</summary>
    public string? DefaultLogicalAddress
        => string.IsNullOrWhiteSpace(options.Value.Sml.LogicalAddress) ? options.Value.PublicUrl : options.Value.Sml.LogicalAddress.Trim();

    /// <summary>Registers this SMP. Its participants are not registered by that.</summary>
    /// <exception cref="SmpBadRequestException">The address is no http or https URL.</exception>
    /// <exception cref="SmpSmlException">The SML refused.</exception>
    public Task RegisterAsync(string? logicalAddress = null, CancellationToken cancellationToken = default)
        => SaveAsync("smp-sml-create", "register", logicalAddress, (c, p, ct) => c.CreatePublisherAsync(p, ct), cancellationToken);

    /// <summary>Changes the address of this SMP.</summary>
    /// <exception cref="SmpBadRequestException">The address is no http or https URL.</exception>
    /// <exception cref="SmpSmlException">The SML refused.</exception>
    public Task UpdateAsync(string? logicalAddress = null, CancellationToken cancellationToken = default)
        => SaveAsync("smp-sml-update", "update", logicalAddress, (c, p, ct) => c.UpdatePublisherAsync(p, ct), cancellationToken);

    /// <summary>
    /// Removes this SMP from the SML, and with it ALL its participants. Registering it again does not bring them back;
    /// the comparison with the SML (<see cref="SmlReconciliation"/>) can.
    /// </summary>
    /// <exception cref="SmpSmlException">The SML refused.</exception>
    public async Task UnregisterAsync(CancellationToken cancellationToken = default)
    {
        var sml = await connector.ConnectAsync(Purpose, cancellationToken);
        await CallAsync(sml, "smp-sml-delete", "unregister", [sml.SmpId, sml.Client.Sml.ManagementServiceUrl], () => sml.Client.DeletePublisherAsync(sml.SmpId, CancellationToken.None));
    }

    /// <summary>
    /// The number of participants on the first page of the SML and whether there are more: what an administrator should
    /// see before <see cref="UnregisterAsync"/>.
    /// </summary>
    /// <exception cref="SmpSmlException">The SML refused.</exception>
    public async Task<(int Count, bool HasMore)> CountFirstPageAsync(CancellationToken cancellationToken = default)
    {
        var sml = await connector.ConnectAsync(Purpose, cancellationToken);
        try
        {
            var page = await sml.Client.ListParticipantsAsync(sml.SmpId, null, cancellationToken);
            return (page.Participants.Count, page.NextPageId is not null);
        }
        catch (SmlException ex)
        {
            throw Failed("list the participants of", sml.SmpId, ex);
        }
    }

    /// <summary>
    /// Announces the next certificate of this SMP to the SML. From the date (else from the start of its validity) the SML
    /// accepts only the new one; the keystore of the nodes has to be changed at the same time.
    /// </summary>
    /// <exception cref="SmpBadRequestException">The certificate or the date can not be used.</exception>
    /// <exception cref="SmpSmlException">The SML refused.</exception>
    public async Task PrepareCertificateChangeAsync(string pem, DateOnly? migrationDate, CancellationToken cancellationToken = default)
    {
        if (ReadNewCertificate(pem, migrationDate, out var read) is { } error)
        {
            throw new SmpBadRequestException(error.Message);
        }

        using var certificate = read!;
        var sml = await connector.ConnectAsync("its certificate can not be changed", cancellationToken);
        await CallAsync(
            sml,
            "smp-sml-update-cert",
            "announce the new certificate of",
            [certificate.Subject, certificate.SerialNumber, migrationDate],
            () => sml.Client.PrepareChangeCertificateAsync(certificate.ExportCertificatePem(), migrationDate, CancellationToken.None));
    }

    /// <summary>Checks a certificate for <see cref="PrepareCertificateChangeAsync"/> as the page of phoss-SMP does.</summary>
    /// <returns>Why it can not be used, and whether the migration date is the reason; <c>null</c> when it can.</returns>
    public (string Message, bool IsDate)? ReadNewCertificate(string pem, DateOnly? migrationDate, out X509Certificate2? certificate)
    {
        certificate = null;
        try
        {
            certificate = X509Certificate2.CreateFromPem(pem);
        }
        catch (CryptographicException)
        {
            return ("The new public certificate is no PEM certificate (-----BEGIN CERTIFICATE-----)", false);
        }

        // the days are those of the time zone of the SMP
        var zone = options.Value.GetTimeZone();
        var now = zone.Convert(time.GetUtcNow());
        var notBefore = zone.Convert(certificate.NotBefore);
        var notAfter = zone.Convert(certificate.NotAfter);
        (string Message, bool IsDate)? error = notAfter <= now ? ("The new certificate is expired", false)
            : migrationDate is not { } date ? notBefore <= now ? ("Without a migration date the new certificate must become valid in the future", true) : null
            : date <= DateOnly.FromDateTime(now.DateTime) ? ("The migration date must be in the future", true)
            : date < DateOnly.FromDateTime(notBefore.DateTime) || date > DateOnly.FromDateTime(notAfter.DateTime) ? ("The migration date must be within the validity of the new certificate", true)
            : null;
        if (error is not null)
        {
            certificate.Dispose();
            certificate = null;
        }

        return error;
    }

    /// <summary>
    /// Whether the SML knows this SMP. The answer is cached for all nodes until the registration or the SML changes;
    /// <c>null</c> when the SML is disabled or not configured.
    /// </summary>
    public async Task<SmlRegistration?> GetRegistrationAsync(CancellationToken cancellationToken = default)
    {
        SmlConnection? sml;
        try
        {
            sml = await connector.TryConnectAsync(cancellationToken);
        }
        catch (SmpPreconditionFailedException)
        {
            return null;
        }

        if (sml is null)
        {
            return null;
        }

        try
        {
            return await cache.GetSmlRegistrationAsync(CacheName(sml), ct => ReadAsync(sml, ct), cancellationToken);
        }
        catch (SmlException ex)
        {
            // not kept: the next one asks again
            LogFailed(ex, "read the registration of", sml.SmpId);
            return new SmlRegistration(SmlRegistrationState.CheckFailed, sml.Client.Sml.Id, sml.SmpId, time.GetUtcNow()) { Error = ex.Message };
        }
    }

    private async Task<SmlRegistration?> ReadAsync(SmlConnection sml, CancellationToken cancellationToken)
    {
        var result = new SmlRegistration(SmlRegistrationState.Registered, sml.Client.Sml.Id, sml.SmpId, time.GetUtcNow());
        try
        {
            var publisher = await sml.Client.ReadPublisherAsync(sml.SmpId, cancellationToken);
            return result with { LogicalAddress = publisher.LogicalAddress, PhysicalAddress = publisher.PhysicalAddress };
        }
        catch (SmlException ex) when (ex.Kind == SmlErrorKind.NotFound)
        {
            return result with { State = SmlRegistrationState.NotRegistered };
        }
    }

    private async Task SaveAsync(string action, string verb, string? logicalAddress, Func<SmlClient, SmlPublisher, CancellationToken, Task> call, CancellationToken cancellationToken)
    {
        logicalAddress = string.IsNullOrWhiteSpace(logicalAddress) ? DefaultLogicalAddress : logicalAddress.Trim();
        if (!Uri.TryCreate(logicalAddress, UriKind.Absolute, out var url) || url.Scheme is not ("http" or "https"))
        {
            throw new SmpBadRequestException($"The logical address '{logicalAddress}' must be an http or https URL");
        }

        var sml = await connector.ConnectAsync(Purpose, cancellationToken);
        var publisher = new SmlPublisher(sml.SmpId, logicalAddress, SmlMessages.PhysicalAddress);
        await CallAsync(
            sml,
            action,
            verb,
            [sml.SmpId, publisher.PhysicalAddress, publisher.LogicalAddress, sml.Client.Sml.ManagementServiceUrl],
            () => call(sml.Client, publisher, CancellationToken.None));
    }

    private async Task CallAsync(SmlConnection sml, string action, string verb, object?[] details, Func<Task> call)
    {
        try
        {
            await call();
        }
        catch (SmlException ex)
        {
            LogFailed(ex, verb, sml.SmpId);
            await auditor.AuditAsync(AuditActionType.Execute, false, action, [.. details, ex.Kind.ToString(), ex.Message]);
            throw Failed(verb, sml.SmpId, ex);
        }
        finally
        {
            // after a failure too: a call that timed out may have been done
            await cache.InvalidateSmlRegistrationAsync(CacheName(sml));
        }

        await auditor.AuditAsync(AuditActionType.Execute, true, action, details);
    }

    private static string CacheName(SmlConnection sml) => sml.Client.Sml.ManageServiceMetaDataEndpointAddress + "|" + sml.SmpId;

    private static SmpSmlException Failed(string verb, string smpId, SmlException ex) => new($"Failed to {verb} the SMP '{smpId}' in the SML - {ex.Message}", ex);

    [LoggerMessage(Level = LogLevel.Error, Message = "Failed to {Verb} the SMP '{SmpId}' in the SML")]
    private partial void LogFailed(Exception exception, string verb, string smpId);
}
