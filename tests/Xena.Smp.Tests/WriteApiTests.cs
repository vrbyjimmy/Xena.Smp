using System.Net;
using System.Xml.Linq;
using Xena.Smp.Data.Managers;
using Xena.Smp.Domain;
using Xena.Smp.Identifiers;
using Xena.Smp.Publishing;

namespace Xena.Smp.Tests;

[TestClass]
public sealed class WriteApiTests : ManagementApiTestBase
{
    private static readonly XNamespace Smp = SmpNamespaces.PeppolSmp;

    [TestMethod]
    public async Task ServiceGroup_CreateReadDelete()
    {
        await CreateByApiAsync(Participant);
        var metadata = XDocument.Parse(await Host.Client.GetStringAsync(Path(Participant, Invoice)));
        Assert.AreEqual("https://ap.example.org/as4", metadata.Descendants(SmpNamespaces.Wsa + "Address").Single().Value);

        // a second PUT keeps the service group, its owner and its custom properties
        await AssertStatusAsync(HttpStatusCode.NoContent, await AsUserAsync(HttpMethod.Put, Path(Participant) + "/customproperties/public/color", "blue"));
        await AssertStatusAsync(HttpStatusCode.OK, await AsUserAsync(HttpMethod.Put, Path(Participant), ServiceGroupXml(Participant)));
        Assert.AreEqual("blue", await Host.Client.GetStringAsync(Path(Participant) + "/customproperties/color"));

        await AssertStatusAsync(HttpStatusCode.OK, await AsUserAsync(HttpMethod.Delete, Path(Participant)));
        await AssertStatusAsync(HttpStatusCode.NotFound, await Host.Client.GetAsync(Path(Participant)));
        await AssertStatusAsync(HttpStatusCode.NotFound, await AsUserAsync(HttpMethod.Delete, Path(Participant)));
    }

    [TestMethod]
    public async Task ServiceGroup_DeleteNotFoundOk()
    {
        var host = await StartAsync(new() { ["Smp:Rest:DeleteNotFoundOk"] = "true" });
        await AssertStatusAsync(HttpStatusCode.NoContent, await SendAsync(HttpMethod.Delete, Path(Participant), Basic(UserName), host: host));
    }

    [TestMethod]
    public async Task ServiceGroup_IdsMustMatchAndBeValid()
    {
        var other = new ParticipantIdentifier("iso6523-actorid-upis", "9915:other");
        await AssertStatusAsync(HttpStatusCode.BadRequest, await AsUserAsync(HttpMethod.Put, Path(Participant), ServiceGroupXml(other)));
        await AssertStatusAsync(HttpStatusCode.BadRequest, await AsUserAsync(HttpMethod.Put, "/unknown-scheme::x", ServiceGroupXml(Participant)));
        await AssertStatusAsync(HttpStatusCode.BadRequest, await AsUserAsync(HttpMethod.Put, Path(Participant), "<not-xml"));
        await AssertStatusAsync(HttpStatusCode.BadRequest, await AsUserAsync(HttpMethod.Put, Path(Participant), string.Empty));
        await AssertStatusAsync(HttpStatusCode.BadRequest, await AsUserAsync(HttpMethod.Put, Path(Participant), "<ServiceGroup xmlns=\"urn:other\"/>"));
    }

    [TestMethod]
    public async Task ServiceGroup_IdentifiersGoThroughTheFactory()
    {
        // the Peppol factory makes the scheme and the value lower case
        var upper = new ParticipantIdentifier("iso6523-actorid-upis", "9915:UPPER");
        await AssertStatusAsync(HttpStatusCode.OK, await AsUserAsync(HttpMethod.Put, Path(upper), ServiceGroupXml(upper)));
        Assert.IsNotNull(await Host.Get<ServiceGroupManager>().GetAsync(new ParticipantIdentifier("iso6523-actorid-upis", "9915:upper")));
    }

