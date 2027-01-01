// Xena.Smp - .NET port of phoss-SMP (https://github.com/phax/phoss-smp). Copyright 2026-2027 Jakub Vrbata.
// Licensed under the Apache License, Version 2.0 (see LICENSE).

using System.Text;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.StaticFiles;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Xena.Smp.Publishing;
using Xena.Smp.Server.Rest;
using Xena.Smp.Server.Telemetry;

namespace Xena.Smp.Server.Administration;

/// <summary>The page for everybody at <c>/public/</c>, where the start of the site leads: what this server is. It does not lead to the administration. Every node has it.</summary>
public static class SmpPublicPage
{
    /// <summary>Where it is; never a service group.</summary>
    public const string PathPrefix = "/public";

    /// <summary>Where the logo is, when it is a file.</summary>
    public const string LogoPath = PathPrefix + "/logo";

    /// <summary>Where the icon is.</summary>
    public const string IconPath = PathPrefix + "/favicon.svg";

    private const string SourceUrl = "https://github.com/vrbyjimmy/Xena.Smp";

    private const string Style = """
        :root { color-scheme: light dark; --text: #1d2b36; --back: #fff; --soft: #f2f6f9; --line: #cfdbe3; --main: #004389; --on-main: #fff; --link: #004389; --warn: #ffe9b8; }
        @media (prefers-color-scheme: dark) { :root { --text: #e4ebf0; --back: #12191f; --soft: #1b252d; --line: #35444f; --link: #7cc7ff; --warn: #5a4300; } }
        * { box-sizing: border-box; }
        body { margin: 0; font-family: Roboto, "Segoe UI", system-ui, sans-serif; line-height: 1.5; color: var(--text); background: var(--back); display: flex; flex-direction: column; min-height: 100vh; }
        header { background: var(--main); color: var(--on-main); padding: 0.75rem 1rem; display: flex; align-items: center; gap: 1rem; flex-wrap: wrap; }
        header strong { font-size: 1.25rem; }
        header img { height: 3rem; max-width: 60vw; object-fit: contain; padding: 0.375rem 0.625rem; background: #fff; border-radius: 0.375rem; }
        .test { background: var(--warn); padding: 0.5rem 1rem; text-align: center; font-weight: 700; }
        main { flex: 1; width: 100%; max-width: 60rem; margin: 0 auto; padding: 1rem; overflow-wrap: anywhere; }
        h1 { font-size: 1.5rem; color: var(--link); }
        a { color: var(--link); }
        footer { background: var(--soft); border-top: 0.0625rem solid var(--line); padding: 0.75rem 1rem; font-size: 0.875rem; text-align: center; }
        footer p { margin: 0.25rem 0; }
        """;

