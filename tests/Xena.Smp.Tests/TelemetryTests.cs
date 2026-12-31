using System.Diagnostics;
using System.Net;
using System.Text;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using OpenTelemetry;
using OpenTelemetry.Exporter;
using OpenTelemetry.Logs;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;
using Xena.Smp.Domain;
using Xena.Smp.Identifiers;
using Xena.Smp.Publishing;
using Xena.Smp.Server;
using Xena.Smp.Server.Caching;
using Xena.Smp.Server.Telemetry;

namespace Xena.Smp.Tests;

/// <summary>
/// The telemetry with an exporter in memory. No collector runs at the configured address, so every test shows too that
/// the server answers without one. Not in parallel: meters and activity sources are those of the process.
/// </summary>
[TestClass]
[DoNotParallelize]
public sealed class TelemetryTests : ManagementApiTestBase
{
    private readonly List<Activity> _spans = [];
    private readonly List<MetricSnapshot> _metrics = [];
    private readonly List<LogRecord> _logs = [];
    private SmpTestHost? _node;

    [TestCleanup]
    public async Task StopNodeAsync()
    {
        if (_node is not null)
        {
            await _node.DisposeAsync();
        }
    }

    [TestMethod]
    public async Task Metrics_HaveNamesUnitsAttributesAndBucketsOfTheFork()
    {
        await StartNodeAsync();
        await CreateByApiAsync(Participant);
        await AssertStatusAsync(HttpStatusCode.OK, await _node!.Client.GetAsync(Path(Participant)));

        Flush();
        var duration = Metric(SmpTelemetry.RequestDuration);
        Assert.AreEqual("s", duration.Unit);
        var point = duration.MetricPoints.Single(p => Tags(p)[SmpTelemetry.RouteTag] is "/{ServiceGroupId}" && Tags(p)[SmpTelemetry.MethodTag] is "GET");
        CollectionAssert.AreEquivalent(new[] { SmpTelemetry.MethodTag, SmpTelemetry.RouteTag, SmpTelemetry.StatusCodeTag }, Tags(point).Keys.ToArray());
        Assert.AreEqual("200", Tags(point)[SmpTelemetry.StatusCodeTag]);
        var bounds = new List<double>();
        foreach (var bucket in point.GetHistogramBuckets())
        {
            bounds.Add(bucket.ExplicitBound);
        }

        double[] expected = [0.005, 0.01, 0.025, 0.05, 0.075, 0.1, 0.25, 0.5, 0.75, 1, 2.5, 5, 7.5, 10, double.PositiveInfinity];
        CollectionAssert.AreEqual(expected, bounds);

        var count = Metric(SmpTelemetry.RequestCount);
        Assert.AreEqual("{request}", count.Unit);
        CollectionAssert.AreEquivalent(
            Tags(point).ToArray(),
            Tags(count.MetricPoints.Single(p => Tags(p)[SmpTelemetry.RouteTag] is "/{ServiceGroupId}" && Tags(p)[SmpTelemetry.MethodTag] is "GET")).ToArray());

        var active = Metric(SmpTelemetry.ActiveRequests);
        Assert.AreEqual("{request}", active.Unit);
        Assert.AreEqual(0, Tags(active.MetricPoints.Single()).Count);
    }

