// Xena.Smp - .NET port of phoss-SMP (https://github.com/phax/phoss-smp). Copyright 2026 Jakub Vrbata.
// Licensed under the Apache License, Version 2.0 (see LICENSE).

using System.Net;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Options;
using Microsoft.Net.Http.Headers;
using Xena.Smp.Server.Rest;

namespace Xena.Smp.Server;

/// <summary>
/// Refuses every request that did not come by HTTPS, as the Peppol SMP specification 1.4 requires (which also advises
/// against redirects); only the probes <c>/ping</c> and <c>/smp-ready</c> answer by HTTP too. HTTPS may end at a proxy
/// that is trusted (this machine or <see cref="SmpServerOptions.TrustedProxies"/>) and says so by
/// <c>X-Forwarded-Proto</c> or <c>Forwarded</c>.
/// </summary>
public sealed class SmpHttpsMiddleware(RequestDelegate next, IOptions<SmpServerOptions> options)
{
    private readonly IReadOnlyList<IPNetwork> _trustedProxies = options.Value.GetTrustedProxies();

    /// <summary>Checks the request.</summary>
    public async Task InvokeAsync(HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var request = context.Request;
        if (IsTrustedProxy(context.Connection.RemoteIpAddress) && SmpPublicUrl.IsForwardedHttps(request) is { } forwardedHttps)
        {
            // also when the proxy itself connects by HTTPS: what counts is how the client connected
            request.Scheme = forwardedHttps ? "https" : "http";
        }

        if (request.IsHttps)
        {
            // browsers never use HTTP again for a year; set at the end, as an error clears the headers
            context.Response.OnStarting(() =>
            {
                context.Response.Headers.StrictTransportSecurity = "max-age=31536000";
                return Task.CompletedTask;
            });
        }
        else if (request.Path.Value?.TrimEnd('/') is not ("/ping" or "/smp-ready"))
        {
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            context.Response.ContentType = "text/plain; charset=utf-8";
            context.Response.Headers[HeaderNames.CacheControl] = "no-store";
            await context.Response.WriteAsync("HTTPS is required", context.RequestAborted);
            return;
        }

        await next(context);
    }

    private bool IsTrustedProxy(IPAddress? address)
    {
        // no address: a socket of this machine
        if (address is null || IPAddress.IsLoopback(address))
        {
            return true;
        }

        address = address.IsIPv4MappedToIPv6 ? address.MapToIPv4() : address;
        return _trustedProxies.Any(n => n.Contains(address));
    }
}