    [TestMethod]
    public async Task OtherUsers_AreRefused()
    {
        await CreateByApiAsync(Participant);
        await CreateUserAsync(Host, "other@example.org");
        var other = Basic("other@example.org");
        await AssertStatusAsync(HttpStatusCode.Forbidden, await SendAsync(HttpMethod.Put, Path(Participant), other, ServiceGroupXml(Participant)));
        await AssertStatusAsync(HttpStatusCode.Forbidden, await SendAsync(HttpMethod.Delete, Path(Participant), other));
        await AssertStatusAsync(HttpStatusCode.Forbidden, await SendAsync(HttpMethod.Put, Path(Participant, Invoice), other, ServiceMetadataXml(Participant, Invoice)));
        await AssertStatusAsync(HttpStatusCode.Forbidden, await SendAsync(HttpMethod.Delete, Path(Participant, Invoice), other));
        await AssertStatusAsync(HttpStatusCode.Forbidden, await SendAsync(HttpMethod.Put, Path(Participant) + "/customproperties/public/x", other, "y"));

        // an administrator is not the owner either (as phoss-SMP)
        await AssertStatusAsync(HttpStatusCode.Forbidden, await AsAdminAsync(HttpMethod.Delete, Path(Participant)));
        Assert.IsNotNull(await Host.Get<ServiceGroupManager>().GetAsync(Participant));
    }

    [TestMethod]
    public async Task ServiceMetadata_ReplaceDeleteAndRedirect()
    {
        await CreateByApiAsync(Participant);
        await AssertStatusAsync(
            HttpStatusCode.OK,
            await AsUserAsync(HttpMethod.Put, Path(Participant, Invoice), ServiceMetadataXml(Participant, Invoice, EndpointXml("https://new.example.org/as4"))));
        var metadata = XDocument.Parse(await Host.Client.GetStringAsync(Path(Participant, Invoice)));
        Assert.AreEqual("https://new.example.org/as4", metadata.Descendants(SmpNamespaces.Wsa + "Address").Single().Value);

        // two endpoints of one transport profile without overlap are fine, overlapping ones are not
        await AssertStatusAsync(
            HttpStatusCode.BadRequest,
            await AsUserAsync(HttpMethod.Put, Path(Participant, Invoice), ServiceMetadataXml(Participant, Invoice, EndpointXml("https://a.example.org"), EndpointXml("https://b.example.org"))));
        await AssertStatusAsync(
            HttpStatusCode.OK,
            await AsUserAsync(
                HttpMethod.Put,
                Path(Participant, Invoice),
                ServiceMetadataXml(
                    Participant,
                    Invoice,
                    EndpointXml("https://a.example.org", expiration: "2098-12-31T00:00:00Z"),
                    EndpointXml("https://b.example.org", activation: "2099-01-01T00:00:00Z"))));

        // the document type of the path must be that of the body
        await AssertStatusAsync(HttpStatusCode.BadRequest, await AsUserAsync(HttpMethod.Put, Path(Participant, SmpXmlTests.Redirected), ServiceMetadataXml(Participant, Invoice)));

        await AssertStatusAsync(HttpStatusCode.OK, await AsUserAsync(HttpMethod.Put, Path(Participant, SmpXmlTests.Redirected), RedirectXml("https://other-smp.example.org/x")));
        var redirect = XDocument.Parse(await Host.Client.GetStringAsync(Path(Participant, SmpXmlTests.Redirected)));
        Assert.AreEqual("https://other-smp.example.org/x", redirect.Descendants(Smp + "Redirect").Single().Attribute("href")!.Value);

        await AssertStatusAsync(HttpStatusCode.OK, await AsUserAsync(HttpMethod.Delete, Path(Participant, Invoice)));
        await AssertStatusAsync(HttpStatusCode.NotFound, await Host.Client.GetAsync(Path(Participant, Invoice)));
        await AssertStatusAsync(HttpStatusCode.OK, await AsUserAsync(HttpMethod.Delete, Path(Participant, SmpXmlTests.Redirected)));
        await AssertStatusAsync(HttpStatusCode.NotFound, await AsUserAsync(HttpMethod.Delete, Path(Participant, SmpXmlTests.Redirected)));
    }