    [TestMethod]
    public async Task Routes_AreTemplates_NeverIdentifiers()
    {
        await StartNodeAsync();
        var other = new ParticipantIdentifier("iso6523-actorid-upis", "9915:other");
        await CreateByApiAsync(Participant);
        await CreateByApiAsync(other);
        foreach (var participant in new[] { Participant, other })
        {
            await AssertStatusAsync(HttpStatusCode.OK, await _node!.Client.GetAsync(Path(participant, Invoice)));
            await AssertStatusAsync(HttpStatusCode.OK, await SendAsync(HttpMethod.Delete, Path(participant, Invoice), Basic(UserName), host: _node));
        }

        await AssertStatusAsync(HttpStatusCode.OK, await SendAsync(HttpMethod.Get, "/exchange/export/all/xml/v1", Basic(AdminName), host: _node));

        Flush();
        const string metadata = "/{ServiceGroupId}/services/{DocumentTypeId}";
        Assert.AreEqual(2, Count("GET", metadata, 200));
        Assert.AreEqual(2, Count("DELETE", metadata, 200));
        Assert.AreEqual(1, Count("GET", "/exchange/export/all/xml/v1", 200));
        foreach (var name in new[] { SmpTelemetry.RequestDuration, SmpTelemetry.RequestCount })
        {
            Assert.IsFalse(Metric(name).MetricPoints.SelectMany(p => Tags(p).Values).Any(v => v.Contains("9915", StringComparison.Ordinal)), name);
        }

        Assert.IsTrue(Spans().Any(a => a.DisplayName == "GET " + metadata && a.Kind == ActivityKind.Server && a.GetTagItem(SmpTelemetry.RouteTag) is metadata));
        Assert.IsTrue(Spans().Any(a => a.DisplayName == "smp.sign"));
        Assert.IsTrue(Spans().Any(a => a.DisplayName == "smp.export"));
    }

    [TestMethod]
    public async Task NotFoundAndUnknownPath()
    {
        await StartNodeAsync();
        await AssertStatusAsync(HttpStatusCode.NotFound, await _node!.Client.GetAsync(Path(Participant)));
        await AssertStatusAsync(HttpStatusCode.NotFound, await _node.Client.GetAsync("/a/b/c/d/e/f"));
        using var http = new HttpRequestMessage(HttpMethod.Get, "http://localhost/a/b/c/d/e/f");
        await AssertStatusAsync(HttpStatusCode.Forbidden, await _node.Client.SendAsync(http));

        Flush();
        Assert.AreEqual(2, Count("GET", SmpTelemetry.RouteNotFound, 404));
        Assert.AreEqual(1, Count("GET", SmpTelemetry.RouteOther, 403));
        var names = Spans().Where(a => a.Kind == ActivityKind.Server).Select(a => a.DisplayName).ToArray();
        CollectionAssert.AreEquivalent(new[] { "GET /{ServiceGroupId}", "GET other", "GET other" }, names);
    }

    [TestMethod]
    [DataRow(false, "500")]
    [DataRow(true, "System.InvalidOperationException")]
    public async Task ServerError_HasErrorTypeAndStatus(bool unhandled, string errorType)
    {
        Exception failure = unhandled ? new InvalidOperationException("broken") : new SmpInternalErrorException("broken");
        await StartNodeAsync(services: s => s.AddSingleton<ISmpPublicDataSource>(new FailingSource(failure)));
        try
        {
            await AssertStatusAsync(HttpStatusCode.InternalServerError, await _node!.Client.GetAsync(Path(Participant)));
            Assert.IsFalse(unhandled);
        }
        catch (InvalidOperationException) when (unhandled)
        {
            // the test server hands the exception to the client
        }

        Flush();
        foreach (var name in new[] { SmpTelemetry.RequestDuration, SmpTelemetry.RequestCount })
        {
            var tags = Tags(Metric(name).MetricPoints.Single());
            Assert.AreEqual(errorType, tags[SmpTelemetry.ErrorTypeTag], name);
            Assert.AreEqual("500", tags[SmpTelemetry.StatusCodeTag], name);
            Assert.AreEqual("/{ServiceGroupId}", tags[SmpTelemetry.RouteTag], name);
        }

        Assert.AreEqual(ActivityStatusCode.Error, Spans().Single(a => a.Kind == ActivityKind.Server).Status);
    }

    [TestMethod]
    public async Task TraceOfCaller_IsContinued_AndProbesMakeNoSpan()
    {
        await StartNodeAsync();
        using var request = new HttpRequestMessage(HttpMethod.Get, Path(Participant));
        request.Headers.Add("traceparent", "00-0af7651916cd43dd8448eb211c80319c-b7ad6b7169203331-01");
        await _node!.Client.SendAsync(request);
        await AssertStatusAsync(HttpStatusCode.OK, await _node.Client.GetAsync("/ping"));
        await AssertStatusAsync(HttpStatusCode.OK, await _node.Client.GetAsync("/smp-ready"));

        Flush();
        var span = Spans().Single(a => a.Kind == ActivityKind.Server);
        Assert.AreEqual("0af7651916cd43dd8448eb211c80319c", span.TraceId.ToHexString());
        Assert.AreEqual("b7ad6b7169203331", span.ParentSpanId.ToHexString());
        Assert.AreEqual(1, Count("GET", "/ping", 200));
        Assert.AreEqual(1, Count("GET", "/smp-ready", 200));
    }

