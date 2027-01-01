using System.Net;
using System.Xml.Linq;
using Microsoft.Extensions.DependencyInjection;
using Xena.Smp.Data.Managers;
using Xena.Smp.Domain;
using Xena.Smp.Identifiers;
using Xena.Smp.Publishing;
using Xena.Smp.Server.Rest;

namespace Xena.Smp.Tests;

[TestClass]
public sealed class PublicApiTests
{
    private static readonly ParticipantIdentifier Participant = SmpXmlTests.Participant;
    private static readonly DocumentTypeIdentifier Invoice = SmpXmlTests.Invoice;
    private static readonly DocumentTypeIdentifier Redirected = SmpXmlTests.Redirected;
    private static readonly ProcessIdentifier Billing = new("cenbii-procid-ubl", "urn:fdc:peppol.eu:2017:poacc:billing:01:1.0");
    private static readonly XNamespace Smp = SmpNamespaces.PeppolSmp;

    private TestDatabase _db = null!;
    private readonly List<SmpTestHost> _hosts = [];

    [TestInitialize]
    public async Task CreateDatabaseAsync() => _db = await TestDatabase.CreateAsync();

    [TestCleanup]
    public async Task CleanupAsync()
    {
        foreach (var host in _hosts)
        {
            await host.DisposeAsync();
        }

        await _db.DisposeAsync();
    }

    private async Task<SmpTestHost> StartAsync(Dictionary<string, string?>? settings = null, Action<IServiceCollection>? services = null, string pathBase = "")
    {
        var host = await SmpTestHost.StartAsync(_db.ConnectionString, settings, services, pathBase);
        _hosts.Add(host);
        return host;
    }

    internal static async Task CreateParticipantAsync(SmpTestHost host, ParticipantIdentifier? participant = null, string url = "https://ap.example.org/as4")
    {
        participant ??= Participant;
        await host.Get<ServiceGroupManager>().CreateAsync("admin", participant);
        await host.Get<ServiceInformationManager>().MergeAsync(new SmpServiceInformation(participant, Invoice,
            [new SmpProcess(Billing, [new SmpEndpoint(SmpEndpoint.CreateUniqueId(), "peppol-transport-as4-v2_0", url, Convert.ToBase64String(TestKeys.Rsa.RawData))])]));
    }

    private static string Path(ParticipantIdentifier participant, DocumentTypeIdentifier? documentType = null)
        => "/" + SmpUrlCoder.EncodeIdentifier(participant) + (documentType is null ? string.Empty : "/services/" + SmpUrlCoder.EncodeIdentifier(documentType));

    [TestMethod]
    public async Task ServiceGroup_ListsDocumentTypesAndRedirects()
    {
        var host = await StartAsync();
        await CreateParticipantAsync(host);
        await host.Get<RedirectManager>().CreateOrUpdateAsync(new SmpRedirect(Participant, Redirected, "https://other.example.org/x", "CN=Other", null, null));

        using var response = await host.Client.GetAsync(Path(Participant));
        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
        Assert.AreEqual("text/xml; charset=UTF-8", response.Content.Headers.ContentType?.ToString());
        var xml = XDocument.Parse(await response.Content.ReadAsStringAsync());
        SmpXmlTests.Validate(xml);
        var hrefs = xml.Descendants(Smp + "ServiceMetadataReference").Select(x => x.Attribute("href")!.Value).ToList();
        CollectionAssert.AreEqual(
            new[] { "https://localhost" + Path(Participant, Invoice), "https://localhost" + Path(Participant, Redirected) },
            hrefs);
    }

