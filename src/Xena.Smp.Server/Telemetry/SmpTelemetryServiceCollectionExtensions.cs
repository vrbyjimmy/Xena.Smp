// Xena.Smp - .NET port of phoss-SMP (https://github.com/phax/phoss-smp). Copyright 2026-2027 Jakub Vrbata.
// Licensed under the Apache License, Version 2.0 (see LICENSE).

using System.Reflection;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using OpenTelemetry;
using OpenTelemetry.Exporter;
using OpenTelemetry.Logs;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;

namespace Xena.Smp.Server.Telemetry;

/// <summary>Sends traces, metrics and logs to an OpenTelemetry collector.</summary>
public static class SmpTelemetryServiceCollectionExtensions
{
    /// <summary>
    /// Adds OpenTelemetry when <c>Smp:OpenTelemetry:Enabled</c> is set. What is not set there comes from the standard
    /// <c>OTEL_*</c> variables, else from the defaults.
    /// </summary>
    public static IServiceCollection AddSmpTelemetry(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);
        var options = configuration.GetSection(SmpServerOptions.SectionName + ":OpenTelemetry").Get<SmpOpenTelemetryOptions>() ?? new();
        if (!options.Enabled)
        {
            return services;
        }

        services.AddOpenTelemetry()
            .ConfigureResource(resource => ConfigureResource(resource, options, Environment.MachineName, Environment.ProcessId))
            .WithTracing(tracing => tracing
                .AddSource(SmpTelemetry.SourceName)
                .AddAspNetCoreInstrumentation(o =>
                {
                    o.RecordException = true;
                    o.Filter = context => !IsProbe(context.Request.Path);
                })
                .AddProcessor(new SmpMigrationKeyRedactor())
                .AddNpgsql()
                .AddFusionCacheInstrumentation()
                .AddOtlpExporter(o => ConfigureExporter(o, options)))
            .WithMetrics(metrics => metrics
                .AddMeter("Microsoft.AspNetCore.Hosting", SmpTelemetry.SourceName)
                .AddRuntimeInstrumentation()
                .AddFusionCacheInstrumentation()
                .AddView(SmpTelemetry.RequestDuration, new ExplicitBucketHistogramConfiguration
                {
                    Boundaries = [.. SmpTelemetry.DurationBuckets],
                    TagKeys = [SmpTelemetry.MethodTag, SmpTelemetry.RouteTag, SmpTelemetry.StatusCodeTag, SmpTelemetry.ErrorTypeTag],
                })
                .AddView(SmpTelemetry.ActiveRequests, new MetricStreamConfiguration { TagKeys = [] })
                .AddOtlpExporter((o, reader) =>
                {
                    ConfigureExporter(o, options);
                    ConfigureInterval(reader.PeriodicExportingMetricReaderOptions, options);
                }))
            .WithLogging(
                logging => logging.AddOtlpExporter(o => ConfigureExporter(o, options)),
                o => o.IncludeFormattedMessage = true);
        return services;
    }

    /// <summary>
    /// The resource of the process. All nodes share the service name, so the instance must tell them apart: without it
    /// their counters are written into the same series and overwrite each other.
    /// </summary>
    public static void ConfigureResource(ResourceBuilder resource, SmpOpenTelemetryOptions options, string? hostName, int processId)
    {
        ArgumentNullException.ThrowIfNull(resource);
        ArgumentNullException.ThrowIfNull(options);
        var host = string.IsNullOrWhiteSpace(hostName) ? "unknown" : hostName.Trim().ToLowerInvariant();
        var version = typeof(SmpTelemetry).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion.Split('+')[0];
        resource.AddService(
                SmpOpenTelemetryOptions.DefaultServiceName,
                serviceVersion: version,
                autoGenerateServiceInstanceId: false,
                serviceInstanceId: FormattableString.Invariant($"{host}:{processId}"))
            .AddEnvironmentVariableDetector();
        if (!string.IsNullOrWhiteSpace(options.ServiceName))
        {
            resource.AddAttributes([new("service.name", options.ServiceName.Trim())]);
        }
    }

    private static bool IsProbe(PathString path) => path.Value?.TrimEnd('/') is "/ping" or "/smp-ready";

    /// <summary>Sets how often the metrics are sent; the options already have the value of a valid <c>OTEL_METRIC_EXPORT_INTERVAL</c>.</summary>
    public static void ConfigureInterval(PeriodicExportingMetricReaderOptions reader, SmpOpenTelemetryOptions options)
    {
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(options);
        reader.ExportIntervalMilliseconds = (int?)options.MetricsInterval?.TotalMilliseconds
            ?? reader.ExportIntervalMilliseconds
            ?? (int)SmpOpenTelemetryOptions.DefaultMetricsInterval.TotalMilliseconds;
    }

    /// <summary>Sets the address of the collector; the options already have the values of the <c>OTEL_*</c> variables.</summary>
    public static void ConfigureExporter(OtlpExporterOptions exporter, SmpOpenTelemetryOptions options)
    {
        ArgumentNullException.ThrowIfNull(exporter);
        ArgumentNullException.ThrowIfNull(options);
        if (!string.IsNullOrWhiteSpace(options.Endpoint) && Uri.TryCreate(options.Endpoint, UriKind.Absolute, out var endpoint))
        {
            // our address is one for gRPC, whatever OTEL_EXPORTER_OTLP_PROTOCOL says
            exporter.Protocol = OtlpExportProtocol.Grpc;
            exporter.Endpoint = endpoint;
        }
    }
}