    [TestMethod]
    public async Task PasswordsAndTokens_AreInNoSpanOrLog()
    {
        await StartNodeAsync();
        await CreateByApiAsync(Participant);
        const string token = "xsmp_not-a-valid-token";
        await AssertStatusAsync(HttpStatusCode.OK, await SendAsync(HttpMethod.Get, "/list/" + Uri.EscapeDataString(UserName), Basic(UserName), host: _node));
        await SendAsync(HttpMethod.Get, "/servicegroupids/all", Bearer(token), host: _node);
        await SendAsync(HttpMethod.Get, "/servicegroupids/all", Basic(UserName, "Wrong-Pass1"), host: _node);

        Flush();
        Assert.IsTrue(_logs.Count > 0);
        Assert.IsTrue(Spans().Any(a => a.Source.Name == "Npgsql"));
        var text = new StringBuilder();
        foreach (var span in Spans())
        {
            text.AppendLine(span.DisplayName);
            foreach (var (key, value) in span.TagObjects.Concat(span.Events.SelectMany(e => e.Tags)))
            {
                text.Append(key).Append('=').Append(value).AppendLine();
            }
        }

        foreach (var log in _logs.ToArray())
        {
            text.AppendLine(log.FormattedMessage).AppendLine(log.Exception?.ToString());
            foreach (var (key, value) in log.Attributes ?? [])
            {
                text.Append(key).Append('=').Append(value).AppendLine();
            }
        }

        foreach (var secret in new[] { Password, "Wrong-Pass1", token, Basic(UserName).Parameter!, Basic(UserName, "Wrong-Pass1").Parameter!, "test-password" })
        {
            Assert.IsFalse(text.ToString().Contains(secret, StringComparison.Ordinal), secret);
        }
    }

    /// <summary>The calls to the SML are spans of the request that needed them; what they carry as a secret is in none.</summary>
    [TestMethod]
    public async Task CallsToTheSml_AreSpans_WithoutTheMigrationKey()
    {
        const string key = "SeCrEt12$%SeCrEt12$%SeCr";
        var network = new FakePeppolNetwork();
        network.MigrationKeys[Participant.UriEncoded] = key;
        await using (var db = await Db.OpenAsync())
        {
            db.SmlInfos.Add(new() { Id = "fake", DisplayName = "Fake", DnsZone = "x.", ServiceUrl = FakePeppolNetwork.Sml.ManagementServiceUrl, ManageSmp = FakePeppolNetwork.Sml.UrlSuffixManageSmp, ManageParticipant = FakePeppolNetwork.Sml.UrlSuffixManageParticipant });
            await db.SaveChangesAsync();
        }

        await StartNodeAsync(
            new() { ["Smp:Sml:SmpId"] = FakePeppolNetwork.SmpId, ["Smp:Settings:SmlEnabled"] = "true", ["Smp:Settings:SmlInfoId"] = "fake" },
            s => s.AddSingleton(p => new SmpOutboundHttp(p.GetRequiredService<SmpSigningKey>(), network)));
        var path = $"/migration/inbound/{Uri.EscapeDataString(Participant.UriEncoded)}/{Uri.EscapeDataString(key)}";
        await AssertStatusAsync(HttpStatusCode.OK, await SendAsync(HttpMethod.Put, path, Basic(UserName), host: _node));
        await AssertStatusAsync(HttpStatusCode.BadRequest, await SendAsync(HttpMethod.Put, path, Basic(UserName), host: _node));
        await SendAsync(HttpMethod.Get, path, Basic(UserName), host: _node);
        await SendAsync(HttpMethod.Put, path + "/more", Basic(UserName), host: _node);
        await SendAsync(HttpMethod.Put, "/Migration//inbound/" + Uri.EscapeDataString(key), Basic(UserName), host: _node);

        // the SML repeats what it got
        network.Intercept = _ => FakePeppolNetwork.Fault("BadRequestFault", "The key " + key + " is wrong");
        var other = await SendAsync(HttpMethod.Put, path.Replace("9915", "9916", StringComparison.Ordinal), Basic(UserName), host: _node);
        await AssertStatusAsync(HttpStatusCode.InternalServerError, other);
        StringAssert.Contains(await other.Content.ReadAsStringAsync(), "The key *** is wrong");

        Flush();
        var span = Spans().First(a => a.DisplayName == "smp.sml participant.migrateIn");
        Assert.AreEqual(ActivityKind.Client, span.Kind);
        Assert.AreEqual("sml.test", span.GetTagItem(SmpTelemetry.ServerAddressTag));
        Assert.IsTrue(Spans().Any(a => a.Kind == ActivityKind.Server && a.TraceId == span.TraceId));
        var text = string.Join('\n', Spans().SelectMany(a => a.TagObjects.Select(t => $"{t.Key}={t.Value}").Append(a.DisplayName))
            .Concat(_logs.ToArray().Select(l => l.FormattedMessage + l.Exception + string.Join(' ', l.Attributes ?? []))));
        StringAssert.Contains(text, "/migration/inbound/***");
        Assert.IsFalse(text.Contains("SeCrEt12", StringComparison.OrdinalIgnoreCase), text);
    }