    [TestMethod]
    public async Task ServiceMetadata_EndpointsAndRedirectReplaceEachOther()
    {
        await CreateByApiAsync(Participant);
        await AssertStatusAsync(HttpStatusCode.OK, await AsUserAsync(HttpMethod.Put, Path(Participant, Invoice), RedirectXml("https://other-smp.example.org/x")));
        var answer = XDocument.Parse(await Host.Client.GetStringAsync(Path(Participant, Invoice)));
        Assert.AreEqual(1, answer.Descendants(Smp + "Redirect").Count());
        Assert.IsNull(await Host.Get<ServiceInformationManager>().GetAsync(Participant, Invoice));

        await AssertStatusAsync(HttpStatusCode.OK, await AsUserAsync(HttpMethod.Put, Path(Participant, Invoice), ServiceMetadataXml(Participant, Invoice)));
        answer = XDocument.Parse(await Host.Client.GetStringAsync(Path(Participant, Invoice)));
        Assert.AreEqual(0, answer.Descendants(Smp + "Redirect").Count());
        Assert.AreEqual(1, answer.Descendants(Smp + "Endpoint").Count());

        await AsUserAsync(HttpMethod.Put, Path(Participant, Invoice), RedirectXml("https://other-smp.example.org/x"));
        await AssertStatusAsync(HttpStatusCode.OK, await AsUserAsync(HttpMethod.Put, Path(Participant, Invoice, Billing), EndpointXml()));
        Assert.IsNull(await Host.Get<RedirectManager>().GetAsync(Participant, Invoice));
    }

    [TestMethod]
    public async Task ServiceMetadata_ConcurrentRedirectAndEndpointsLeaveOne()
    {
        await CreateByApiAsync(Participant);
        var second = await StartAsync();
        for (var i = 0; i < 8; i++)
        {
            await Task.WhenAll(
                AsUserAsync(HttpMethod.Put, Path(Participant, Invoice), RedirectXml("https://other-smp.example.org/x")),
                SendAsync(HttpMethod.Put, Path(Participant, Invoice), Basic(UserName), ServiceMetadataXml(Participant, Invoice), host: second));
            var hasRedirect = await Host.Get<RedirectManager>().GetAsync(Participant, Invoice) is not null;
            var hasEndpoints = await Host.Get<ServiceInformationManager>().GetAsync(Participant, Invoice) is not null;
            Assert.IsTrue(hasRedirect ^ hasEndpoints, $"round {i}: redirect {hasRedirect}, endpoints {hasEndpoints}");
        }
    }

    [TestMethod]
    public async Task Endpoint_PutAndProcessDelete()
    {
        await CreateByApiAsync(Participant);
        // an endpoint overlapping one of the same transport profile is refused (as phoss-SMP)
        await AssertStatusAsync(
            HttpStatusCode.BadRequest,
            await AsUserAsync(HttpMethod.Put, Path(Participant, Invoice, Billing), EndpointXml("https://single.example.org/as4", expiration: "2020-01-01T00:00:00Z")));

        // what the PUT of the whole metadata refuses by its schema
        var noUrl = "<Endpoint xmlns=\"http://busdox.org/serviceMetadata/publishing/1.0/\" transportProfile=\"peppol-transport-as4-v2_0\"/>";
        await AssertStatusAsync(HttpStatusCode.BadRequest, await AsUserAsync(HttpMethod.Put, Path(Participant, Invoice, new("cenbii-procid-ubl", "urn:example:bad")), noUrl));
        await AssertStatusAsync(
            HttpStatusCode.BadRequest,
            await AsUserAsync(HttpMethod.Put, Path(Participant, Invoice, new("cenbii-procid-ubl", "urn:example:bad")), EndpointXml(certificate: string.Empty)));

        // a new process of an existing document type
        var other = new ProcessIdentifier("cenbii-procid-ubl", "urn:example:other");
        await AssertStatusAsync(HttpStatusCode.OK, await AsUserAsync(HttpMethod.Put, Path(Participant, Invoice, other), EndpointXml()));
        Assert.AreEqual(2, XDocument.Parse(await Host.Client.GetStringAsync(Path(Participant, Invoice))).Descendants(Smp + "Process").Count());

        await AssertStatusAsync(HttpStatusCode.OK, await AsUserAsync(HttpMethod.Delete, Path(Participant, Invoice, other)));
        await AssertStatusAsync(HttpStatusCode.NotFound, await AsUserAsync(HttpMethod.Delete, Path(Participant, Invoice, other)));
        Assert.AreEqual(1, XDocument.Parse(await Host.Client.GetStringAsync(Path(Participant, Invoice))).Descendants(Smp + "Process").Count());

        await AssertStatusAsync(HttpStatusCode.OK, await AsUserAsync(HttpMethod.Delete, Path(Participant) + "/services"));
        await AssertStatusAsync(HttpStatusCode.NotFound, await Host.Client.GetAsync(Path(Participant, Invoice)));
    }

