// Xena.Smp - .NET port of phoss-SMP (https://github.com/phax/phoss-smp). Copyright 2026-2027 Jakub Vrbata.
// Licensed under the Apache License, Version 2.0 (see LICENSE).

using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Scalar.AspNetCore;
using Xena.Smp.Server.Administration;
using Xena.Smp.Server.Telemetry;

namespace Xena.Smp.Server.Rest;

/// <summary>The public description of the REST API: the OpenAPI document at <c>/openapi/v1.json</c> and the page of Scalar that shows it at <c>/scalar/</c>.</summary>
public static class SmpApiReference
{
    /// <summary>Where the OpenAPI document is.</summary>
    public const string DocumentPath = "/openapi/v1.json";

    /// <summary>Where the page is.</summary>
    public const string PagePath = "/scalar";

    private const string ServerPlaceholder = "https://server.invalid";

    /// <summary>Answers the document and the page; any other request goes on to the next middleware.</summary>
    public static IApplicationBuilder UseSmpApiReference(this IApplicationBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);
        var options = app.ApplicationServices.GetRequiredService<IOptions<SmpServerOptions>>().Value;
        var document = new Lazy<string>(() => Encoding.UTF8.GetString(SmpRestIo.ToBytes(SmpOpenApiDocument.Create(options, ServerPlaceholder))));
        app.UseWhen(c => IsRead(c) && c.Request.Path == DocumentPath, branch => branch.Run(async context =>
        {
            SmpTelemetry.SetRoute(context, DocumentPath);
            var url = JsonEncodedText.Encode(new SmpPublicUrl(context.Request, options).BaseUrl).ToString();
            var bytes = Encoding.UTF8.GetBytes(document.Value.Replace(ServerPlaceholder, url, StringComparison.Ordinal));
            var response = context.Response;
            response.ContentType = SmpRestIo.JsonContentType;
            response.ContentLength = bytes.Length;
            response.Headers.CacheControl = "no-cache";

            // nothing of it is secret: the tools of other sites may read it
            response.Headers.AccessControlAllowOrigin = "*";
            if (HttpMethods.IsGet(context.Request.Method))
            {
                await response.Body.WriteAsync(bytes, context.RequestAborted);
            }
        }));
        return app.UseWhen(c => IsRead(c) && c.Request.Path.StartsWithSegments(PagePath, StringComparison.Ordinal), branch =>
        {
            branch.Use(async (context, next) =>
            {
                SmpTelemetry.SetRoute(context, PagePath);
                var nonce = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(16));
                context.Items[PagePath] = nonce;
                var headers = context.Response.Headers;
                headers.XContentTypeOptions = "nosniff";
                headers["Referrer-Policy"] = "same-origin";

                // the page makes its styles itself, and calls nothing but this server
                headers.ContentSecurityPolicy = $"default-src 'none'; script-src 'self' 'nonce-{nonce}'; style-src 'self' 'unsafe-inline'; img-src 'self' data:; font-src 'self' data:; connect-src 'self'; base-uri 'none'; form-action 'none'; frame-ancestors 'none'";

                // Scalar knows GET alone: HEAD is the same without the body
                var request = context.Request;
                if (!HttpMethods.IsHead(request.Method))
                {
                    await next(context);
                    return;
                }

                var body = context.Response.Body;
                request.Method = HttpMethods.Get;
                context.Response.Body = Stream.Null;
                try
                {
                    await next(context);
                }
                finally
                {
                    request.Method = HttpMethods.Head;
                    context.Response.Body = body;
                }
            });
            branch.UseRouting();
            branch.UseEndpoints(e => e.MapScalarApiReference(PagePath, (scalar, context) =>
            {
                scalar.Title = options.Appearance.ApplicationName + " REST API";
                scalar.Favicon = ".." + SmpPublicPage.IconPath;
                scalar.OpenApiRoutePattern = DocumentPath;
                scalar.Nonce = (string)context.Items[PagePath]!;
                scalar.Theme = ScalarTheme.Default;
                scalar.SchemaPropertyOrder = PropertyOrder.Preserve;
                scalar.OrderRequiredPropertiesFirst = false;

                // nothing of it goes to others
                scalar.Telemetry = false;
                scalar.ProxyUrl = null;
                scalar.Agent = new ScalarAgentOptions { Disabled = true };
                scalar.Mcp = new ScalarMcpOptions { Disabled = true };
                scalar.HideOpenInAiLinks = true;
                scalar.HideClientButton = true;
                scalar.ShowDeveloperTools = DeveloperToolsVisibility.Never;
            }));
        });
    }

    private static bool IsRead(HttpContext context) => HttpMethods.IsGet(context.Request.Method) || HttpMethods.IsHead(context.Request.Method);
}
