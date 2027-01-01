// Xena.Smp - .NET port of phoss-SMP (https://github.com/phax/phoss-smp). Copyright 2026-2027 Jakub Vrbata.
// Licensed under the Apache License, Version 2.0 (see LICENSE).

using System.Diagnostics;
using System.Diagnostics.Metrics;
using System.Globalization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Options;
using Xena.Smp.Server.Caching;

namespace Xena.Smp.Server.Telemetry;

/// <summary>
/// Completes the telemetry of ASP.NET Core for the REST API, which is answered by middleware and not by endpoints of the
/// routing: the route in the metrics and in the span, and the number of requests. The first middleware of the SMP.
/// </summary>
public sealed class SmpTelemetryMiddleware
{
    private static readonly HashSet<string> KnownMethods = new(StringComparer.Ordinal)
    {
        "CONNECT", "DELETE", "GET", "HEAD", "OPTIONS", "PATCH", "POST", "PUT", "TRACE",
    };

    private readonly RequestDelegate _next;

    /// <summary>Creates the middleware.</summary>
    public SmpTelemetryMiddleware(RequestDelegate next, IMeterFactory meters, SmpGarnetConnection garnet, IOptions<SmpServerOptions> options)
    {
        ArgumentNullException.ThrowIfNull(meters);
        ArgumentNullException.ThrowIfNull(garnet);
        ArgumentNullException.ThrowIfNull(options);
        _next = next;
        if (garnet.IsConfigured && options.Value.Cache.Enabled)
        {
            meters.Create(SmpTelemetry.SourceName).CreateObservableGauge(
                SmpTelemetry.GarnetConnected, () => garnet.IsConnected ? 1 : 0, null, "Whether Garnet is reachable");
        }
    }

    /// <summary>Answers the request and records it.</summary>
    public async Task InvokeAsync(HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        try
        {
            await _next(context);
        }
        catch (Exception ex)
        {
            var (status, errorType) = GetOutcome(ex, context.Response.HasStarted ? context.Response.StatusCode : null, context.RequestAborted.IsCancellationRequested);
            if (!context.Response.HasStarted)
            {
                context.Response.StatusCode = status;
            }

            Record(context, errorType);
            throw;
        }

        Record(context, null);
    }

    /// <summary>
    /// The status and the error of a request that failed with an exception, as Kestrel answers it and ASP.NET Core
    /// records it in the duration: a client that has gone is no error of the server.
    /// </summary>
    public static (int Status, string? ErrorType) GetOutcome(Exception exception, int? sentStatus, bool aborted)
    {
        ArgumentNullException.ThrowIfNull(exception);
        if (aborted && (exception is OperationCanceledException or IOException))
        {
            return (sentStatus ?? StatusCodes.Status499ClientClosedRequest, null);
        }

        var status = exception is BadHttpRequestException badRequest ? badRequest.StatusCode : StatusCodes.Status500InternalServerError;
        return (sentStatus ?? status, exception.GetType().FullName);
    }

    private static void Record(HttpContext context, string? exceptionType)
    {
        var status = context.Response.StatusCode;
        var routed = (context.GetEndpoint() as RouteEndpoint)?.RoutePattern.RawText;
        var route = routed ?? SmpTelemetry.GetRoute(context);
        var metricRoute = status == StatusCodes.Status404NotFound && routed is null ? SmpTelemetry.RouteNotFound : route;
        var method = KnownMethods.Contains(context.Request.Method) ? context.Request.Method : "_OTHER";

        // the duration is recorded by ASP.NET Core, which adds the route of an endpoint and the type of the error itself
        if (routed is null && context.Features.Get<IHttpMetricsTagsFeature>() is { } metrics)
        {
            metrics.Tags.Add(new(SmpTelemetry.RouteTag, metricRoute));
        }

        var tags = new TagList
        {
            { SmpTelemetry.MethodTag, method },
            { SmpTelemetry.RouteTag, metricRoute },
            { SmpTelemetry.StatusCodeTag, status },
        };
        if (exceptionType is not null)
        {
            tags.Add(SmpTelemetry.ErrorTypeTag, exceptionType);
        }
        else if (status >= StatusCodes.Status500InternalServerError)
        {
            tags.Add(SmpTelemetry.ErrorTypeTag, status.ToString(CultureInfo.InvariantCulture));
        }

        SmpTelemetry.Requests.Add(1, tags);

        if (context.Features.Get<IHttpActivityFeature>()?.Activity is { IsAllDataRequested: true } activity)
        {
            activity.DisplayName = method + " " + route;
            activity.SetTag(SmpTelemetry.RouteTag, route);
        }
    }
}