    [TestMethod]
    public async Task WritableApiDisabled_Is412BeforeAuthentication()
    {
        await SetSettingsAsync(s => s with { RestWritableApiDisabled = true });
        await AssertStatusAsync(HttpStatusCode.PreconditionFailed, await SendAsync(HttpMethod.Put, Path(Participant), null, ServiceGroupXml(Participant)));
        await AssertStatusAsync(HttpStatusCode.PreconditionFailed, await AsUserAsync(HttpMethod.Put, Path(Participant), ServiceGroupXml(Participant)));
        await SetSettingsAsync(s => s with { RestWritableApiDisabled = false });
        await AssertStatusAsync(HttpStatusCode.OK, await AsUserAsync(HttpMethod.Put, Path(Participant), ServiceGroupXml(Participant)));
    }

    [TestMethod]
    public async Task ReadOnlyNode_HasNoManagementApi()
    {
        await CreateByApiAsync(Participant);
        await AsUserAsync(HttpMethod.Put, Path(Participant) + "/customproperties/public/color", "blue");
        var host = await StartAsync(new() { ["Smp:ReadOnly"] = "true" });
        Assert.AreNotEqual(HttpStatusCode.OK, (await SendAsync(HttpMethod.Delete, Path(Participant), Basic(UserName), host: host)).StatusCode);
        Assert.AreNotEqual(HttpStatusCode.OK, (await SendAsync(HttpMethod.Get, "/accesspoint/list", Basic(AdminName), host: host)).StatusCode);
        Assert.IsNotNull(await Host.Get<ServiceGroupManager>().GetAsync(Participant));
        Assert.AreEqual("blue", await host.Client.GetStringAsync(Path(Participant) + "/customproperties/color"));
        await AssertStatusAsync(HttpStatusCode.OK, await host.Client.GetAsync(Path(Participant, Invoice)));
    }

    [TestMethod]
    public async Task ReferenceListAndIds()
    {
        await CreateByApiAsync(Participant);
        var list = await AsUserAsync(HttpMethod.Get, "/list/" + UserName);
        await AssertStatusAsync(HttpStatusCode.OK, list);
        StringAssert.Contains(await list.Content.ReadAsStringAsync(), SmpUrlCoder.EncodeIdentifier(Participant));
        await AssertStatusAsync(HttpStatusCode.Forbidden, await AsUserAsync(HttpMethod.Get, "/list/" + AdminName));

        var ids = XDocument.Parse(await (await AsUserAsync(HttpMethod.Get, "/servicegroupids/all")).Content.ReadAsStringAsync());
        Assert.AreEqual("1", ids.Root!.Attribute("count")!.Value);
    }