    [TestMethod]
    public async Task ServiceGroup_UnknownIs404AndInvalidIs400()
    {
        var host = await StartAsync();
        using var unknown = await host.Client.GetAsync(Path(Participant));
        Assert.AreEqual(HttpStatusCode.NotFound, unknown.StatusCode);
        Assert.AreEqual("Service Group 'iso6523-actorid-upis::9915:xml' is not registered on this SMP", await unknown.Content.ReadAsStringAsync());

        using var invalid = await host.Client.GetAsync("/" + SmpUrlCoder.Encode("unknown-scheme::x"));
        Assert.AreEqual(HttpStatusCode.BadRequest, invalid.StatusCode);
        Assert.AreEqual("Failed to parse Service Group ID 'unknown-scheme::x'", await invalid.Content.ReadAsStringAsync());
    }

    [TestMethod]
    public async Task Errors_WithoutPayloadWhenConfigured()
    {
        var host = await StartAsync(new() { ["Smp:Rest:PayloadOnError"] = "false" });
        using var unknown = await host.Client.GetAsync(Path(Participant));
        Assert.AreEqual(HttpStatusCode.NotFound, unknown.StatusCode);
        Assert.AreEqual(string.Empty, await unknown.Content.ReadAsStringAsync());
    }

    [TestMethod]
    public async Task HrEDelivery_TellsTheOibNumbers()
    {
        var host = await StartAsync(new() { ["Smp:RestType"] = "bdxr", ["Smp:HrEDelivery:Enabled"] = "true", ["Smp:HrEDelivery:AccessPointOib"] = "11111111111" });
        XNamespace hr = "http://porezna-uprava.hr/mps/extension";
        async Task<XElement?> GetExtensionAsync(ParticipantIdentifier participant, DocumentTypeIdentifier documentType)
        {
            var xml = XDocument.Parse(await host.Client.GetStringAsync(Path(participant, documentType)));
            SmpXmlTests.Validate(xml);
            var extension = xml.Descendants(SmpNamespaces.Bdxr1 + "Extension").SingleOrDefault();
            Assert.AreEqual(extension is null ? null : "eRacunParticipantData", extension?.Element(SmpNamespaces.Bdxr1 + "ExtensionID")?.Value);
            return extension?.Element(hr + "HRMPS");
        }

        // by the identifier, by the custom property, and neither
        var croatian = new ParticipantIdentifier(Participant.Scheme, "9934:22222222222");
        await CreateParticipantAsync(host, croatian);
        var data = (await GetExtensionAsync(croatian, Invoice))!;
        Assert.AreEqual("22222222222", data.Element(hr + "ParticipantOIB")?.Value);
        Assert.AreEqual("11111111111", data.Element(hr + "AccessPointOIB")?.Value);

        await CreateParticipantAsync(host);
        Assert.IsNull(await GetExtensionAsync(Participant, Invoice));
        await host.Get<RedirectManager>().CreateOrUpdateAsync(new SmpRedirect(Participant, Redirected, "https://other.example.org/x", "CN=Other", null, null));
        var group = (await host.Get<ServiceGroupManager>().GetAsync(Participant))!;
        await host.Get<ServiceGroupManager>().UpdateAsync(Participant, group.OwnerId, null, new SgCustomPropertyList([SgCustomProperty.CreatePublic("hr.oib", "33333333333")]));
        Assert.AreEqual("33333333333", (await GetExtensionAsync(Participant, Invoice))!.Element(hr + "ParticipantOIB")?.Value);
        Assert.AreEqual("33333333333", (await GetExtensionAsync(Participant, Redirected))!.Element(hr + "ParticipantOIB")?.Value);
    }

    [TestMethod]
    [DataRow("peppol", "11111111111")]
    [DataRow("bdxr", "1")]
    [DataRow("bdxr", null)]
    public async Task HrEDelivery_NeedsItsConfiguration(string restType, string? oib)
        => await Assert.ThrowsAsync<Microsoft.Extensions.Options.OptionsValidationException>(() => StartAsync(new() { ["Smp:RestType"] = restType, ["Smp:HrEDelivery:Enabled"] = "true", ["Smp:HrEDelivery:AccessPointOib"] = oib }));