    [TestMethod]
    public async Task CacheMetrics_TellInvalidationsAndGarnet()
    {
        using var garnet = new TestGarnet();
        await StartNodeAsync(new() { ["ConnectionStrings:Garnet"] = garnet.Configuration, ["OTEL_SERVICE_NAME"] = "of-configuration" });
        Assert.AreEqual("of-configuration", _node!.Get<MeterProvider>().GetResource().Attributes.Single(a => a.Key == "service.name").Value);
        await AssertStatusAsync(HttpStatusCode.NotFound, await _node!.Client.GetAsync(Path(Participant)));
        await _node.Get<SmpPublicDataCache>().InvalidateParticipantAsync(Participant);
        await _node.Get<SmpPublicDataCache>().InvalidateAllAsync();

        Flush();
        var scopes = Metric(SmpTelemetry.CacheInvalidations).MetricPoints.ToDictionary(p => Tags(p)["smp.cache.scope"], p => p.GetSumLong());
        Assert.AreEqual(1, scopes["participant"]);
        Assert.AreEqual(1, scopes["all"]);
        Assert.AreEqual(1, Metric(SmpTelemetry.GarnetConnected).MetricPoints.Single().GetGaugeLastValueLong());
    }

    [TestMethod]
    public void Resource_TellsNodesOfOneServiceApart()
    {
        var first = Resource(new() { ServiceName = "smp.example.org" }, "NODE1", 17);
        var second = Resource(new() { ServiceName = "smp.example.org" }, "NODE1", 18);
        Assert.AreEqual("smp.example.org", first["service.name"]);
        Assert.AreEqual(first["service.name"], second["service.name"]);
        Assert.AreEqual("node1:17", first["service.instance.id"]);
        Assert.AreEqual("node1:18", second["service.instance.id"]);
        Assert.IsTrue(first.ContainsKey("service.version"));
        Assert.AreEqual("unknown:1", Resource(new(), " ", 1)["service.instance.id"]);
    }

    [TestMethod]
    public void ServiceName_SettingBeforeVariableBeforeDefault()
    {
        var before = Environment.GetEnvironmentVariable("OTEL_SERVICE_NAME");
        try
        {
            Environment.SetEnvironmentVariable("OTEL_SERVICE_NAME", null);
            Assert.AreEqual("xena-smp", Resource(new(), "n", 1)["service.name"]);
            Environment.SetEnvironmentVariable("OTEL_SERVICE_NAME", "of-variable");
            Assert.AreEqual("of-variable", Resource(new(), "n", 1)["service.name"]);
            Assert.AreEqual("of-setting", Resource(new() { ServiceName = "of-setting" }, "n", 1)["service.name"]);
        }
        finally
        {
            Environment.SetEnvironmentVariable("OTEL_SERVICE_NAME", before);
        }
    }

