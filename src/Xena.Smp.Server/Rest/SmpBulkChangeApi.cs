// Xena.Smp - .NET port of phoss-SMP (https://github.com/phax/phoss-smp).
// Copyright (C) 2014-2026 Philip Helger and contributors; .NET port Copyright 2026 Jakub Vrbata.
// This Source Code Form is subject to the terms of the Mozilla Public License, v. 2.0. If a copy of the MPL
// was not distributed with this file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Globalization;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Xena.Smp.Data;
using Xena.Smp.Data.Managers;
using Xena.Smp.Domain;
using Xena.Smp.Identifiers;
using Xena.Smp.Server.Security;
using Xena.Smp.Server.Telemetry;

namespace Xena.Smp.Server.Rest;

/// <summary>
/// The bulk changes of endpoints (<c>POST /endpoints/{url|technicalcontacturl|servicevalidity|certificate}/bulk-change</c>
/// of phoss-SMP). One change of a kind runs at a time in the whole cluster; with <c>?wait=true</c> the request waits
/// for the result, else it is answered with 202 and the change runs in the background of the node.
/// </summary>
public sealed partial class SmpBulkChangeApi(
    ServiceInformationManager serviceInformation,
    SmpServiceGroupApi serviceGroupApi,
    ServiceGroupManager serviceGroups,
    IDbContextFactory<SmpDbContext> contextFactory,
    SmpBackgroundWork backgroundWork,
    ILogger<SmpBulkChangeApi> logger)
{
    /// <summary>The query parameter that waits for the result.</summary>
    public const string ParamWait = "wait";

    /// <summary>The kinds of bulk change (the path segment after <c>/endpoints/</c>).</summary>
    public static readonly IReadOnlySet<string> Kinds = new HashSet<string>(StringComparer.Ordinal) { "url", "technicalcontacturl", "servicevalidity", "certificate" };

    /// <summary>Runs a bulk change of the kind with the JSON body; writes the response.</summary>
    public async Task ExecuteAsync(HttpContext context, string kind, JsonObject body, SmpApiUser user)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(body);
        ArgumentNullException.ThrowIfNull(user);
        if (!user.IsAdministrator)
        {
            // phoss-SMP lets any user change the endpoints of all service groups; here only administrators may
            throw new SmpUnauthorizedException($"User '{user.UserName}' is not an administrator and therefore not allowed to run bulk changes");
        }

        var ct = context.RequestAborted;
        var (lockKey, description, change) = kind switch
        {
            "url" => await PrepareUrlAsync(body, ct),
            "technicalcontacturl" => await PrepareTechnicalContactUrlAsync(body, ct),
            "servicevalidity" => await PrepareServiceValidityAsync(body, ct),
            _ => PrepareCertificate(body),
        };

        // before the lock: an invalid value throws, and the lock would stay
        var wait = SmpRestIo.GetBoolParameter(context, ParamWait, false);
        var clusterLock = await SmpClusterLock.TryAcquireAsync(contextFactory, lockKey, ct)
            ?? throw new SmpServiceUnavailableException($"Another bulk change of the {description} is already running. Please try again later");
        if (wait)
        {
            int changed;
            await using (clusterLock)
            {
                changed = await SmpTelemetry.TraceAsync("smp.bulk-change " + kind, () => change(ct));
            }

            await SmpRestIo.WriteJsonAsync(context, new JsonObject { ["status"] = "completed", ["endpointsChanged"] = changed });
            return;
        }

        backgroundWork.Run(
            async stopping =>
            {
                // the request and its user are gone by the time of the audit
                SmpHttpCurrentUserProvider.SetBackgroundUser(user.Id);

                // nothing observes this task: every failure, of the release of the lock too, is logged
                try
                {
                    await using (clusterLock)
                    {
                        var changed = await SmpTelemetry.TraceAsync("smp.bulk-change " + kind, () => change(stopping));
                        LogFinished(description, changed);
                    }
                }
                catch (Exception ex) when (ex is not OutOfMemoryException)
                {
                    LogFailed(ex, description);
                }
            });
        LogStarted(description);
        await SmpRestIo.WriteJsonAsync(context, new JsonObject { ["status"] = "accepted" }, StatusCodes.Status202Accepted);
    }

    private async Task<ParticipantIdentifier?> GetServiceGroupAsync(JsonObject body, CancellationToken cancellationToken)
    {
        var text = SmpRestIo.GetString(body, "serviceGroupID");
        if (text is null)
        {
            // an empty value of a script must not change the endpoints of everyone
            return !body.ContainsKey("serviceGroupID")
                ? null
                : throw new SmpBadRequestException("Field 'serviceGroupID' must be a service group ID; leave it out to change all service groups");
        }

        var id = serviceGroupApi.Identifiers.ParseParticipantIdentifier(text)
            ?? throw new SmpBadRequestException($"The provided service group ID '{text}' is invalid");
        return await serviceGroups.ContainsAsync(id, cancellationToken) ? id : throw new SmpNotFoundException($"The service group '{text}' does not exist");
    }

    private async Task<(long, string, Func<CancellationToken, Task<int>>)> PrepareUrlAsync(JsonObject body, CancellationToken cancellationToken)
    {
        var oldUrl = SmpRestIo.GetString(body, "oldURL") ?? throw new SmpBadRequestException("Field 'oldURL' is required");
        if (!IsValidUrl(oldUrl))
        {
            throw new SmpBadRequestException("The old URL is invalid");
        }

        var newUrl = SmpRestIo.GetString(body, "newURL") ?? throw new SmpBadRequestException("Field 'newURL' is required");
        CheckNewUrl(newUrl);
        if (!IsValidUrl(newUrl))
        {
            throw new SmpBadRequestException("The new URL is invalid");
        }

        if (newUrl == oldUrl)
        {
            throw new SmpBadRequestException("The new URL is identical to the old URL");
        }

        var participantId = await GetServiceGroupAsync(body, cancellationToken);
        return (SmpClusterLock.EndpointUrlBulkChange, "endpoint URL", ct => serviceInformation.UpdateAllEndpointUrlsAsync(participantId, oldUrl, newUrl, ct));
    }

    private async Task<(long, string, Func<CancellationToken, Task<int>>)> PrepareTechnicalContactUrlAsync(JsonObject body, CancellationToken cancellationToken)
    {
        var oldUrl = SmpRestIo.GetString(body, "oldURL") ?? throw new SmpBadRequestException("Field 'oldURL' is required");
        var newUrl = SmpRestIo.GetString(body, "newURL") ?? throw new SmpBadRequestException("Field 'newURL' is required");
        CheckNewUrl(newUrl);
        if (newUrl == oldUrl)
        {
            throw new SmpBadRequestException("The new technical contact URL is identical to the old technical contact URL");
        }

        var participantId = await GetServiceGroupAsync(body, cancellationToken);
        return (SmpClusterLock.EndpointTechnicalContactUrlBulkChange, "endpoint technical contact URL",
            ct => serviceInformation.UpdateAllEndpointTechnicalContactUrlsAsync(participantId, oldUrl, newUrl, ct));
    }

    private async Task<(long, string, Func<CancellationToken, Task<int>>)> PrepareServiceValidityAsync(JsonObject body, CancellationToken cancellationToken)
    {
        var documentTypeText = SmpRestIo.GetString(body, "documentTypeID") ?? throw new SmpBadRequestException("Field 'documentTypeID' is required");
        var documentTypeId = serviceGroupApi.Identifiers.ParseDocumentTypeIdentifier(documentTypeText)
            ?? throw new SmpBadRequestException($"The provided document type ID '{documentTypeText}' is invalid");
        var participantId = await GetServiceGroupAsync(body, cancellationToken);
        var changeActivation = body.ContainsKey("serviceActivationDate");
        var changeExpiration = body.ContainsKey("serviceExpirationDate");
        if (!changeActivation && !changeExpiration)
        {
            throw new SmpBadRequestException("At least one of the fields 'serviceActivationDate' and 'serviceExpirationDate' is required");
        }

        var activation = changeActivation ? ParseDate(body, serviceGroupApi.TimeZone, "serviceActivationDate") : null;
        var expiration = changeExpiration ? ParseDate(body, serviceGroupApi.TimeZone, "serviceExpirationDate") : null;
        if (activation is not null && expiration is not null && activation > expiration)
        {
            throw new SmpBadRequestException("'serviceActivationDate' must not be after 'serviceExpirationDate'");
        }

        return (SmpClusterLock.EndpointServiceValidityBulkChange, "endpoint service validity",
            ct => serviceInformation.UpdateAllEndpointValidityAsync(documentTypeId, participantId, changeActivation, activation, changeExpiration, expiration, ct));
    }

    private (long, string, Func<CancellationToken, Task<int>>) PrepareCertificate(JsonObject body)
    {
        if (body.ContainsKey("serviceGroupID"))
        {
            throw new SmpBadRequestException("The certificate is changed in all service groups; the field 'serviceGroupID' is not supported");
        }

        var oldCertificate = SmpRestIo.GetString(body, "oldCertificate") ?? throw new SmpBadRequestException("Field 'oldCertificate' is required");
        if (GetCertificateError(oldCertificate) is { } oldError)
        {
            throw new SmpBadRequestException("The old certificate is invalid: " + oldError);
        }

        var newCertificate = SmpRestIo.GetString(body, "newCertificate") ?? throw new SmpBadRequestException("Field 'newCertificate' is required");
        if (GetCertificateError(newCertificate) is { } newError)
        {
            throw new SmpBadRequestException("The new certificate is invalid: " + newError);
        }

        if (SmpCertificateHelper.GetNormalizedCertificate(oldCertificate) == SmpCertificateHelper.GetNormalizedCertificate(newCertificate))
        {
            throw new SmpBadRequestException("The new certificate is identical to the old certificate");
        }

        return (SmpClusterLock.EndpointCertificateBulkChange, "endpoint certificate",
            ct => serviceInformation.UpdateAllEndpointCertificatesAsync(oldCertificate, newCertificate, ct));
    }

    /// <summary>Checked before the answer: a failure in the background would only be in the log.</summary>
    private static void CheckNewUrl(string url)
    {
        if (url.Length > ServiceInformationManager.EndpointReferenceMaxLength)
        {
            throw new SmpBadRequestException($"The new URL may have at most {ServiceInformationManager.EndpointReferenceMaxLength} characters");
        }

        if (!SmpXmlText.IsValid(url))
        {
            throw new SmpBadRequestException("The new URL has a character that XML can not hold");
        }
    }

    /// <summary>Whether the text is an absolute http or https URL.</summary>
    public static bool IsValidUrl(string? url)
        => Uri.TryCreate(url, UriKind.Absolute, out var uri) && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps) && uri.Host.Length > 0;

    /// <summary>Why the text is no X.509 certificate (PEM or base64 DER), or <c>null</c> when it is one.</summary>
    public static string? GetCertificateError(string certificate)
    {
        byte[] der;
        try
        {
            der = Convert.FromBase64String(SmpCertificateHelper.GetNormalizedCertificate(certificate));
        }
        catch (FormatException)
        {
            return "not base64 encoded";
        }

        try
        {
            using var x509 = X509CertificateLoader.LoadCertificate(der);

            // the loader takes PEM too, but the receivers of the metadata decode it once and expect DER
            return x509.RawData.AsSpan().SequenceEqual(der) ? null : "not the base64 of a DER certificate";
        }
        catch (CryptographicException ex)
        {
            return ex.Message;
        }
    }

    private static DateTimeOffset? ParseDate(JsonObject body, SmpTimeZone timeZone, string field)
    {
        // null or an empty string removes the date (as phoss-SMP); any other value must be a date
        var node = body[field];
        if (node is null || (node is JsonValue empty && empty.TryGetValue<string>(out var emptyText) && string.IsNullOrWhiteSpace(emptyText)))
        {
            return null;
        }

        var text = SmpRestIo.GetString(body, field) ?? node.ToJsonString();

        return DateOnly.TryParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)
            ? timeZone.StartOf(date)
            : throw new SmpBadRequestException($"Field '{field}' must be a date in the format yyyy-MM-dd but is '{text}'");
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "[REST API] Started the bulk change of the {Description} in the background")]
    private partial void LogStarted(string description);

    [LoggerMessage(Level = LogLevel.Information, Message = "[REST API] The bulk change of the {Description} changed {Count} endpoint(s)")]
    private partial void LogFinished(string description, int count);

    [LoggerMessage(Level = LogLevel.Error, Message = "[REST API] The bulk change of the {Description} failed")]
    private partial void LogFailed(Exception exception, string description);
}