    [TestMethod]
    public async Task CustomProperties()
    {
        await CreateByApiAsync(Participant);
        var path = Path(Participant) + "/customproperties";
        await AssertStatusAsync(HttpStatusCode.NoContent, await AsUserAsync(HttpMethod.Put, path + "/public/color", "blue"));
        await AssertStatusAsync(HttpStatusCode.NoContent, await AsUserAsync(HttpMethod.Put, path + "/private/secret", "42"));
        await AssertStatusAsync(HttpStatusCode.BadRequest, await AsUserAsync(HttpMethod.Put, path + "/other/x", "1"));
        await AssertStatusAsync(HttpStatusCode.BadRequest, await AsUserAsync(HttpMethod.Put, path + "/public/hr.oib", "123"));
        await AssertStatusAsync(HttpStatusCode.NoContent, await AsUserAsync(HttpMethod.Put, path + "/public/hr.oib", "12345678901"));

        // anonymous readers see only public properties, the owner all
        var anonymous = XDocument.Parse(await Host.Client.GetStringAsync(path));
        Assert.AreEqual(2, anonymous.Root!.Elements().Count());
        await AssertStatusAsync(HttpStatusCode.NotFound, await Host.Client.GetAsync(path + "/secret"));
        var owner = XDocument.Parse(await (await AsUserAsync(HttpMethod.Get, path)).Content.ReadAsStringAsync());
        Assert.AreEqual(3, owner.Root!.Elements().Count());
        Assert.AreEqual("42", await (await AsUserAsync(HttpMethod.Get, path + "/secret")).Content.ReadAsStringAsync());

        await AssertStatusAsync(HttpStatusCode.NoContent, await AsUserAsync(HttpMethod.Delete, path + "/color"));
        await AssertStatusAsync(HttpStatusCode.NotFound, await AsUserAsync(HttpMethod.Delete, path + "/color"));

        // PUT of all replaces them
        await AssertStatusAsync(
            HttpStatusCode.NoContent,
            await AsUserAsync(HttpMethod.Put, path, "<customproperties><customproperty type=\"public\" name=\"a\" value=\"1\"/></customproperties>"));
        Assert.AreEqual(1, XDocument.Parse(await (await AsUserAsync(HttpMethod.Get, path)).Content.ReadAsStringAsync()).Root!.Elements().Count());

        // a character XML can not hold would break every later answer with the property
        await AssertStatusAsync(HttpStatusCode.BadRequest, await AsUserAsync(HttpMethod.Put, path + "/public/x", "a\u0001b"));
        await AssertStatusAsync(HttpStatusCode.BadRequest, await AsUserAsync(HttpMethod.Put, path + "/public/x", "a\uFFFEb"));

        // another root is refused, it does not delete the properties
        await AssertStatusAsync(HttpStatusCode.BadRequest, await AsUserAsync(HttpMethod.Put, path, "<properties/>"));
        await AssertStatusAsync(HttpStatusCode.BadRequest, await AsUserAsync(HttpMethod.Put, path, "<customproperties xmlns=\"urn:x\"/>"));

        var deleted = await AsUserAsync(HttpMethod.Delete, path);
        await AssertStatusAsync(HttpStatusCode.OK, deleted);
        Assert.AreEqual("1", await deleted.Content.ReadAsStringAsync());
    }

    [TestMethod]
    public async Task BusinessCard_OnlyWithTheDirectoryIntegration()
    {
        await CreateByApiAsync(Participant);
        var card = $"""
            <BusinessCard xmlns="http://www.peppol.eu/schema/pd/businesscard/20180621/">
              <ParticipantIdentifier scheme="{Participant.Scheme}">{Participant.Value}</ParticipantIdentifier>
              <BusinessEntity>
                <Name>Example Ltd.</Name>
                <CountryCode>CZ</CountryCode>
              </BusinessEntity>
            </BusinessCard>
            """;
        await SetSettingsAsync(s => s with { DirectoryIntegrationEnabled = false });
        await AssertStatusAsync(HttpStatusCode.PreconditionFailed, await AsUserAsync(HttpMethod.Put, "/businesscard" + Path(Participant), card));
        await SetSettingsAsync(s => s with { DirectoryIntegrationEnabled = true, DirectoryIntegrationAutoUpdate = false });
        await AssertStatusAsync(HttpStatusCode.OK, await AsUserAsync(HttpMethod.Put, "/businesscard" + Path(Participant), card));
        StringAssert.Contains(await Host.Client.GetStringAsync("/businesscard" + Path(Participant)), "Example Ltd.");

        await CreateUserAsync(Host, "other@example.org");
        await AssertStatusAsync(HttpStatusCode.Forbidden, await SendAsync(HttpMethod.Delete, "/businesscard" + Path(Participant), Basic("other@example.org")));
        await AssertStatusAsync(HttpStatusCode.OK, await AsUserAsync(HttpMethod.Delete, "/businesscard" + Path(Participant)));
        await AssertStatusAsync(HttpStatusCode.NotFound, await AsUserAsync(HttpMethod.Delete, "/businesscard" + Path(Participant)));
    }

