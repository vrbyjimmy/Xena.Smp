// Xena.Smp - .NET port of phoss-SMP (https://github.com/phax/phoss-smp). Copyright 2026 Jakub Vrbata.
// Licensed under the Apache License, Version 2.0 (see LICENSE).

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.StaticFiles;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Xena.Smp.Server.Telemetry;

namespace Xena.Smp.Server.Administration;

/// <summary>
/// The web application of the administration: the files that <c>npm run build</c> of <c>src/Xena.Smp.Web</c> writes to
/// <c>wwwroot/admin</c>, at <c>/admin/</c>. The start of the site leads there. Not on a read-only node.
/// </summary>
public static class SmpWebApplication
{
    /// <summary>Where it is; never a service group.</summary>
    public const string PathPrefix = "/admin";

    // everything comes from this server; the QR code of the two-factor login is drawn by the page itself
    private const string ContentSecurityPolicy =
        "default-src 'none'; script-src 'self'; style-src 'self'; img-src 'self' data:; font-src 'self'; connect-src 'self'; base-uri 'none'; form-action 'self'; frame-ancestors 'none'";

    /// <summary>Serves the web application; any other request goes on to the next middleware.</summary>
    public static IApplicationBuilder UseSmpWebApplication(this IApplicationBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);
        if (app.ApplicationServices.GetRequiredService<IOptions<SmpServerOptions>>().Value.ReadOnly)
        {
            return app;
        }

        var files = app.ApplicationServices.GetRequiredService<IWebHostEnvironment>().WebRootFileProvider;
        return app.UseWhen(c => (c.Request.Path == "/" && (HttpMethods.IsGet(c.Request.Method) || HttpMethods.IsHead(c.Request.Method))) || c.Request.Path.StartsWithSegments(PathPrefix, StringComparison.Ordinal), branch =>
        {
            branch.Use(async (context, next) =>
            {
                var path = context.Request.Path;
                SmpTelemetry.SetRoute(context, path == "/" ? "/" : PathPrefix);
                if (!HttpMethods.IsGet(context.Request.Method) && !HttpMethods.IsHead(context.Request.Method))
                {
                    context.Response.StatusCode = StatusCodes.Status405MethodNotAllowed;
                    context.Response.Headers.Allow = "GET, HEAD";
                    return;
                }

                if (path == "/" || path == PathPrefix)
                {
                    // relative, as a reverse proxy may add a path before it
                    context.Response.StatusCode = StatusCodes.Status302Found;
                    context.Response.Headers.Location = PathPrefix[1..] + "/";
                    return;
                }

                var headers = context.Response.Headers;
                headers.XContentTypeOptions = "nosniff";
                headers.ContentSecurityPolicy = ContentSecurityPolicy;
                headers["Referrer-Policy"] = "same-origin";
                if (path == PathPrefix + "/")
                {
                    context.Request.Path = PathPrefix + "/index.html";
                }

                await next(context);
            });
            branch.UseStaticFiles(new StaticFileOptions
            {
                FileProvider = files,
                ContentTypeProvider = new FileExtensionContentTypeProvider(),
                OnPrepareResponse = c =>
                    // the names of the other files change with their content
                    c.Context.Response.Headers.CacheControl = c.Context.Request.Path.StartsWithSegments(PathPrefix + "/assets") ? "public, max-age=31536000, immutable" : "no-cache",
            });
            branch.Run(async context =>
            {
                context.Response.StatusCode = StatusCodes.Status404NotFound;
                context.Response.ContentType = "text/plain; charset=utf-8";
                context.Response.Headers.CacheControl = "no-store";
                await context.Response.WriteAsync(
                    files.GetFileInfo(PathPrefix + "/index.html").Exists ? "Not found" : "The web application is not built: run 'npm ci' and 'npm run build' in src/Xena.Smp.Web",
                    context.RequestAborted);
            });
        });
    }
}
