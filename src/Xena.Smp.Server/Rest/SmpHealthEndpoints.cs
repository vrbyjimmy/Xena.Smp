// Xena.Smp - .NET port of phoss-SMP (https://github.com/phax/phoss-smp).
// Copyright (C) 2014-2026 Philip Helger and contributors; .NET port Copyright 2026-2027 Jakub Vrbata.
// This Source Code Form is subject to the terms of the Mozilla Public License, v. 2.0. If a copy of the MPL
// was not distributed with this file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Xena.Smp.Data;
using Xena.Smp.Data.Managers;
using Xena.Smp.Domain;
using Xena.Smp.Exchange;
using Xena.Smp.Publishing;
using Xena.Smp.Server.Caching;

namespace Xena.Smp.Server.Rest;

/// <summary>
/// The status (<c>/smp-status/</c>, <c>SMPStatusProvider</c> of phoss-SMP) and the readiness (<c>/smp-ready</c>,
/// <c>SMPReadyProvider</c>) of a node.
/// </summary>
public sealed partial class SmpHealthEndpoints(
    IDbContextFactory<SmpDbContext> contextFactory,
    SmpPublicDataCache cache,
    SmlInfoManager smlInfos,
    SmpSigningKey signingKey,
    SmpGarnetConnection garnet,
    TimeProvider time,
    IHostEnvironment environment,
    IOptions<SmpServerOptions> options,
    ILogger<SmpHealthEndpoints> logger)
{
    private readonly SmpServerOptions _options = options.Value;
    private readonly DateTimeOffset _started = time.GetUtcNow();

    /// <summary>
    /// The status as JSON: versions, the configuration, the settings and the signing certificate. When
    /// <see cref="SmpServerOptions.StatusEnabled"/> is off only <c>{"status.enabled":false}</c>.
    /// </summary>
    public async Task<JsonObject> GetStatusAsync(CancellationToken cancellationToken)
    {
        if (!_options.StatusEnabled)
        {
            return new JsonObject { ["status.enabled"] = false };
        }

        var now = time.GetUtcNow();
        var settings = await cache.GetSettingsAsync(cancellationToken);
        var status = new JsonObject
        {
            ["startup.datetime"] = SmpExchangeXml.FormatDateTime(_started),
            ["status.datetime"] = SmpExchangeXml.FormatDateTime(now),
            ["status.datetime.utc"] = SmpExchangeXml.FormatDateTime(now.ToUniversalTime()),
            ["version.smp"] = SmpExchangeApi.SmpVersion,
            ["version.dotnet"] = Environment.Version.ToString(),
            ["global.production"] = environment.IsProduction(),
            ["smp.application"] = _options.Appearance.ApplicationName,
            ["smp.backend"] = "postgresql",
            ["smp.mode"] = _options.Appearance.TestVersion ? "test" : "production",
            ["smp.resttype"] = _options.GetRestType().GetId(),
            ["smp.identifiertype"] = _options.IdentifierType,
            ["smp.id"] = _options.Sml.SmpId,
            ["smp.read-only"] = _options.ReadOnly,
            ["smp.writable-rest-api.enabled"] = !_options.ReadOnly && !settings.RestWritableApiDisabled,
            ["smp.rest-remote-query-api.enabled"] = _options.Rest.RemoteQueryEnabled,
            ["smp.publicurl"] = _options.PublicUrl,
            ["smp.forceroot"] = _options.ForceRoot,
            ["smp.publicurl.mode"] = _options.PublicUrlMode,
            ["smp.rest.log-exceptions"] = _options.Rest.LogExceptions,
            ["smp.rest.payload-on-error"] = _options.Rest.PayloadOnError,
            ["smp.rest.basic-auth.enabled"] = _options.Rest.BasicAuthEnabled,
            ["smp.totp.enabled"] = _options.Administration.TwoFactorEnabled,
            ["smp.cache.enabled"] = _options.Cache.Enabled,
            ["smp.cache.garnet.configured"] = garnet.IsConfigured,
            ["smp.sml.enabled"] = settings.SmlEnabled,
            ["smp.sml.needed"] = settings.SmlRequired,
            ["smp.pd.enabled"] = settings.DirectoryIntegrationEnabled,
            ["smp.pd.needed"] = settings.DirectoryIntegrationRequired,
            ["smp.pd.auto-update"] = settings.DirectoryIntegrationAutoUpdate,
            ["smp.pd.hostname"] = settings.DirectoryHostName,
        };
        if (settings.SmlEnabled && await smlInfos.GetAsync(settings.SmlInfoId, cancellationToken) is { } sml)
        {
            status["smp.sml.url"] = sml.ManagementServiceUrl;
            status["smp.sml.dnszone"] = sml.DnsZone;
        }

        status["smp.sml.connection-timeout-ms"] = (long)_options.Sml.ConnectTimeout.TotalMilliseconds;
        status["smp.sml.request-timeout-ms"] = (long)_options.Sml.RequestTimeout.TotalMilliseconds;
        var certificate = signingKey.Signer?.Certificate;
        status["smp.certificate.configuration-valid"] = certificate is not null;
        if (certificate is not null)
        {
            status["smp.certificate.issuer"] = certificate.Issuer;
            status["smp.certificate.subject"] = certificate.Subject;
            status["smp.certificate.expired"] = now > certificate.NotAfter;
            if (_options.StatusShowCertificateDates)
            {
                status["smp.certificate.notbefore"] = SmpExchangeXml.FormatDateTime(certificate.NotBefore.ToUniversalTime());
                status["smp.certificate.notafter"] = SmpExchangeXml.FormatDateTime(certificate.NotAfter.ToUniversalTime());
            }
        }

        var hasProxy = !string.IsNullOrWhiteSpace(_options.HttpProxy.Address);
        status["proxy.http.configured"] = hasProxy;
        status["proxy.https.configured"] = hasProxy;
        status["proxy.username.configured"] = hasProxy && !string.IsNullOrEmpty(_options.HttpProxy.UserName);
        var contentSecurity = _options.Administration.ContentSecurity;
        status["csp.enabled"] = contentSecurity.Enabled;
        status["csp.reporting.only"] = contentSecurity.ReportOnly;
        status["csp.reporting.enabled"] = contentSecurity.ReportingEnabled;

        return status;
    }

    /// <summary>
    /// Whether the node can answer: the database answers within <see cref="SmpServerOptions.ReadyTimeout"/>. Garnet is
    /// not needed: without it the node reads the database.
    /// </summary>
    public async Task<bool> IsReadyAsync(CancellationToken cancellationToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        if (_options.ReadyTimeout > TimeSpan.Zero)
        {
            timeout.CancelAfter(_options.ReadyTimeout);
        }

        try
        {
            await using var db = await contextFactory.CreateDbContextAsync(timeout.Token);
            return await db.Database.CanConnectAsync(timeout.Token)
                && !(await db.Database.GetPendingMigrationsAsync(timeout.Token)).Any();
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            LogNotReady("the check took longer than " + _options.ReadyTimeout);
            return false;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            LogNotReady(ex.Message);
            return false;
        }
    }

    /// <summary>Answers <c>/smp-status/</c>.</summary>
    public async Task WriteStatusAsync(HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        await SmpRestIo.WriteObjectAsync(context, "smpStatus", await GetStatusAsync(context.RequestAborted));
    }

    /// <summary>Answers <c>/smp-ready</c>: 200 <c>{"ready":true}</c> or 503 <c>{"ready":false}</c>.</summary>
    public async Task WriteReadyAsync(HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var ready = await IsReadyAsync(context.RequestAborted);
        await SmpRestIo.WriteObjectAsync(context, "smpReady", new JsonObject { ["ready"] = ready }, ready ? StatusCodes.Status200OK : StatusCodes.Status503ServiceUnavailable);
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "The SMP is not ready: {Reason}")]
    private partial void LogNotReady(string reason);
}