    [TestMethod]
    public async Task HealthEndpoints()
    {
        Assert.AreEqual("pong", await Host.Client.GetStringAsync("/ping"));
        Assert.AreEqual("{\n  \"ready\": true\n}", (await Host.Client.GetStringAsync("/smp-ready")).ReplaceLineEndings("\n"));
        StringAssert.Contains(await Host.Client.GetStringAsync("/smp-status/"), "\"status.enabled\": false");

        var host = await StartAsync(new() { ["Smp:StatusEnabled"] = "true" });
        var status = await host.Client.GetStringAsync("/smp-status/");
        StringAssert.Contains(status, "\"smp.backend\": \"postgresql\"");
        StringAssert.Contains(status, "\"smp.certificate.configuration-valid\": true");
        StringAssert.Contains(status, "smp.certificate.notafter");

        host = await StartAsync(new()
        {
            ["Smp:StatusEnabled"] = "true",
            ["Smp:StatusShowCertificateDates"] = "false",
            ["Smp:ReadOnly"] = "true",
            ["Smp:Rest:RemoteQueryEnabled"] = "true",
            ["Smp:Rest:LogExceptions"] = "true",
            ["Smp:Sml:SmpId"] = "MY-SMP",
            ["Smp:HttpProxy:Address"] = "http://proxy.example.org:8080",
            ["Smp:Appearance:TestVersion"] = "true",
            ["Smp:Administration:TwoFactorEnabled"] = "false",
            ["Smp:Administration:ContentSecurity:ReportingEnabled"] = "true",
        });
        var json = System.Text.Json.Nodes.JsonNode.Parse(await host.Client.GetStringAsync("/smp-status/"))!.AsObject();
        Assert.IsFalse(json.ContainsKey("smp.certificate.notafter"));
        Assert.AreEqual("test", (string?)json["smp.mode"]);
        Assert.AreEqual("MY-SMP", (string?)json["smp.id"]);
        Assert.AreEqual("Xena.Smp", (string?)json["smp.application"]);
        foreach (var (name, expected) in new[]
        {
            ("smp.writable-rest-api.enabled", false), ("smp.rest-remote-query-api.enabled", true), ("smp.rest.log-exceptions", true), ("smp.totp.enabled", false), ("proxy.https.configured", true),
            ("proxy.username.configured", false), ("csp.enabled", true), ("csp.reporting.only", false), ("csp.reporting.enabled", true), ("global.production", false),
        })
        {
            Assert.AreEqual(expected, (bool)json[name]!, name);
        }
    }

    [TestMethod]
    public async Task Ready_FalseWithoutTheDatabase()
    {
        var host = await SmpTestHost.StartAsync("Host=localhost;Port=1;Username=x;Password=y;Database=x;Timeout=2");
        await using (host)
        {
            var response = await host.Client.GetAsync("/smp-ready");
            await AssertStatusAsync(HttpStatusCode.ServiceUnavailable, response);
            StringAssert.Contains(await response.Content.ReadAsStringAsync(), "false");
        }
    }