    [TestMethod]
    public async Task ServiceMetadata_IsSignedWithTheKey()
    {
        var host = await StartAsync();
        await CreateParticipantAsync(host);

        using var response = await host.Client.GetAsync(Path(Participant, Invoice));
        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
        var bytes = await response.Content.ReadAsByteArrayAsync();
        Assert.IsTrue(SmpXmlSigner.Verify(bytes, out var certificate));
        Assert.AreEqual(TestKeys.Rsa.Thumbprint, certificate!.Thumbprint);
        var xml = XDocument.Parse(System.Text.Encoding.UTF8.GetString(bytes));
        SmpXmlTests.Validate(xml);
        Assert.AreEqual("https://ap.example.org/as4", xml.Descendants(SmpNamespaces.Wsa + "Address").Single().Value);
    }

    [TestMethod]
    public async Task ServiceMetadata_UnknownAndInvalidDocumentType()
    {
        var host = await StartAsync();
        await CreateParticipantAsync(host);
        using var unknown = await host.Client.GetAsync(Path(Participant, Redirected));
        Assert.AreEqual(HttpStatusCode.NotFound, unknown.StatusCode);
        using var invalid = await host.Client.GetAsync(Path(Participant) + "/services/" + SmpUrlCoder.Encode("bad scheme::x"));
        Assert.AreEqual(HttpStatusCode.BadRequest, invalid.StatusCode);
        Assert.AreEqual("Failed to parse Document Type ID 'bad scheme::x'", await invalid.Content.ReadAsStringAsync());
        using var noGroup = await host.Client.GetAsync(Path(new ParticipantIdentifier("iso6523-actorid-upis", "9915:none"), Invoice));
        Assert.AreEqual(HttpStatusCode.NotFound, noGroup.StatusCode);
    }

    [TestMethod]
    public async Task ServiceMetadata_RedirectIsServed()
    {
        var host = await StartAsync();
        await CreateParticipantAsync(host);
        await host.Get<RedirectManager>().CreateOrUpdateAsync(new SmpRedirect(Participant, Redirected, "https://other.example.org/x", "CN=Other", null, null));
        using var response = await host.Client.GetAsync(Path(Participant, Redirected));
        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
        var xml = XDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.AreEqual("https://other.example.org/x", xml.Descendants(Smp + "Redirect").Single().Attribute("href")?.Value);
    }

    [TestMethod]
    public async Task ServiceMetadata_ChangeIsServedAtOnce()
    {
        var host = await StartAsync();
        await CreateParticipantAsync(host);
        Assert.Contains("https://ap.example.org/as4", await host.Client.GetStringAsync(Path(Participant, Invoice)));

        await host.Get<ServiceInformationManager>().UpdateAllEndpointUrlsAsync(Participant, "https://ap.example.org/as4", "https://new.example.org/as4");
        var changed = await host.Client.GetStringAsync(Path(Participant, Invoice));
        Assert.Contains("https://new.example.org/as4", changed);

        await host.Get<ServiceGroupManager>().DeleteAsync(Participant);
        using var deleted = await host.Client.GetAsync(Path(Participant, Invoice));
        Assert.AreEqual(HttpStatusCode.NotFound, deleted.StatusCode);
    }