    /// <summary>Answers the start of the site, the page, its style sheet and the logo; any other request goes on to the next middleware.</summary>
    public static IApplicationBuilder UseSmpPublicPage(this IApplicationBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);
        var options = app.ApplicationServices.GetRequiredService<IOptions<SmpServerOptions>>().Value;
        return app.UseWhen(c => c.Request.Path == "/" || c.Request.Path.StartsWithSegments(PathPrefix, StringComparison.Ordinal), branch => branch.Run(async context =>
        {
            var path = context.Request.Path.Value;
            SmpTelemetry.SetRoute(context, path == "/" ? "/" : PathPrefix);
            var response = context.Response;
            if (!HttpMethods.IsGet(context.Request.Method) && !HttpMethods.IsHead(context.Request.Method))
            {
                response.StatusCode = StatusCodes.Status405MethodNotAllowed;
                response.Headers.Allow = "GET, HEAD";
                return;
            }

            SmpContentSecurity.SetHeaders(context, options);
            switch (path)
            {
                case "/" or PathPrefix:
                    // relative, as a reverse proxy may add a path before it
                    response.StatusCode = StatusCodes.Status302Found;
                    response.Headers.Location = PathPrefix[1..] + "/";
                    return;
                case PathPrefix + "/":
                    await WriteAsync(context, "text/html; charset=utf-8", GetHtml(options));
                    return;
                case PathPrefix + "/style.css":
                    await WriteAsync(context, "text/css; charset=utf-8", Style);
                    return;
                case IconPath:
                    await WriteAsync(context, "image/svg+xml", Icon.Value);
                    return;
                case LogoPath when GetLogoType(options) is { } type && File.Exists(options.Appearance.LogoPath):
                    response.ContentType = type;
                    response.Headers.CacheControl = "no-cache";

                    // an SVG that is opened as a page must not run anything
                    response.Headers.ContentSecurityPolicy = "default-src 'none'; style-src 'unsafe-inline'; sandbox";
                    response.ContentLength = new FileInfo(options.Appearance.LogoPath).Length;
                    if (HttpMethods.IsGet(context.Request.Method))
                    {
                        await response.SendFileAsync(Path.GetFullPath(options.Appearance.LogoPath), context.RequestAborted);
                    }

                    return;
                default:
                    response.StatusCode = StatusCodes.Status404NotFound;
                    await WriteAsync(context, "text/plain; charset=utf-8", "Not found");
                    return;
            }
        }));
    }

    private static readonly Lazy<string> Icon = new(() =>
    {
        using var reader = new StreamReader(typeof(SmpPublicPage).Assembly.GetManifestResourceStream("Xena.Smp.favicon.svg")!);
        return reader.ReadToEnd();
    });

    /// <summary>The URL of the logo for a page below the start of the site (<c>/admin/</c>, <c>/public/</c>), or <c>null</c>.</summary>
    public static string? GetLogo(SmpServerOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        return GetLogoType(options) is not null ? ".." + LogoPath : string.IsNullOrWhiteSpace(options.Appearance.LogoUrl) ? null : options.Appearance.LogoUrl;
    }

    private static string? GetLogoType(SmpServerOptions options)
        => !string.IsNullOrWhiteSpace(options.Appearance.LogoPath) && new FileExtensionContentTypeProvider().TryGetContentType(options.Appearance.LogoPath, out var type)
            && type.StartsWith("image/", StringComparison.Ordinal) ? type : null;

    private static async Task WriteAsync(HttpContext context, string type, string text)
    {
        var bytes = Encoding.UTF8.GetBytes(text);
        context.Response.ContentType = type;
        context.Response.ContentLength = bytes.Length;
        context.Response.Headers.CacheControl = "no-cache";
        if (HttpMethods.IsGet(context.Request.Method))
        {
            await context.Response.Body.WriteAsync(bytes, context.RequestAborted);
        }
    }

    private static string GetHtml(SmpServerOptions options)
    {
        var a = options.Appearance;
        var api = options.GetRestType() switch
        {
            SmpRestType.Peppol => "Peppol SMP 1",
            SmpRestType.Bdxr1 => "OASIS BDXR SMP 1",
            _ => "OASIS BDXR SMP 2",
        };
        var html = new StringBuilder();
        html.Append("<!doctype html>\n<html lang=\"en\">\n<head>\n<meta charset=\"utf-8\" />\n<meta name=\"viewport\" content=\"width=device-width, initial-scale=1\" />\n<meta name=\"color-scheme\" content=\"light dark\" />\n")
            .Append("<title>").Append(E(a.ApplicationName)).Append("</title>\n<link rel=\"icon\" type=\"image/svg+xml\" href=\"favicon.svg\" />\n<link rel=\"stylesheet\" href=\"style.css\" />\n</head>\n<body>\n<header>");
        if (GetLogo(options) is { } logo)
        {
            html.Append("<img src=\"").Append(E(logo)).Append("\" alt=\"\" />");
        }

        html.Append("<strong>").Append(E(a.ApplicationName)).Append("</strong></header>\n");
        if (a.TestVersion)
        {
            html.Append("<div class=\"test\">This is a test system.</div>\n");
        }

        html.Append("<main>\n<h1>Service Metadata Publisher</h1>\n<p>This server is a <strong>Service Metadata Publisher (SMP)</strong>. It publishes what its participants can receive in the electronic exchange of documents: the types of the documents, and for each of them the address and the certificate of the Access Point that takes it.</p>\n<p>Before an Access Point sends a document, it asks here with the identifier of the recipient, by the <strong>")
            .Append(E(api)).Append(" REST API</strong>. The answers are signed XML documents. No login is needed for it.</p>\n");
        html.Append("<p><a href=\"..").Append(SmpApiReference.PagePath).Append("/\">The reference of the REST API</a> describes all its calls, in XML and JSON (<a href=\"..").Append(SmpApiReference.DocumentPath).Append("\">OpenAPI document</a>).</p>\n");

        if (a.ShowSource)
        {
            html.Append("<p>The software is open source, free to use and to review. <a href=\"").Append(SourceUrl).Append("\" target=\"_blank\" rel=\"noopener noreferrer\">The source code is on GitHub</a>.</p>\n");
        }

        html.Append("</main>\n");
        var footer = new StringBuilder();
        if (a.ShowApplicationName)
        {
            footer.Append("<p>").Append(E($"{a.ApplicationName} {SmpBuild.Text} with the {api} API")).Append("</p>\n");
        }

        if (a.ShowAuthor)
        {
            footer.Append("<p>Created by Jakub Vrbata, a port of phoss SMP by Philip Helger</p>\n");
        }

        if (!string.IsNullOrWhiteSpace(a.ImprintText))
        {
            footer.Append("<p>Imprint: ");
            footer.Append(string.IsNullOrWhiteSpace(a.ImprintUrl)
                ? E(a.ImprintText)
                : $"<a href=\"{E(a.ImprintUrl)}\"{(a.ImprintInNewTab ? " target=\"_blank\" rel=\"noopener noreferrer\"" : string.Empty)}>{E(a.ImprintText)}</a>");
            footer.Append("</p>\n");
        }

        if (footer.Length > 0)
        {
            html.Append("<footer>\n").Append(footer).Append("</footer>\n");
        }

        return html.Append("</body>\n</html>\n").ToString();
    }

    private static string E(string text) => HtmlEncoder.Default.Encode(text);
}