    [TestMethod]
    public async Task ReadBody_RaisesTheServerLimit()
    {
        var context = new Microsoft.AspNetCore.Http.DefaultHttpContext();
        var limit = new BodySizeFeature();
        context.Features.Set<Microsoft.AspNetCore.Http.Features.IHttpMaxRequestBodySizeFeature>(limit);
        context.Request.Body = new MemoryStream([1, 2, 3]);
        Assert.HasCount(3, await Server.Rest.SmpRestIo.ReadBodyAsync(context, 512L * 1024 * 1024));
        Assert.AreEqual(512L * 1024 * 1024, limit.MaxRequestBodySize);
        await Assert.ThrowsExactlyAsync<Xena.Smp.SmpBadRequestException>(() =>
        {
            context.Request.Body = new MemoryStream([1, 2, 3]);
            return Server.Rest.SmpRestIo.ReadBodyAsync(context, 2);
        });
    }

    private sealed class BodySizeFeature : Microsoft.AspNetCore.Http.Features.IHttpMaxRequestBodySizeFeature
    {
        public bool IsReadOnly => false;

        public long? MaxRequestBodySize { get; set; } = 30_000_000;
    }

    [TestMethod]
    public async Task DeeplyNestedXml_IsRefused()
    {
        const int depth = 50_000;
        var body = ServiceGroupXml(Participant).Replace(
            "</ServiceGroup>",
            "<Extension>" + string.Concat(Enumerable.Repeat("<a>", depth)) + string.Concat(Enumerable.Repeat("</a>", depth)) + "</Extension></ServiceGroup>",
            StringComparison.Ordinal);
        await AssertStatusAsync(HttpStatusCode.BadRequest, await AsUserAsync(HttpMethod.Put, Path(Participant), body));
    }

    [TestMethod]
    public async Task Bdxr2_RedirectOfAnotherDocumentTypeIsRefused()
    {
        await CreateByApiAsync(Participant);
        var host = await StartAsync(new() { ["Smp:RestType"] = "bdxr2" });
        string Body(DocumentTypeIdentifier documentType) => $"""
            <ServiceMetadata xmlns="{SmpNamespaces.Bdxr2ServiceMetadata}" xmlns:a="{SmpNamespaces.Bdxr2Aggregate}" xmlns:b="{SmpNamespaces.Bdxr2Basic}">
              <b:SMPVersionID>2.0</b:SMPVersionID>
              <b:ID schemeID="{documentType.Scheme}">{documentType.Value}</b:ID>
              <b:ParticipantID schemeID="{Participant.Scheme}">{Participant.Value}</b:ParticipantID>
              <a:ProcessMetadata><a:Redirect><b:PublisherURI>https://other-smp.example.org/x</b:PublisherURI></a:Redirect></a:ProcessMetadata>
            </ServiceMetadata>
            """;
        await AssertStatusAsync(HttpStatusCode.BadRequest, await SendAsync(HttpMethod.Put, Path(Participant, Invoice), Basic(UserName), Body(SmpXmlTests.Redirected), host: host));
        Assert.IsNotNull(await Host.Get<ServiceInformationManager>().GetAsync(Participant, Invoice));
        await AssertStatusAsync(HttpStatusCode.OK, await SendAsync(HttpMethod.Put, Path(Participant, Invoice), Basic(UserName), Body(Invoice), host: host));
    }

    [TestMethod]
    public void Overlaps_ByDate()
    {
        static SmpEndpoint E(string? from, string? to) => new(SmpEndpoint.CreateUniqueId(), "p", "https://x", Certificate)
        {
            ServiceActivation = from is null ? null : DateTimeOffset.Parse(from, System.Globalization.CultureInfo.InvariantCulture),
            ServiceExpiration = to is null ? null : DateTimeOffset.Parse(to, System.Globalization.CultureInfo.InvariantCulture),
        };
        Assert.IsTrue(Server.Rest.SmpServiceGroupApi.Overlaps(E(null, null), E("2030-01-01", null)));
        Assert.IsFalse(Server.Rest.SmpServiceGroupApi.Overlaps(E(null, "2029-12-31"), E("2030-01-01", null)));
        Assert.IsTrue(Server.Rest.SmpServiceGroupApi.Overlaps(E(null, "2030-01-01"), E("2030-01-01", null)));
    }
}
