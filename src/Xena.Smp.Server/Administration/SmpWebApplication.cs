// Xena.Smp - .NET port of phoss-SMP (https://github.com/phax/phoss-smp). Copyright 2026-2027 Jakub Vrbata.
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
/// The web application of the administration: the build makes it of <c>ClientApp</c> into
/// <c>wwwroot/admin</c>, at <c>/admin/</c>. Not on a read-only node.
/// </summary>
public static class SmpWebApplication
{
    /// <summary>Where it is; never a service group.</summary>
    public const string PathPrefix = "/admin";

    /// <summary>Serves the web application; any other request goes on to the next middleware.</summary>
    public static IApplicationBuilder UseSmpWebApplication(this IApplicationBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);
        var options = app.ApplicationServices.GetRequiredService<IOptions<SmpServerOptions>>().Value;
        if (options.ReadOnly)
        {
            return app;
        }

        var files = app.ApplicationServices.GetRequiredService<IWebHostEnvironment>().WebRootFileProvider;
        return app.UseWhen(c => c.Request.Path.StartsWithSegments(PathPrefix, StringComparison.Ordinal), branch =>
        {
            branch.Use(async (context, next) =>
            {
                var path = context.Request.Path;
                SmpTelemetry.SetRoute(context, PathPrefix);
                if (!HttpMethods.IsGet(context.Request.Method) && !HttpMethods.IsHead(context.Request.Method))
                {
                    context.Response.StatusCode = StatusCodes.Status405MethodNotAllowed;
                    context.Response.Headers.Allow = "GET, HEAD";
                    return;
                }

                if (path == PathPrefix)
                {
                    // relative, as a reverse proxy may add a path before it
                    context.Response.StatusCode = StatusCodes.Status302Found;
                    context.Response.Headers.Location = PathPrefix[1..] + "/";
                    return;
                }

                SmpContentSecurity.SetHeaders(context, options);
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
                    files.GetFileInfo(PathPrefix + "/index.html").Exists ? "Not found" : "The server was built without the web application (SkipWebApplication)",
                    context.RequestAborted);
            });
        });
    }
}
