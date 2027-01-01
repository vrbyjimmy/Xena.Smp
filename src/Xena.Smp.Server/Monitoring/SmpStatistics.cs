// Xena.Smp - .NET port of phoss-SMP (https://github.com/phax/phoss-smp). Copyright 2026-2027 Jakub Vrbata.
// Licensed under the Apache License, Version 2.0 (see LICENSE).

using System.Collections.Concurrent;
using System.Diagnostics.Metrics;
using System.Globalization;
using Microsoft.Extensions.Hosting;
using Xena.Smp.Server.Telemetry;

namespace Xena.Smp.Server;

/// <summary>Calls of one kind since the start of the node.</summary>
/// <param name="Method">The HTTP method.</param>
/// <param name="Target">The route of an answered call, or the server that was called.</param>
/// <param name="Status">The status, or the kind of the error when there was no answer.</param>
/// <param name="Count">How many.</param>
/// <param name="AverageMilliseconds">Their average duration.</param>
/// <param name="MaxMilliseconds">The longest one.</param>
public sealed record SmpCallStatistics(string Method, string Target, string Status, long Count, double AverageMilliseconds, double MaxMilliseconds);

/// <summary>Counts what the metrics tell, for the administration: those of this node since its start (<c>StatisticsManager</c> of phoss-SMP).</summary>
public sealed class SmpStatistics(IMeterFactory meters, TimeProvider time) : IHostedService, IDisposable
{
    // what is called comes from outside: no endless list
    private const int MaxTargets = 500;
    private const string OutgoingDuration = "http.client.request.duration";

    private readonly MeterListener _listener = new();
    private readonly ConcurrentDictionary<(bool IsOutgoing, string Method, string Target, string Status), Sum> _calls = new();
    private long _invalidations;

    /// <summary>When the counting began.</summary>
    public DateTimeOffset Since { get; private set; } = time.GetUtcNow();

    /// <summary>How many changes dropped cached data.</summary>
    public long CacheInvalidations => Interlocked.Read(ref _invalidations);

    /// <summary>The requests that were answered, or the calls of other servers, the most frequent first.</summary>
    public IReadOnlyList<SmpCallStatistics> Get(bool isOutgoing)
        => [.. _calls.Where(c => c.Key.IsOutgoing == isOutgoing).Select(c => c.Value.ToStatistics(c.Key.Method, c.Key.Target, c.Key.Status)).OrderByDescending(s => s.Count).ThenBy(s => s.Target, StringComparer.Ordinal)];

    /// <inheritdoc/>
    public Task StartAsync(CancellationToken cancellationToken)
    {
        _listener.InstrumentPublished = (instrument, listener) =>
        {
            // the meters of ASP.NET Core and of the HTTP client; a test process has several servers
            if ((instrument.Name == SmpTelemetry.RequestDuration && ReferenceEquals(instrument.Meter.Scope, meters))
                || (instrument.Name == OutgoingDuration && instrument.Meter.Name == "System.Net.Http")
                || (instrument.Name == SmpTelemetry.CacheInvalidations && instrument.Meter.Name == SmpTelemetry.SourceName))
            {
                listener.EnableMeasurementEvents(instrument);
            }
        };
        _listener.SetMeasurementEventCallback<long>((_, value, _, _) => Interlocked.Add(ref _invalidations, value));
        _listener.SetMeasurementEventCallback<double>(Add);
        _listener.Start();
        return Task.CompletedTask;
    }

    /// <inheritdoc/>
    public Task StopAsync(CancellationToken cancellationToken)
    {
        Dispose();
        return Task.CompletedTask;
    }

    /// <inheritdoc/>
    public void Dispose() => _listener.Dispose();

    private void Add(Instrument instrument, double seconds, ReadOnlySpan<KeyValuePair<string, object?>> tags, object? state)
    {
        string method = string.Empty, target = string.Empty;
        string? status = null, error = null;
        var isOutgoing = instrument.Name == OutgoingDuration;
        foreach (var (key, value) in tags)
        {
            switch (key)
            {
                case SmpTelemetry.MethodTag:
                    method = value as string ?? string.Empty;
                    break;
                case SmpTelemetry.StatusCodeTag:
                    status = Convert.ToString(value, CultureInfo.InvariantCulture);
                    break;
                case SmpTelemetry.ErrorTypeTag:
                    error = value as string;
                    break;
                case SmpTelemetry.RouteTag when !isOutgoing:
                case SmpTelemetry.ServerAddressTag when isOutgoing:
                    target = value as string ?? string.Empty;
                    break;
                default:
                    break;
            }
        }

        var call = (isOutgoing, method, target, status ?? error ?? string.Empty);
        if (_calls.Count >= MaxTargets && !_calls.ContainsKey(call))
        {
            call.target = SmpTelemetry.RouteOther;
        }

        _calls.GetOrAdd(call, _ => new Sum()).Add(seconds * 1000);
    }

    private sealed class Sum
    {
        private readonly Lock _lock = new();
        private long _count;
        private double _total;
        private double _max;

        public void Add(double milliseconds)
        {
            lock (_lock)
            {
                _count++;
                _total += milliseconds;
                _max = Math.Max(_max, milliseconds);
            }
        }

        public SmpCallStatistics ToStatistics(string method, string target, string status)
        {
            lock (_lock)
            {
                return new SmpCallStatistics(method, target, status, _count, _count == 0 ? 0 : _total / _count, _max);
            }
        }
    }
}