    [TestMethod]
    public void EndpointAndInterval_SettingBeforeVariableBeforeDefault()
    {
        string[] names = ["OTEL_EXPORTER_OTLP_ENDPOINT", "OTEL_EXPORTER_OTLP_PROTOCOL", "OTEL_METRIC_EXPORT_INTERVAL"];
        var before = names.Select(Environment.GetEnvironmentVariable).ToArray();
        void Set(params string?[] values)
        {
            for (var i = 0; i < names.Length; i++)
            {
                Environment.SetEnvironmentVariable(names[i], values[i]);
            }
        }

        var settings = new SmpOpenTelemetryOptions { Endpoint = "http://setting.example.org:4317", MetricsInterval = TimeSpan.FromSeconds(5) };
        try
        {
            Set(null, null, null);
            Assert.AreEqual(new Uri("http://localhost:4317"), Exporter(new()).Endpoint);
            Assert.AreEqual(30_000, Interval(new()));
            Set("http://variable.example.org:4317", "http/protobuf", "7000");
            Assert.AreEqual("variable.example.org", Exporter(new()).Endpoint.Host);
            Assert.AreEqual(OtlpExportProtocol.HttpProtobuf, Exporter(new()).Protocol);
            Assert.AreEqual(7_000, Interval(new()));
            Assert.AreEqual(new Uri(settings.Endpoint), Exporter(settings).Endpoint);
            Assert.AreEqual(OtlpExportProtocol.Grpc, Exporter(settings).Protocol);
            Assert.AreEqual(5_000, Interval(settings));
            Set(null, null, "30s");
            Assert.AreEqual(30_000, Interval(new()), "a value that is no number");
        }
        finally
        {
            Set(before);
        }

        static OtlpExporterOptions Exporter(SmpOpenTelemetryOptions options)
        {
            var exporter = new OtlpExporterOptions();
            SmpTelemetryServiceCollectionExtensions.ConfigureExporter(exporter, options);
            return exporter;
        }

        static int? Interval(SmpOpenTelemetryOptions options)
        {
            var reader = new PeriodicExportingMetricReaderOptions();
            SmpTelemetryServiceCollectionExtensions.ConfigureInterval(reader, options);
            return reader.ExportIntervalMilliseconds;
        }
    }

    [TestMethod]
    public void Outcome_IsWhatKestrelAnswers()
    {
        Assert.AreEqual((499, null), SmpTelemetryMiddleware.GetOutcome(new OperationCanceledException(), null, true));
        Assert.AreEqual((499, null), SmpTelemetryMiddleware.GetOutcome(new IOException(), null, true));
        Assert.AreEqual((200, null), SmpTelemetryMiddleware.GetOutcome(new IOException(), 200, true));
        Assert.AreEqual((500, "System.OperationCanceledException"), SmpTelemetryMiddleware.GetOutcome(new OperationCanceledException(), null, false));
        Assert.AreEqual((500, "System.InvalidOperationException"), SmpTelemetryMiddleware.GetOutcome(new InvalidOperationException(), null, true));
        Assert.AreEqual((200, "System.InvalidOperationException"), SmpTelemetryMiddleware.GetOutcome(new InvalidOperationException(), 200, false));
        Assert.AreEqual((413, typeof(BadHttpRequestException).FullName), SmpTelemetryMiddleware.GetOutcome(new BadHttpRequestException("too large", 413), null, false));
    }

    [TestMethod]
    public void Options_AreChecked()
    {
        Assert.IsTrue(new SmpOpenTelemetryOptions { Enabled = true }.IsValid);
        Assert.IsTrue(new SmpOpenTelemetryOptions { Enabled = true, Endpoint = "https://otel.example.org:4317" }.IsValid);
        Assert.IsTrue(new SmpOpenTelemetryOptions { Endpoint = "not used" }.IsValid);
        Assert.IsFalse(new SmpOpenTelemetryOptions { Enabled = true, Endpoint = "localhost:4317" }.IsValid);
        Assert.IsFalse(new SmpOpenTelemetryOptions { Enabled = true, MetricsInterval = TimeSpan.Zero }.IsValid);
    }