    [TestMethod]
    public async Task ServiceGroup_EncodedSlashStaysInTheIdentifier()
    {
        var host = await StartAsync(new() { ["Smp:IdentifierType"] = "simple" });
        var participant = new ParticipantIdentifier("any", "9915:a/b c+d");
        await CreateParticipantAsync(host, participant);
        using var response = await host.Client.GetAsync(Path(participant));
        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode, Path(participant));
        Assert.Contains("9915:a/b c+d", await response.Content.ReadAsStringAsync());
    }

    [TestMethod]
    public async Task CompleteServiceGroup_HasAllMetadata()
    {
        var host = await StartAsync();
        await CreateParticipantAsync(host);
        using var response = await host.Client.GetAsync("/complete/" + SmpUrlCoder.EncodeIdentifier(Participant));
        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
        var xml = XDocument.Parse(await response.Content.ReadAsStringAsync());
        SmpXmlTests.Validate(xml);
        Assert.AreEqual(1, xml.Descendants(Smp + "ServiceMetadata").Count());
    }

    [TestMethod]
    public async Task BusinessCard_ServedOnlyWithDirectoryIntegration()
    {
        var host = await StartAsync();
        await CreateParticipantAsync(host);
        var path = "/businesscard/" + SmpUrlCoder.EncodeIdentifier(Participant);
        using (var none = await host.Client.GetAsync(path))
        {
            Assert.AreEqual(HttpStatusCode.NotFound, none.StatusCode);
            Assert.AreEqual("No Business Card assigned to Service Group 'iso6523-actorid-upis::9915:xml'", await none.Content.ReadAsStringAsync());
        }

        var entity = new SmpBusinessCardEntity { CountryCode = "CZ" };
        entity.Names.Add(new SmpBusinessCardName("Xena", null));
        await host.Get<BusinessCardManager>().CreateOrUpdateAsync(new SmpBusinessCard(Participant, [entity]), syncToDirectory: false);
        using (var card = await host.Client.GetAsync(path))
        {
            Assert.AreEqual(HttpStatusCode.OK, card.StatusCode);
            var xml = XDocument.Parse(await card.Content.ReadAsStringAsync());
            SmpXmlTests.Validate(xml);
            Assert.AreEqual("Xena", xml.Descendants(SmpNamespaces.BusinessCard + "Name").Single().Value);
        }

        var settings = host.Get<SettingsManager>();
        await settings.UpdateAsync(await settings.GetAsync() with { DirectoryIntegrationEnabled = false });
        using var disabled = await host.Client.GetAsync(path);
        Assert.AreEqual(HttpStatusCode.PreconditionFailed, disabled.StatusCode);
    }

    [TestMethod]
    public async Task OtherPaths_GoToTheNextMiddleware()
    {
        var host = await StartAsync();
        Assert.AreEqual("pong", await host.Client.GetStringAsync("/ping"));
        using var root = await host.Client.GetAsync("/");
        Assert.AreEqual(HttpStatusCode.Found, root.StatusCode, "the start leads to the administration");
        using var post = await host.Client.PostAsync(Path(Participant), new StringContent("x"));
        Assert.AreEqual(HttpStatusCode.NotFound, post.StatusCode);
        using var deep = await host.Client.GetAsync(Path(Participant) + "/other/x");
        Assert.AreEqual(HttpStatusCode.NotFound, deep.StatusCode);
        Assert.AreEqual(string.Empty, await deep.Content.ReadAsStringAsync());
    }

    [TestMethod]
    public async Task Head_OnlyWithHttpCaching()
    {
        var plain = await StartAsync();
        await CreateParticipantAsync(plain);
        using (var head = await plain.Client.SendAsync(new HttpRequestMessage(HttpMethod.Head, Path(Participant))))
        {
            Assert.AreEqual(HttpStatusCode.NotFound, head.StatusCode);
        }

        var caching = await StartAsync(new() { ["Smp:Rest:HttpCacheETag"] = "true", ["Smp:Rest:HttpCacheMaxAge"] = "00:05:00" });
        using (var head = await caching.Client.SendAsync(new HttpRequestMessage(HttpMethod.Head, Path(Participant, Invoice))))
        {
            Assert.AreEqual(HttpStatusCode.OK, head.StatusCode);
            Assert.IsNull(head.Headers.ETag);
        }

        using var missing = await caching.Client.SendAsync(new HttpRequestMessage(HttpMethod.Head, Path(Participant, Redirected)));
        Assert.AreEqual(HttpStatusCode.NotFound, missing.StatusCode);
    }

    [TestMethod]
    public async Task ETag_AnswersNotModified()
    {
        var host = await StartAsync(new() { ["Smp:Rest:HttpCacheETag"] = "true", ["Smp:Rest:HttpCacheMaxAge"] = "00:05:00" });
        await CreateParticipantAsync(host);
        using var first = await host.Client.GetAsync(Path(Participant, Invoice));
        var etag = first.Headers.ETag;
        Assert.IsNotNull(etag);
        Assert.AreEqual("public, max-age=300", first.Headers.CacheControl?.ToString());

        using var request = new HttpRequestMessage(HttpMethod.Get, Path(Participant, Invoice));
        request.Headers.TryAddWithoutValidation("If-None-Match", "W/" + etag.Tag);
        using var second = await host.Client.SendAsync(request);
        Assert.AreEqual(HttpStatusCode.NotModified, second.StatusCode);
        Assert.AreEqual(0, (await second.Content.ReadAsByteArrayAsync()).Length);
    }

    [TestMethod]
    public async Task LastModified_AnswersNotModified()
    {
        var clock = new TestClock();
        var host = await StartAsync(new() { ["Smp:Rest:HttpCacheLastModified"] = "true" }, s => s.AddSingleton<TimeProvider>(clock));
        clock.Advance();
        await CreateParticipantAsync(host);
        var changed = clock.Now;
        using (var current = await host.Client.GetAsync(Path(Participant)))
        {
            // a change in the same second could be missed: no header yet
            Assert.IsNull(current.Content.Headers.LastModified);
        }

        clock.Advance();
        using var response = await host.Client.GetAsync(Path(Participant));
        var expected = new DateTimeOffset(changed.Ticks - (changed.Ticks % TimeSpan.TicksPerSecond), TimeSpan.Zero);
        Assert.AreEqual(expected, response.Content.Headers.LastModified);
        Assert.AreEqual("no-cache", response.Headers.CacheControl?.ToString());

        using var request = new HttpRequestMessage(HttpMethod.Get, Path(Participant));
        request.Headers.IfModifiedSince = expected;
        using var notModified = await host.Client.SendAsync(request);
        Assert.AreEqual(HttpStatusCode.NotModified, notModified.StatusCode);

        using var older = new HttpRequestMessage(HttpMethod.Get, Path(Participant));
        older.Headers.IfModifiedSince = expected.AddSeconds(-1);
        using var modified = await host.Client.SendAsync(older);
        Assert.AreEqual(HttpStatusCode.OK, modified.StatusCode);
    }

    [TestMethod]
    public void CachingHelpers_AsPhossSmp()
    {
        Assert.IsTrue(SmpPublicApiMiddleware.IsIfNoneMatch("*", "\"a\""));
        Assert.IsTrue(SmpPublicApiMiddleware.IsIfNoneMatch("\"b\", W/\"a\"", "\"a\""));
        Assert.IsFalse(SmpPublicApiMiddleware.IsIfNoneMatch("\"b\"", "\"a\""));
        Assert.IsFalse(SmpPublicApiMiddleware.IsIfNoneMatch(null, "\"a\""));
        var lastModified = new DateTimeOffset(2026, 12, 31, 10, 0, 0, TimeSpan.Zero);
        Assert.IsTrue(SmpPublicApiMiddleware.IsNotModifiedSince("Thu, 31 Dec 2026 10:00:00 GMT", lastModified));
        Assert.IsFalse(SmpPublicApiMiddleware.IsNotModifiedSince("Thu, 31 Dec 2026 09:59:59 GMT", lastModified));
        Assert.IsFalse(SmpPublicApiMiddleware.IsNotModifiedSince("yesterday", lastModified));
        Assert.AreEqual(lastModified, SmpPublicApiMiddleware.GetLastModifiedHeaderValue(lastModified.AddMilliseconds(400), lastModified.AddHours(-1), lastModified.AddSeconds(1)));
        Assert.IsNull(SmpPublicApiMiddleware.GetLastModifiedHeaderValue(lastModified, lastModified, lastModified.AddMilliseconds(900)));
        Assert.AreEqual("a\\u000ab", SmpPublicApiMiddleware.LogEscape("a\nb"));
        Assert.AreEqual("a\\u2028b\\u202ec", SmpPublicApiMiddleware.LogEscape("a\u2028b\u202Ec"));
    }

    [TestMethod]
    public async Task Bdxr2_HasItsPrefix()
    {
        var host = await StartAsync(new() { ["Smp:RestType"] = "bdxr2", ["Smp:IdentifierType"] = "bdxr2" });
        await CreateParticipantAsync(host);
        using (var peppolPath = await host.Client.GetAsync(Path(Participant)))
        {
            Assert.AreEqual(HttpStatusCode.NotFound, peppolPath.StatusCode);
            Assert.AreEqual(string.Empty, await peppolPath.Content.ReadAsStringAsync());
        }

        using var group = await host.Client.GetAsync("/bdxr-smp-2" + Path(Participant));
        Assert.AreEqual(HttpStatusCode.OK, group.StatusCode);
        SmpXmlTests.Validate(XDocument.Parse(await group.Content.ReadAsStringAsync()));
        using var metadata = await host.Client.GetAsync("/bdxr-smp-2" + Path(Participant, Invoice));
        var bytes = await metadata.Content.ReadAsByteArrayAsync();
        Assert.AreEqual(HttpStatusCode.OK, metadata.StatusCode);
        Assert.IsTrue(SmpXmlSigner.Verify(bytes, out _));
        SmpXmlTests.Validate(XDocument.Parse(System.Text.Encoding.UTF8.GetString(bytes)));
        using var complete = await host.Client.GetAsync("/complete" + Path(Participant));
        Assert.AreEqual(HttpStatusCode.NotFound, complete.StatusCode);
    }

    [TestMethod]
    public async Task Hrefs_FollowThePublicUrlMode()
    {
        var configured = await StartAsync(new() { ["Smp:PublicUrl"] = "https://smp.example.org/" });
        await CreateParticipantAsync(configured);
        Assert.AreEqual("https://smp.example.org" + Path(Participant, Invoice), await GetFirstHrefAsync(configured, null));

        var forwarded = await StartAsync(new() { ["Smp:PublicUrlMode"] = "x-forwarded-header" });
        Assert.AreEqual("https://proxy.example.org:8443" + Path(Participant, Invoice), await GetFirstHrefAsync(forwarded, r =>
        {
            r.Headers.Add("X-Forwarded-Proto", "https");
            r.Headers.Add("X-Forwarded-Host", "proxy.example.org:8443");
        }));
        Assert.AreEqual("https://proxy.example.org" + Path(Participant, Invoice), await GetFirstHrefAsync(forwarded, r =>
        {
            r.Headers.Add("X-Forwarded-Proto", "https");
            r.Headers.Add("X-Forwarded-Host", "proxy.example.org");
            r.Headers.Add("X-Forwarded-Port", "443");
        }));

        // a value the client sent comes first, the one of the proxy last
        Assert.AreEqual("https://proxy.example.org" + Path(Participant, Invoice), await GetFirstHrefAsync(forwarded, r =>
        {
            r.Headers.Add("X-Forwarded-Proto", "http, https");
            r.Headers.Add("X-Forwarded-Host", ["evil.example.org", "proxy.example.org"]);
        }));

        var rfc = await StartAsync(new() { ["Smp:PublicUrlMode"] = "forwarded-header" });
        Assert.AreEqual("https://smp.example.org" + Path(Participant, Invoice), await GetFirstHrefAsync(rfc, r =>
            r.Headers.TryAddWithoutValidation("Forwarded", ["host=evil.example.org;proto=http", "host=smp.example.org;proto=https"])));

        // a host only the client named is not taken, even if the proxy's hop has no host
        Assert.AreEqual("https://localhost" + Path(Participant, Invoice), await GetFirstHrefAsync(rfc, r =>
            r.Headers.TryAddWithoutValidation("Forwarded", "host=evil.example.org, proto=https")));
        Assert.AreEqual("https://[::1]:9443" + Path(Participant, Invoice), await GetFirstHrefAsync(rfc, r =>
            r.Headers.Add("Forwarded", "for=1.2.3.4;proto=http;host=client.example.org, for=5.6.7.8;proto=https;host=\"[::1]:9443\"")));

        var withBase = await StartAsync(new() { ["Smp:PublicUrl"] = "https://smp.example.org/smp/" }, pathBase: "/smp");
        Assert.AreEqual("https://smp.example.org/smp" + Path(Participant, Invoice), await GetFirstHrefAsync(withBase, null, "/smp"));
        var requestBase = await StartAsync(new() { ["Smp:PublicUrlMode"] = "request" }, pathBase: "/smp");
        Assert.AreEqual("https://localhost/smp" + Path(Participant, Invoice), await GetFirstHrefAsync(requestBase, null, "/smp"));
        var forceRoot = await StartAsync(new() { ["Smp:PublicUrlMode"] = "request", ["Smp:ForceRoot"] = "true" }, pathBase: "/smp");
        Assert.AreEqual("https://localhost" + Path(Participant, Invoice), await GetFirstHrefAsync(forceRoot, null, "/smp"));
    }

    [TestMethod]
    public void ForwardedHeader_IsParsed()
    {
        var hops = SmpPublicUrl.ParseForwarded("For=\"[2001:db8::1]\";Proto=https;host=a.example.org, for=1.2.3.4;host=\"b\\\"x\"")!;
        Assert.HasCount(2, hops);
        Assert.AreEqual("https", hops[0]["proto"]);
        Assert.AreEqual("[2001:db8::1]", hops[0]["for"]);
        Assert.AreEqual("b\"x", hops[1]["host"]);
        Assert.IsEmpty(SmpPublicUrl.ParseForwarded(null)!);

        // what the proxy appended is hidden in the quote of the client
        foreach (var header in new[] { "proto=https;x=\", for=1.2.3.4;proto=http", "proto=https;x=\", for=\"[::1]\";proto=http", "proto=https;x=\"\\", "x=a\"b", "x\"y=1" })
        {
            Assert.IsNull(SmpPublicUrl.ParseForwarded(header), header);
        }

        Assert.AreEqual("http://h", SmpPublicUrl.GetFullServerName("http", "h", 80));
        Assert.AreEqual("https://h:80", SmpPublicUrl.GetFullServerName("https", "h", 80));
    }

    [TestMethod]
    public async Task NoSigningKey_ServiceMetadataIs500()
    {
        var host = await StartAsync(new() { ["Smp:Keystore:Path"] = string.Empty });
        await CreateParticipantAsync(host);
        using var group = await host.Client.GetAsync(Path(Participant));
        Assert.AreEqual(HttpStatusCode.OK, group.StatusCode);
        using var metadata = await host.Client.GetAsync(Path(Participant, Invoice));
        Assert.AreEqual(HttpStatusCode.InternalServerError, metadata.StatusCode);
    }

    private static async Task<string> GetFirstHrefAsync(SmpTestHost host, Action<HttpRequestMessage>? configure, string pathBase = "")
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, pathBase + Path(Participant));
        configure?.Invoke(request);
        using var response = await host.Client.SendAsync(request);
        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
        var xml = XDocument.Parse(await response.Content.ReadAsStringAsync());
        return xml.Descendants(Smp + "ServiceMetadataReference").First().Attribute("href")!.Value;
    }
}
