// Xena.Smp - .NET port of phoss-SMP (https://github.com/phax/phoss-smp). Copyright 2026-2027 Jakub Vrbata.
// Licensed under the Apache License, Version 2.0 (see LICENSE).

using System.Diagnostics;
using System.Diagnostics.Metrics;
using Microsoft.AspNetCore.Http;

namespace Xena.Smp.Server.Telemetry;

/// <summary>
/// The names of the telemetry and what the SMP records itself. The HTTP metrics have the names, attributes and buckets
/// of the fork of phoss-SMP (<c>OTelHttpMetrics</c>), so that its dashboards go on working.
/// </summary>
public static class SmpTelemetry
{
    /// <summary>The name of the activity source and of the meter of the SMP.</summary>
    public const string SourceName = "Xena.Smp";

    /// <summary>The duration of the requests in seconds, recorded by ASP.NET Core.</summary>
    public const string RequestDuration = "http.server.request.duration";

    /// <summary>The number of requests; not a metric of ASP.NET Core.</summary>
    public const string RequestCount = "http.server.request.count";

    /// <summary>The number of requests being answered, recorded by ASP.NET Core.</summary>
    public const string ActiveRequests = "http.server.active_requests";

    /// <summary>The number of changes that dropped cached data.</summary>
    public const string CacheInvalidations = "smp.cache.invalidations";

    /// <summary>Whether Garnet is reachable (1) or not (0); only when it is configured.</summary>
    public const string GarnetConnected = "smp.cache.garnet.connected";

    /// <summary>The attribute of the request method.</summary>
    public const string MethodTag = "http.request.method";

    /// <summary>The attribute of the route.</summary>
    public const string RouteTag = "http.route";

    /// <summary>The attribute of the status code.</summary>
    public const string StatusCodeTag = "http.response.status_code";

    /// <summary>The attribute of the error: the type of the exception, or the status code from 500 on.</summary>
    public const string ErrorTypeTag = "error.type";

    /// <summary>The attribute of the server that is called.</summary>
    public const string ServerAddressTag = "server.address";

    /// <summary>The route of a path that is none of the application.</summary>
    public const string RouteOther = "other";

    /// <summary>The route of every request answered with 404, in the metrics.</summary>
    public const string RouteNotFound = "not-found";

    private static readonly object RouteKey = new();
    private static readonly Meter Meter = new(SourceName);

    /// <summary>The buckets of the duration, those recommended by the semantic conventions.</summary>
    public static IReadOnlyList<double> DurationBuckets { get; } = [0.005, 0.01, 0.025, 0.05, 0.075, 0.1, 0.25, 0.5, 0.75, 1, 2.5, 5, 7.5, 10];

    internal static ActivitySource Source { get; } = new(SourceName);

    internal static Counter<long> Requests { get; } = Meter.CreateCounter<long>(RequestCount, "{request}", "Number of HTTP requests");

    internal static Counter<long> Invalidations { get; } = Meter.CreateCounter<long>(CacheInvalidations, "{invalidation}", "Number of changes that dropped cached data");

    /// <summary>
    /// Names the route of the request: a template like <c>/{ServiceGroupId}</c>, never the path. Identifiers in it would
    /// make an endless number of time series.
    /// </summary>
    public static void SetRoute(HttpContext context, string template)
    {
        ArgumentNullException.ThrowIfNull(context);
        context.Items[RouteKey] = template;
    }

    /// <summary>The route set by <see cref="SetRoute"/>, or <see cref="RouteOther"/>.</summary>
    public static string GetRoute(HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return context.Items.TryGetValue(RouteKey, out var route) ? (string)route! : RouteOther;
    }

    /// <summary>Runs the work in a span of its own, which has the status of an error when the work fails.</summary>
    internal static async Task<T> TraceAsync<T>(string name, Func<Task<T>> work, ActivityKind kind = ActivityKind.Internal, string? server = null)
    {
        using var activity = Source.StartActivity(name, kind);
        if (server is not null)
        {
            activity?.SetTag(ServerAddressTag, server);
        }

        try
        {
            return await work();
        }
        catch (Exception ex)
        {
            activity?.SetStatus(ActivityStatusCode.Error, ex.GetType().Name);
            activity?.SetTag(ErrorTypeTag, ex.GetType().FullName);
            throw;
        }
    }
}