    [TestMethod]
    public void Disabled_AddsNoProvider()
        => Assert.IsNull(Host.Services.GetService<MeterProvider>());

    private static Dictionary<string, string> Resource(SmpOpenTelemetryOptions options, string host, int processId)
    {
        var builder = ResourceBuilder.CreateEmpty();
        SmpTelemetryServiceCollectionExtensions.ConfigureResource(builder, options, host, processId);
        return builder.Build().Attributes.ToDictionary(a => a.Key, a => a.Value.ToString()!);
    }

    private static Dictionary<string, string> Tags(MetricPoint point)
    {
        var tags = new Dictionary<string, string>();
        foreach (var (key, value) in point.Tags)
        {
            // Add, not the indexer: an attribute must not be there twice
            tags.Add(key, Convert.ToString(value, System.Globalization.CultureInfo.InvariantCulture)!);
        }

        return tags;
    }

    private async Task StartNodeAsync(Dictionary<string, string?>? settings = null, Action<IServiceCollection>? services = null)
    {
        var values = new Dictionary<string, string?>(settings ?? [])
        {
            ["Smp:OpenTelemetry:Enabled"] = "true",
            ["Smp:OpenTelemetry:Endpoint"] = "http://127.0.0.1:" + TestGarnet.GetFreePort(),
        };
        _node = await SmpTestHost.StartAsync(Db.ConnectionString, values, s =>
        {
            services?.Invoke(s);
            s.ConfigureOpenTelemetryTracerProvider(b => b.AddInMemoryExporter(_spans));
            s.ConfigureOpenTelemetryMeterProvider(b => b.AddInMemoryExporter(_metrics));
            s.ConfigureOpenTelemetryLoggerProvider(b => b.AddInMemoryExporter(_logs));
        });
    }

    private void Flush()
    {
        // ASP.NET Core records the duration and ends the span only after the client has its answer
        var watch = Stopwatch.StartNew();
        while (true)
        {
            // false: the exporter to the missing collector fails; the one in memory has everything
            _metrics.Clear();
            _node!.Get<MeterProvider>().ForceFlush(5000);
            var requests = Metric(SmpTelemetry.RequestCount).MetricPoints;
            var expected = requests.Sum(p => p.GetSumLong());
            var recorded = _metrics.LastOrDefault(m => m.Name == SmpTelemetry.RequestDuration)?.MetricPoints.Sum(p => p.GetHistogramCount()) ?? 0;
            var traced = requests.Where(p => Tags(p)[SmpTelemetry.RouteTag] is not ("/ping" or "/smp-ready")).Sum(p => p.GetSumLong());
            if (recorded == expected && Spans().Count(a => a.Kind == ActivityKind.Server) == traced)
            {
                return;
            }

            Assert.IsTrue(watch.Elapsed < TimeSpan.FromSeconds(30), $"{expected} requests, {recorded} durations, {traced} spans expected");
            Thread.Sleep(50);
        }
    }

    private Activity[] Spans() => [.. _spans];

    private MetricSnapshot Metric(string name) => _metrics.Last(m => m.Name == name);

    private long Count(string method, string route, int status)
    {
        var expected = status.ToString(System.Globalization.CultureInfo.InvariantCulture);
        bool Matches(MetricPoint p) => Tags(p) is var t && t[SmpTelemetry.MethodTag] == method && t[SmpTelemetry.RouteTag] == route && t[SmpTelemetry.StatusCodeTag] == expected;
        var count = Metric(SmpTelemetry.RequestCount).MetricPoints.Single(Matches).GetSumLong();
        Assert.AreEqual(count, Metric(SmpTelemetry.RequestDuration).MetricPoints.Single(Matches).GetHistogramCount());
        return count;
    }

    private sealed class FailingSource(Exception failure) : ISmpPublicDataSource
    {
        public Task<SmpPublicParticipant?> LoadParticipantAsync(ParticipantIdentifier participantId, CancellationToken cancellationToken)
            => Task.FromException<SmpPublicParticipant?>(failure);

        public Task<SmpSettings> LoadSettingsAsync(CancellationToken cancellationToken) => Task.FromException<SmpSettings>(failure);
    }
}
