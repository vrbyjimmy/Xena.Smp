// Xena.Smp - .NET port of phoss-SMP (https://github.com/phax/phoss-smp). Copyright 2026-2027 Jakub Vrbata.
// Licensed under the Apache License, Version 2.0 (see LICENSE).

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Xena.Smp.Server.Rest;
using Xena.Smp.Server.Telemetry;

namespace Xena.Smp.Server.Administration;

/// <summary>The Content Security Policy of the pages, and the reports of the browsers about it.</summary>
public static partial class SmpContentSecurity
{
    /// <summary>Where browsers send their reports; never a service group.</summary>
    public const string ReportPath = "/smp-cspreporting";

    private const int MaxReportSize = 16 * 1024;

    // everybody can send reports: no more than these get into the log
    private const int MaxReportsPerMinute = 20;

    /// <summary>Sets the headers that every page has.</summary>
    public static void SetHeaders(HttpContext context, SmpServerOptions options)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(options);
        var headers = context.Response.Headers;
        headers.XContentTypeOptions = "nosniff";
        headers["Referrer-Policy"] = "same-origin";
        var security = options.Administration.ContentSecurity;
        if (!security.Enabled)
        {
            headers.XFrameOptions = "DENY";
            return;
        }

        var policy = GetPolicy(options) + (security.ReportingEnabled ? "; report-uri " + context.Request.PathBase.ToUriComponent() + ReportPath : string.Empty);
        if (security.ReportOnly)
        {
            headers.ContentSecurityPolicyReportOnly = policy;
            headers.XFrameOptions = "DENY";
        }
        else
        {
            headers.ContentSecurityPolicy = policy;
        }
    }

    // everything comes from this server but the logo; the QR code of the two-factor login is drawn by the page itself
    private static string GetPolicy(SmpServerOptions options)
    {
        var logo = string.IsNullOrWhiteSpace(options.Appearance.LogoPath) && Uri.TryCreate(options.Appearance.LogoUrl, UriKind.Absolute, out var url) ? " " + url.GetLeftPart(UriPartial.Authority) : string.Empty;
        return $"default-src 'none'; script-src 'self'; style-src 'self'; img-src 'self' data:{logo}; font-src 'self'; connect-src 'self'; base-uri 'none'; form-action 'self'; frame-ancestors 'none'";
    }

    /// <summary>Takes the reports of the browsers into the log, when they are switched on.</summary>
    public static IApplicationBuilder UseSmpContentSecurityReports(this IApplicationBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);
        var security = app.ApplicationServices.GetRequiredService<IOptions<SmpServerOptions>>().Value.Administration.ContentSecurity;
        if (!security.Enabled || !security.ReportingEnabled)
        {
            return app;
        }

        var logger = app.ApplicationServices.GetRequiredService<ILoggerFactory>().CreateLogger(typeof(SmpContentSecurity).FullName!);
        var time = app.ApplicationServices.GetRequiredService<TimeProvider>();
        var gate = new Lock();
        var (minute, count) = (0L, 0);
        return app.UseWhen(c => c.Request.Path == ReportPath && HttpMethods.IsPost(c.Request.Method), branch => branch.Run(async context =>
        {
            SmpTelemetry.SetRoute(context, ReportPath);
            var buffer = new byte[MaxReportSize];
            var size = await context.Request.Body.ReadAtLeastAsync(buffer, buffer.Length, throwOnEndOfStream: false, context.RequestAborted);
            bool isLogged;
            lock (gate)
            {
                var now = time.GetUtcNow().ToUnixTimeSeconds() / 60;
                (minute, count) = now == minute ? (minute, count + 1) : (now, 1);
                isLogged = count <= MaxReportsPerMinute;
            }

            if (isLogged && size > 0)
            {
                LogReport(logger, SmpPublicApiMiddleware.LogEscape(System.Text.Encoding.UTF8.GetString(buffer, 0, size)));
            }

            context.Response.StatusCode = StatusCodes.Status204NoContent;
        }));
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "[CSP] A browser reports: {Report}")]
    private static partial void LogReport(ILogger logger, string report);
}
