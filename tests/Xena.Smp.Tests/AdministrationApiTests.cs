using System.Net;
using System.Text.Json.Nodes;
using System.Xml.Linq;
using Microsoft.EntityFrameworkCore;
using Xena.Smp.Data.Managers;
using Xena.Smp.Domain;
using Xena.Smp.Identifiers;
using Xena.Smp.Publishing;

namespace Xena.Smp.Tests;

[TestClass]
public sealed class AdministrationApiTests : ManagementApiTestBase
{
    private static string AccessPointXml(string url, string? certificate = null)
        => $"<accesspoint><endpointreference>{url}</endpointreference><certificate>{certificate ?? Certificate}</certificate></accesspoint>";

    [TestMethod]
    public async Task AccessPoints_OnlyForAdministrators()
    {
        await AssertStatusAsync(HttpStatusCode.Forbidden, await AsUserAsync(HttpMethod.Get, "/accesspoint/list"));
        await AssertStatusAsync(HttpStatusCode.Forbidden, await AsUserAsync(HttpMethod.Put, "/accesspoint/name/main", AccessPointXml("https://ap.example.org/as4")));

        var created = await AsAdminAsync(HttpMethod.Put, "/accesspoint/name/main", AccessPointXml("https://ap.example.org/as4"));
        await AssertStatusAsync(HttpStatusCode.OK, created);
        Assert.AreEqual("main", XDocument.Parse(await created.Content.ReadAsStringAsync()).Root!.Element("name")!.Value);
        await AssertStatusAsync(HttpStatusCode.OK, await AsAdminAsync(HttpMethod.Put, "/accesspoint/name/main", AccessPointXml("https://ap2.example.org/as4")));

        var list = XDocument.Parse(await (await AsAdminAsync(HttpMethod.Get, "/accesspoint/list")).Content.ReadAsStringAsync());
        Assert.AreEqual("1", list.Root!.Attribute("count")!.Value);
        var one = XDocument.Parse(await (await AsAdminAsync(HttpMethod.Get, "/accesspoint/name/main")).Content.ReadAsStringAsync());
        Assert.AreEqual("https://ap2.example.org/as4", one.Root!.Element("endpointreference")!.Value);

        await AssertStatusAsync(HttpStatusCode.BadRequest, await AsAdminAsync(HttpMethod.Put, "/accesspoint/name/bad", "<accesspoint><certificate>x</certificate></accesspoint>"));
        await AssertStatusAsync(HttpStatusCode.BadRequest, await AsAdminAsync(HttpMethod.Put, "/accesspoint/name/bad", AccessPointXml("not a url")));
        await AssertStatusAsync(HttpStatusCode.BadRequest, await AsAdminAsync(HttpMethod.Put, "/accesspoint/name/bad", AccessPointXml("https://ap.example.org", "abc")));
        await AssertStatusAsync(HttpStatusCode.NotFound, await AsAdminAsync(HttpMethod.Get, "/accesspoint/name/none"));
        await AssertStatusAsync(HttpStatusCode.OK, await AsAdminAsync(HttpMethod.Delete, "/accesspoint/name/main"));
        await AssertStatusAsync(HttpStatusCode.NotFound, await AsAdminAsync(HttpMethod.Delete, "/accesspoint/name/main"));
    }

    [TestMethod]
    public async Task AccessPoints_ReferencedAndAdopted()
    {
        await AssertStatusAsync(HttpStatusCode.OK, await AsAdminAsync(HttpMethod.Put, "/accesspoint/name/main", AccessPointXml("https://ap.example.org/as4")));
        await AssertStatusAsync(HttpStatusCode.OK, await AsUserAsync(HttpMethod.Put, Path(Participant), ServiceGroupXml(Participant)));

        // an endpoint referencing an Access Point takes its URL and certificate
        await AssertStatusAsync(
            HttpStatusCode.BadRequest,
            await AsUserAsync(HttpMethod.Put, Path(Participant, Invoice), ServiceMetadataXml(Participant, Invoice, EndpointXml("accesspoint:main"))));
        await AssertStatusAsync(
            HttpStatusCode.BadRequest,
            await AsUserAsync(HttpMethod.Put, Path(Participant, Invoice), ServiceMetadataXml(Participant, Invoice, EndpointXml("accesspoint:none", certificate: string.Empty))));
        await AssertStatusAsync(
            HttpStatusCode.OK,
            await AsUserAsync(HttpMethod.Put, Path(Participant, Invoice), ServiceMetadataXml(Participant, Invoice, EndpointXml("accesspoint:main", certificate: string.Empty))));
        var metadata = XDocument.Parse(await Host.Client.GetStringAsync(Path(Participant, Invoice)));
        Assert.AreEqual("https://ap.example.org/as4", metadata.Descendants(SmpNamespaces.Wsa + "Address").Single().Value);
        await AssertStatusAsync(HttpStatusCode.PreconditionFailed, await AsAdminAsync(HttpMethod.Delete, "/accesspoint/name/main"));

        // a change of the Access Point changes the endpoint
        await AssertStatusAsync(HttpStatusCode.OK, await AsAdminAsync(HttpMethod.Put, "/accesspoint/name/main", AccessPointXml("https://moved.example.org/as4")));
        metadata = XDocument.Parse(await Host.Client.GetStringAsync(Path(Participant, Invoice)));
        Assert.AreEqual("https://moved.example.org/as4", metadata.Descendants(SmpNamespaces.Wsa + "Address").Single().Value);

        // endpoints of the same URL and certificate adopt an Access Point
        var other = new ParticipantIdentifier("iso6523-actorid-upis", "9915:direct");
        await CreateByApiAsync(other, url: "https://moved.example.org/as4");
        await AssertStatusAsync(HttpStatusCode.OK, await AsAdminAsync(HttpMethod.Put, "/accesspoint/name/second", AccessPointXml("https://moved.example.org/as4")));
        var adopted = await AsAdminAsync(HttpMethod.Post, "/accesspoint/name/second/use-for-matching-endpoints");
        await AssertStatusAsync(HttpStatusCode.OK, adopted);
        
        // only endpoints without an Access Point (as the fork of phoss-SMP)
        Assert.AreEqual("1", XDocument.Parse(await adopted.Content.ReadAsStringAsync()).Root!.Attribute("changedendpoints")!.Value);
        await AssertStatusAsync(HttpStatusCode.PreconditionFailed, await AsAdminAsync(HttpMethod.Delete, "/accesspoint/name/second"));
    }

    [TestMethod]
    public async Task BulkChange_Url()
    {
        await CreateByApiAsync(Participant, url: "https://old.example.org/as4");
        var body = new JsonObject { ["oldURL"] = "https://old.example.org/as4", ["newURL"] = "https://new.example.org/as4" }.ToJsonString();
        await AssertStatusAsync(HttpStatusCode.Forbidden, await AsUserAsync(HttpMethod.Post, "/endpoints/url/bulk-change?wait=true", body, "application/json"));
        await AssertStatusAsync(
            HttpStatusCode.BadRequest,
            await AsAdminAsync(HttpMethod.Post, "/endpoints/url/bulk-change?wait=true", "{\"oldURL\":\"https://old.example.org/as4\",\"newURL\":\"not a url\"}", "application/json"));

        var response = await AsAdminAsync(HttpMethod.Post, "/endpoints/url/bulk-change?wait=true", body, "application/json");
        await AssertStatusAsync(HttpStatusCode.OK, response);
        Assert.AreEqual(1, JsonNode.Parse(await response.Content.ReadAsStringAsync())!["endpointsChanged"]!.GetValue<int>());
        var metadata = XDocument.Parse(await Host.Client.GetStringAsync(Path(Participant, Invoice)));
        Assert.AreEqual("https://new.example.org/as4", metadata.Descendants(SmpNamespaces.Wsa + "Address").Single().Value);

        // without wait it answers at once and works in the background
        var back = new JsonObject { ["oldURL"] = "https://new.example.org/as4", ["newURL"] = "https://old.example.org/as4" }.ToJsonString();
        await AssertStatusAsync(HttpStatusCode.Accepted, await AsAdminAsync(HttpMethod.Post, "/endpoints/url/bulk-change", back, "application/json"));
        for (var i = 0; i < 100 && !(await Host.Client.GetStringAsync(Path(Participant, Invoice))).Contains("https://old.example.org/as4", StringComparison.Ordinal); i++)
        {
            await Task.Delay(100);
        }

        StringAssert.Contains(await Host.Client.GetStringAsync(Path(Participant, Invoice)), "https://old.example.org/as4");

        // the audit of the background change names the administrator
        var users = new List<string>();
        for (var i = 0; i < 100 && users.Count < 2; i++)
        {
            await Task.Delay(50);
            await using var db = await Db.OpenAsync();
            users = db.AuditItems.Where(x => x.Success && x.Action!.Contains("endpoint-url")).Select(x => x.UserId).ToList();
        }

        CollectionAssert.AreEqual(new[] { AdminId, AdminId }, users);

        // what the change would refuse is refused before the 202
        foreach (var kind in new[] { "url", "technicalcontacturl" })
        {
            var tooLong = new JsonObject { ["oldURL"] = "https://old.example.org/as4", ["newURL"] = "https://new.example.org/" + new string('x', 300) }.ToJsonString();
            await AssertStatusAsync(HttpStatusCode.BadRequest, await AsAdminAsync(HttpMethod.Post, $"/endpoints/{kind}/bulk-change", tooLong, "application/json"));
        }
    }

    [TestMethod]
    public async Task BulkChange_ValidityAndCertificate()
    {
        await CreateByApiAsync(Participant);
        var validity = new JsonObject
        {
            ["documentTypeID"] = Invoice.Scheme + "::" + Invoice.Value,
            ["serviceActivationDate"] = "2030-01-01",
            ["serviceExpirationDate"] = null,
        }.ToJsonString();
        var response = await AsAdminAsync(HttpMethod.Post, "/endpoints/servicevalidity/bulk-change?wait=true", validity, "application/json");
        await AssertStatusAsync(HttpStatusCode.OK, response);
        StringAssert.Contains(await Host.Client.GetStringAsync(Path(Participant, Invoice)), "2030-01-01");

        // a value that is no date is refused, it does not remove the dates
        var wrong = "{\"documentTypeID\":\"" + Invoice.Scheme + "::" + Invoice.Value + "\",\"serviceActivationDate\":20261231}";
        await AssertStatusAsync(HttpStatusCode.BadRequest, await AsAdminAsync(HttpMethod.Post, "/endpoints/servicevalidity/bulk-change?wait=true", wrong, "application/json"));
        StringAssert.Contains(await Host.Client.GetStringAsync(Path(Participant, Invoice)), "2030-01-01");

        var ec = Convert.ToBase64String(TestKeys.Ec.RawData);
        var certificate = new JsonObject { ["oldCertificate"] = Certificate, ["newCertificate"] = ec }.ToJsonString();
        response = await AsAdminAsync(HttpMethod.Post, "/endpoints/certificate/bulk-change?wait=true", certificate, "application/json");
        await AssertStatusAsync(HttpStatusCode.OK, response);
        Assert.AreEqual(1, JsonNode.Parse(await response.Content.ReadAsStringAsync())!["endpointsChanged"]!.GetValue<int>());
        StringAssert.Contains(await Host.Client.GetStringAsync(Path(Participant, Invoice)), ec[..40]);
    }

    [TestMethod]
    public async Task Exchange_RoundTripIntoAnotherDatabase()
    {
        await CreateByApiAsync(Participant);
        await AsUserAsync(HttpMethod.Put, Path(Participant) + "/customproperties/public/color", "blue");
        await AsUserAsync(HttpMethod.Put, Path(Participant, SmpXmlTests.Redirected), RedirectXml("https://other-smp.example.org/x"));
        await SetSettingsAsync(s => s with { DirectoryIntegrationAutoUpdate = false });
        await AsUserAsync(HttpMethod.Put, "/businesscard" + Path(Participant), $"""
            <BusinessCard xmlns="http://www.peppol.eu/schema/pd/businesscard/20180621/">
              <ParticipantIdentifier scheme="{Participant.Scheme}">{Participant.Value}</ParticipantIdentifier>
              <BusinessEntity><Name>Example Ltd.</Name><CountryCode>CZ</CountryCode></BusinessEntity>
            </BusinessCard>
            """);

        await AssertStatusAsync(HttpStatusCode.Forbidden, await AsUserAsync(HttpMethod.Get, "/exchange/export/all/xml/v1"));
        var export = await (await AsAdminAsync(HttpMethod.Get, "/exchange/export/all/xml/v1")).Content.ReadAsStringAsync();
        var root = XDocument.Parse(export).Root!;
        Assert.AreEqual("smp-data", root.Name.LocalName);
        Assert.AreEqual(1, root.Elements("servicegroup").Count());
        Assert.AreEqual(1, root.Elements("businesscard").Count());

        // the owner may export their own, nobody else's
        await AssertStatusAsync(HttpStatusCode.OK, await AsUserAsync(HttpMethod.Get, "/exchange/export/byowner/" + UserName + "/xml/v1"));
        await AssertStatusAsync(HttpStatusCode.Forbidden, await AsUserAsync(HttpMethod.Get, "/exchange/export/byowner/" + AdminName + "/xml/v1"));
        await AssertStatusAsync(HttpStatusCode.OK, await AsUserAsync(HttpMethod.Get, "/exchange/export/specific/" + SmpUrlCoder.EncodeIdentifier(Participant) + "/xml/v1"));

        await using var target = await TestDatabase.CreateAsync();
        var host = await StartAsync(database: target);
        await CreateUserAsync(host, AdminName, admin: true);
        var importer = await CreateUserAsync(host, "importer@example.org", admin: true);
        await host.Get<SettingsManager>().UpdateAsync((await host.Get<SettingsManager>().GetAsync()) with { DirectoryIntegrationAutoUpdate = false });

        // a dry run reports and changes nothing
        var dry = await SendAsync(HttpMethod.Put, "/exchange/import/xml/v1/importer@example.org?dry-run=true", Basic(AdminName), export, host: host);
        await AssertStatusAsync(HttpStatusCode.OK, dry);
        Assert.IsTrue(JsonNode.Parse(await dry.Content.ReadAsStringAsync())!["settings"]!["dryRun"]!.GetValue<bool>());
        Assert.IsNull(await host.Get<ServiceGroupManager>().GetAsync(Participant));

        var result = await SendAsync(HttpMethod.Put, "/exchange/import/xml/v1/importer@example.org", Basic(AdminName), export, host: host);
        await AssertStatusAsync(HttpStatusCode.OK, result);
        var serviceGroup = await host.Get<ServiceGroupManager>().GetAsync(Participant);
        Assert.IsNotNull(serviceGroup);
        Assert.AreEqual(importer, serviceGroup.OwnerId, "the owner of another installation is unknown here");
        Assert.AreEqual("blue", await host.Client.GetStringAsync(Path(Participant) + "/customproperties/color"));
        StringAssert.Contains(await host.Client.GetStringAsync(Path(Participant, Invoice)), "https://ap.example.org/as4");
        StringAssert.Contains(await host.Client.GetStringAsync(Path(Participant, SmpXmlTests.Redirected)), "https://other-smp.example.org/x");
        StringAssert.Contains(await host.Client.GetStringAsync("/businesscard" + Path(Participant)), "Example Ltd.");

        // existing ones are kept unless overwritten
        result = await SendAsync(HttpMethod.Put, "/exchange/import/xml/v1/importer@example.org", Basic(AdminName), export, "application/xml", host);
        StringAssert.Contains(await result.Content.ReadAsStringAsync(), "already");
        result = await SendAsync(HttpMethod.Put, "/exchange/import/xml/v1/importer@example.org?overwrite-existing=true", Basic(AdminName), export, host: host);
        await AssertStatusAsync(HttpStatusCode.OK, result);
        StringAssert.Contains(await result.Content.ReadAsStringAsync(), "delete-servicegroup");
        Assert.IsNotNull(await host.Get<ServiceGroupManager>().GetAsync(Participant));
    }

    [TestMethod]
    public async Task Exchange_ImportsAPhossExport()
    {
        var phoss = """
            <?xml version="1.0" encoding="UTF-8"?>
            <smp-data version="1.0" smp-version="8.0.0">
              <servicegroup ownerid="CreatedDefaultUser" lastmoddt="2024-05-01T10:00:00.123+02:00">
                <participant scheme="iso6523-actorid-upis" value="9915:PHOSS"/>
                <customproperties>
                  <customproperty type="public" name="region" value="EU"/>
                  <customproperty type="private" name="crm" value="42"/>
                </customproperties>
                <serviceinfo servicegroupid="iso6523-actorid-upis::9915:phoss">
                  <doctypeidentifier scheme="busdox-docid-qns" value="urn:oasis:names:specification:ubl:schema:xsd:Invoice-2::Invoice##urn:cen.eu:en16931:2017::2.1"/>
                  <process>
                    <processidentifier scheme="cenbii-procid-ubl" value="urn:fdc:peppol.eu:2017:poacc:billing:01:1.0"/>
                    <endpoint id="a1b2" transportprofile="peppol-transport-as4-v2_0" endpointref="https://phoss.example.org/as4" reqblsig="false"
                              activation="2024-01-01T00:00:00Z" techcontacturl="https://phoss.example.org/contact">
                      <certificate>CERT</certificate>
                      <svcdescription>From phoss-SMP</svcdescription>
                    </endpoint>
                  </process>
                </serviceinfo>
              </servicegroup>
              <businesscard servicegroupid="iso6523-actorid-upis::9915:phoss">
                <entity id="e1" country="AT" regdate="2020-02-03">
                  <name name="Phoss GmbH" language="de"/>
                  <identifier id="i1" scheme="AT:VAT" value="ATU12345678"/>
                  <website>https://phoss.example.org</website>
                  <contact id="c1" type="support" name="Help" phone="+43 1" email="help@example.org"/>
                </entity>
              </businesscard>
            </smp-data>
            """.Replace("CERT", Certificate, StringComparison.Ordinal);
        await SetSettingsAsync(s => s with { DirectoryIntegrationAutoUpdate = false });
        var result = await AsAdminAsync(HttpMethod.Put, "/exchange/import/xml/v1/" + UserName, phoss);
        var text = await result.Content.ReadAsStringAsync();
        await AssertStatusAsync(HttpStatusCode.OK, result);

        // the participant went through the identifier factory: lower case
        var participant = new ParticipantIdentifier("iso6523-actorid-upis", "9915:phoss");
        var serviceGroup = await Host.Get<ServiceGroupManager>().GetAsync(participant);
        Assert.IsNotNull(serviceGroup, text);
        Assert.AreEqual(UserId, serviceGroup.OwnerId);
        Assert.AreEqual(2, serviceGroup.CustomProperties!.Count);
        var metadata = await Host.Client.GetStringAsync(Path(participant, Invoice));
        StringAssert.Contains(metadata, "https://phoss.example.org/as4");
        StringAssert.Contains(metadata, "From phoss-SMP");
        var card = await Host.Get<BusinessCardManager>().GetAsync(participant);
        Assert.IsNotNull(card);
        Assert.AreEqual("Phoss GmbH", card.Entities.Single().Names.Single().Name);
        Assert.AreEqual("help@example.org", card.Entities.Single().Contacts.Single().Email);

        // XML answer when asked for
        var request = new HttpRequestMessage(HttpMethod.Put, "/exchange/import/xml/v1/" + UserName + "?dry-run=true")
        {
            Content = new StringContent(phoss, System.Text.Encoding.UTF8, "application/xml"),
        };
        request.Headers.Authorization = Basic(AdminName);
        request.Headers.Accept.ParseAdd("application/xml");
        var xml = await Host.Client.SendAsync(request);
        Assert.AreEqual("importResult", XDocument.Parse(await xml.Content.ReadAsStringAsync()).Root!.Name.LocalName);
    }

    [TestMethod]
    public async Task Exchange_ImportFindsUnsavableDataBeforeItDeletes()
    {
        await CreateByApiAsync(Participant);
        await SetSettingsAsync(s => s with { DirectoryIntegrationAutoUpdate = false });
        string File(string url, string country) => $"""
            <smp-data version="1.0">
              <servicegroup ownerid="{UserId}">
                <participant scheme="{Participant.Scheme}" value="{Participant.Value}"/>
                <serviceinfo>
                  <doctypeidentifier scheme="{Invoice.Scheme}" value="{Invoice.Value}"/>
                  <process><processidentifier scheme="{Billing.Scheme}" value="{Billing.Value}"/>
                    <endpoint transportprofile="peppol-transport-as4-v2_0" endpointref="{url}"><certificate>{Certificate}</certificate></endpoint>
                  </process>
                </serviceinfo>
              </servicegroup>
              <businesscard servicegroupid="{Participant.UriEncoded}"><entity country="{country}"><name name="Example"/></entity></businesscard>
            </smp-data>
            """;
        foreach (var file in new[] { File("https://ap.example.org/" + new string('x', 300), "CZ"), File("https://new.example.org", string.Empty) })
        {
            var result = await AsAdminAsync(HttpMethod.Put, "/exchange/import/xml/v1/" + UserName + "?overwrite-existing=true", file);
            StringAssert.Contains(await result.Content.ReadAsStringAsync(), "can not be saved");
            StringAssert.Contains(await Host.Client.GetStringAsync(Path(Participant, Invoice)), "https://ap.example.org/as4");
        }

        await AsAdminAsync(HttpMethod.Put, "/exchange/import/xml/v1/" + UserName + "?overwrite-existing=true", File("https://new.example.org", "CZ"));
        StringAssert.Contains(await Host.Client.GetStringAsync(Path(Participant, Invoice)), "https://new.example.org");
    }

    [TestMethod]
    public async Task Exchange_OverwriteWithoutTheDirectoryKeepsTheBusinessCard()
    {
        await CreateByApiAsync(Participant);
        await SetSettingsAsync(s => s with { DirectoryIntegrationAutoUpdate = false });
        string File(string participant) => $"""
            <smp-data version="1.0">
              <servicegroup ownerid="{UserId}"><participant scheme="{Participant.Scheme}" value="{Participant.Value}"/></servicegroup>
              <businesscard servicegroupid="{participant}"><entity country="CZ"><name name="Example"/></entity></businesscard>
            </smp-data>
            """;
        var url = "/exchange/import/xml/v1/" + UserName + "?overwrite-existing=true";
        var unknown = await AsAdminAsync(HttpMethod.Put, url, File("iso6523-actorid-upis::9915:unknown"));
        StringAssert.Contains(await unknown.Content.ReadAsStringAsync(), "unknown Service Group");
        StringAssert.Contains(await Host.Client.GetStringAsync(Path(Participant, Invoice)), "https://ap.example.org/as4");

        await AssertStatusAsync(HttpStatusCode.OK, await AsAdminAsync(HttpMethod.Put, url, File(Participant.UriEncoded)));
        Assert.IsNotNull(await Host.Get<BusinessCardManager>().GetAsync(Participant));
        await SetSettingsAsync(s => s with { DirectoryIntegrationEnabled = false });
        var result = await AsAdminAsync(HttpMethod.Put, url, File(Participant.UriEncoded));
        StringAssert.Contains(await result.Content.ReadAsStringAsync(), "are ignored");
        Assert.IsNotNull(await Host.Get<BusinessCardManager>().GetAsync(Participant));
    }

    [TestMethod]
    public async Task Exchange_ImportRefusesEndpointsNobodyCanDeliverTo()
    {
        await CreateByApiAsync(Participant);
        foreach (var (url, certificate) in new[] { ("", Certificate), ("ftp://x", Certificate), ("https://new.example.org", ""), ("https://new.example.org", "abc") })
        {
            var file = $"""
                <smp-data version="1.0">
                  <servicegroup ownerid="{UserId}">
                    <participant scheme="{Participant.Scheme}" value="{Participant.Value}"/>
                    <serviceinfo>
                      <doctypeidentifier scheme="{Invoice.Scheme}" value="{Invoice.Value}"/>
                      <process><processidentifier scheme="{Billing.Scheme}" value="{Billing.Value}"/>
                        <endpoint transportprofile="peppol-transport-as4-v2_0" endpointref="{url}"><certificate>{certificate}</certificate></endpoint>
                      </process>
                    </serviceinfo>
                  </servicegroup>
                </smp-data>
                """;
            var result = await AsAdminAsync(HttpMethod.Put, "/exchange/import/xml/v1/" + UserName + "?overwrite-existing=true", file);
            StringAssert.Contains(await result.Content.ReadAsStringAsync(), "can not be saved");
            StringAssert.Contains(await Host.Client.GetStringAsync(Path(Participant, Invoice)), "https://ap.example.org/as4");
        }
    }

    [TestMethod]
    public async Task Exchange_ImportChecksRedirectsExtensionsOverlapsAndNames()
    {
        await SetSettingsAsync(s => s with { DirectoryIntegrationAutoUpdate = false });
        var deep = string.Concat(Enumerable.Repeat("<a>", 60)) + string.Concat(Enumerable.Repeat("</a>", 60));
        string File(string content, string card = "") => $"""
            <smp-data version="1.0">
              <servicegroup ownerid="{UserId}"><participant scheme="{Participant.Scheme}" value="{Participant.Value}"/>{content}</servicegroup>{card}
            </smp-data>
            """;
        var documentType = $"<doctypeidentifier scheme=\"{Invoice.Scheme}\" value=\"{Invoice.Value}\"/>";
        var url = "/exchange/import/xml/v1/" + UserName;
        foreach (var (file, error) in new[]
        {
            (File($"<redirect targethref=\"foo\">{documentType}</redirect>"), "invalid target URL"),
            (File($"<redirect targethref=\"https://other.example.org\">{documentType}<extension>{System.Security.SecurityElement.Escape(deep)}</extension></redirect>"), "nested deeper"),
            (File("<extension>[{\"Any\":\"&lt;a>&lt;b>&lt;/a>\"}]</extension>"), "neither XML nor JSON"),
            (File("<extension>text</extension>"), "neither XML nor JSON"),
            (File("<extension>[{\"Name\":\"\\u0001\"}]</extension>"), "neither XML nor JSON"),
            (File(string.Empty, $"<businesscard servicegroupid=\"{Participant.UriEncoded}\"><entity country=\"CZE\"><name name=\"N\"/></entity></businesscard>"), "must have 2 characters"),
            (File(string.Empty, $"<businesscard servicegroupid=\"{Participant.UriEncoded}\"><entity country=\"CZ\"><name/></entity></businesscard>"), "needs a name"),
        })
        {
            var text = await (await AsAdminAsync(HttpMethod.Put, url, file)).Content.ReadAsStringAsync();
            StringAssert.Contains(text, error);
            Assert.IsNull(await Host.Get<ServiceGroupManager>().GetAsync(Participant), text);
        }

        var endpoint = $"<endpoint transportprofile=\"peppol-transport-as4-v2_0\" endpointref=\"https://ap.example.org\"><certificate>{Certificate}</certificate></endpoint>";
        var process = $"<process><processidentifier scheme=\"{Billing.Scheme}\" value=\"{Billing.Value}\"/>{endpoint}{endpoint}</process>";
        var overlapping = await AsAdminAsync(HttpMethod.Put, url, File($"<serviceinfo>{documentType}{process}</serviceinfo>"));
        StringAssert.Contains(await overlapping.Content.ReadAsStringAsync(), "valid at the same time");
        Assert.IsNotNull(await Host.Get<ServiceInformationManager>().GetAsync(Participant, Invoice));
    }

    [TestMethod]
    public async Task Exchange_DryRunIsNeverAnImport()
    {
        var url = "/exchange/import/xml/v1/" + UserName + "?dry-run";
        string File(string value) => $"<smp-data version=\"1.0\"><servicegroup ownerid=\"x\"><participant scheme=\"{Participant.Scheme}\" value=\"{value}\"/></servicegroup></smp-data>";
        foreach (var (suffix, status) in new[] { ("", HttpStatusCode.OK), ("=1", HttpStatusCode.OK), ("=yes", HttpStatusCode.OK), ("=ture", HttpStatusCode.BadRequest) })
        {
            await AssertStatusAsync(status, await AsAdminAsync(HttpMethod.Put, url + suffix, File(Participant.Value)));
            Assert.IsNull(await Host.Get<ServiceGroupManager>().GetAsync(Participant));
        }

        // it tells what the import would fail at
        var simple = await StartAsync(new() { ["Smp:IdentifierType"] = "simple" });
        using var result = await SendAsync(HttpMethod.Put, url, Basic(AdminName), File(new string('x', 200)), host: simple);
        StringAssert.Contains(await result.Content.ReadAsStringAsync(), "can not be saved");
    }

    [TestMethod]
    public async Task Exchange_ImportIsRefusedWhileAnotherRuns()
    {
        await using (await Xena.Smp.Data.SmpClusterLock.AcquireAsync(Host.Get<Microsoft.EntityFrameworkCore.IDbContextFactory<Xena.Smp.Data.SmpDbContext>>(), Xena.Smp.Data.SmpClusterLock.ServiceGroupImport))
        {
            await AssertStatusAsync(HttpStatusCode.ServiceUnavailable, await AsAdminAsync(HttpMethod.Put, "/exchange/import/xml/v1/" + UserName, "<smp-data version=\"1.0\"/>"));
        }
    }

    [TestMethod]
    public async Task Endpoint_DateOfAnotherFormatIsRefused()
    {
        await CreateByApiAsync(Participant);
        await AssertStatusAsync(HttpStatusCode.BadRequest, await AsUserAsync(HttpMethod.Put, Path(Participant, Invoice, new("cenbii-procid-ubl", "other")), EndpointXml(activation: "05/02/2027")));
        await AssertStatusAsync(HttpStatusCode.OK, await AsUserAsync(HttpMethod.Put, Path(Participant, Invoice, new("cenbii-procid-ubl", "other")), EndpointXml(activation: "2027-02-05T00:00:00.5+01:00")));
    }

    [TestMethod]
    public async Task ServiceGroupLock_AWriteIsAskedToComeBack()
    {
        await CreateByApiAsync(Participant);
        await using var node = await SmpTestHost.StartAsync(Db.ConnectionString + ";Command Timeout=1");
        await using var other = await Db.OpenAsync();
        await using var transaction = await other.Database.BeginTransactionAsync();
        await other.Database.ExecuteSqlRawAsync("SELECT 1 FROM smp_service_group FOR UPDATE");
        await AssertStatusAsync(HttpStatusCode.ServiceUnavailable, await SendAsync(HttpMethod.Put, Path(Participant), Basic(UserName), ServiceGroupXml(Participant), host: node));
        await AssertStatusAsync(HttpStatusCode.ServiceUnavailable, await SendAsync(HttpMethod.Delete, Path(Participant, Invoice), Basic(UserName), host: node));
    }

    [TestMethod]
    public async Task Certificate_EncodedTwiceIsRefused()
    {
        await CreateByApiAsync(Participant);
        var pem = Convert.ToBase64String(System.Text.Encoding.ASCII.GetBytes(TestKeys.Rsa.ExportCertificatePem()));
        await AssertStatusAsync(HttpStatusCode.BadRequest, await AsUserAsync(HttpMethod.Put, Path(Participant, Invoice), ServiceMetadataXml(Participant, Invoice, EndpointXml(certificate: pem))));
    }

    [TestMethod]
    public async Task Redirect_NeedsAUrl()
    {
        await CreateByApiAsync(Participant);
        await AssertStatusAsync(HttpStatusCode.BadRequest, await AsUserAsync(HttpMethod.Put, Path(Participant, Invoice), RedirectXml("foo")));
        StringAssert.Contains(await Host.Client.GetStringAsync(Path(Participant, Invoice)), "https://ap.example.org/as4");
    }

    [TestMethod]
    public async Task UserNameOfThePath_IgnoresCase()
    {
        await CreateByApiAsync(Participant);
        var name = UserName.ToUpperInvariant();
        await AssertStatusAsync(HttpStatusCode.OK, await SendAsync(HttpMethod.Get, "/list/" + name, Basic(name)));
        await AssertStatusAsync(HttpStatusCode.OK, await SendAsync(HttpMethod.Get, "/exchange/export/byowner/" + name + "/xml/v1", Basic(name)));
    }

    [TestMethod]
    public async Task Extension_AsDeepAsAllowedCanBeSigned()
    {
        await CreateByApiAsync(Participant);
        async Task<HttpResponseMessage> PutAsync(int levels)
        {
            var extension = "<Extension>" + string.Concat(Enumerable.Repeat("<a xmlns=\"urn:x\">", levels)) + string.Concat(Enumerable.Repeat("</a>", levels)) + "</Extension></Endpoint>";
            return await AsUserAsync(HttpMethod.Put, Path(Participant, Invoice), ServiceMetadataXml(Participant, Invoice, EndpointXml().Replace("</Endpoint>", extension, StringComparison.Ordinal)));
        }

        var deepest = 0;
        for (var levels = 60; levels > 0; levels--)
        {
            if ((await PutAsync(levels)).IsSuccessStatusCode)
            {
                deepest = levels;
                break;
            }
        }

        // the limit of the import, so that every export can be imported
        Assert.AreEqual(SmpXmlReader.MaxExtensionDepth, deepest);
        await AssertStatusAsync(HttpStatusCode.OK, await Host.Client.GetAsync(Path(Participant, Invoice)));
    }

    [TestMethod]
    public async Task CreateCompleteServiceGroup_FailureLeavesNothing()
    {
        var groups = Host.Get<ServiceGroupManager>();
        var redirect = new SmpRedirect(Participant, Invoice, "https://other.example.org/\0", null, null, null);
        await Assert.ThrowsExactlyAsync<SmpBadRequestException>(() => groups.CreateCompleteAsync(new SmpServiceGroup(UserId, Participant), [], [redirect], null, true));
        Assert.IsNull(await groups.GetAsync(Participant));
        redirect = new SmpRedirect(Participant, Invoice, "https://other.example.org/", null, null, null);
        await groups.CreateCompleteAsync(new SmpServiceGroup(UserId, Participant), [], [redirect], null, true);
        Assert.IsNotNull(await Host.Get<RedirectManager>().GetAsync(Participant, Invoice));
    }

    [TestMethod]
    public async Task EndpointLock_BulkChangeWaitsAndAPutIsAskedToComeBack()
    {
        await CreateByApiAsync(Participant);
        await using var node = await SmpTestHost.StartAsync(Db.ConnectionString + ";Command Timeout=1");
        await using var other = new Npgsql.NpgsqlConnection(Db.ConnectionString);
        await other.OpenAsync();
        await using var transaction = await other.BeginTransactionAsync();
        await using var key = new Npgsql.NpgsqlCommand("SELECT pg_advisory_xact_lock(6369618612275998769)", other, transaction);
        await key.ExecuteNonQueryAsync();

        var manager = node.Get<ServiceInformationManager>();
        var bulk = manager.UpdateAllEndpointUrlsAsync(null, "https://ap.example.org/as4", "https://new.example.org/as4");
        var request = new HttpRequestMessage(HttpMethod.Put, Path(Participant, Invoice))
        {
            Content = new StringContent(ServiceMetadataXml(Participant, Invoice), System.Text.Encoding.UTF8, "application/xml"),
        };
        request.Headers.Authorization = Basic(UserName);
        await AssertStatusAsync(HttpStatusCode.ServiceUnavailable, await node.Client.SendAsync(request));
        Assert.IsFalse(bulk.IsCompleted);
        await transaction.CommitAsync();
        Assert.AreEqual(1, await bulk);
    }

    [TestMethod]
    public async Task ReplaceServiceGroup_FailureKeepsTheOldData()
    {
        await CreateByApiAsync(Participant);
        var groups = Host.Get<ServiceGroupManager>();
        var bad = new SmpRedirect(Participant, Invoice, "https://other.example.org/\0", null, null, null);
        await Assert.ThrowsExactlyAsync<SmpBadRequestException>(() => groups.ReplaceAsync(new SmpServiceGroup(AdminId, Participant), [], [bad], null));
        Assert.AreEqual(UserId, (await groups.GetAsync(Participant))!.OwnerId);
        Assert.IsNotNull(await Host.Get<ServiceInformationManager>().GetAsync(Participant, Invoice));
        await groups.ReplaceAsync(new SmpServiceGroup(AdminId, Participant), [], [], null);
        Assert.AreEqual(AdminId, (await groups.GetAsync(Participant))!.OwnerId);
        Assert.IsNull(await Host.Get<ServiceInformationManager>().GetAsync(Participant, Invoice));
        await AssertStatusAsync(HttpStatusCode.NotFound, await Host.Client.GetAsync(Path(Participant, Invoice)));
    }

    [TestMethod]
    public async Task BulkChange_InvalidWaitLeavesNoLock()
    {
        const string body = """{"oldURL":"https://ap.example.org/as4","newURL":"https://new.example.org"}""";
        await AssertStatusAsync(HttpStatusCode.BadRequest, await AsAdminAsync(HttpMethod.Post, "/endpoints/url/bulk-change?wait=ture", body, "application/json"));
        await AssertStatusAsync(HttpStatusCode.OK, await AsAdminAsync(HttpMethod.Post, "/endpoints/url/bulk-change?wait=true", body, "application/json"));
    }

    [TestMethod]
    public async Task BulkChange_RefusesAnUnclearServiceGroup()
    {
        foreach (var id in new[] { "\"\"", "\" \"", "5", "null" })
        {
            var body = $$"""{"serviceGroupID":{{id}},"oldURL":"https://ap.example.org/as4","newURL":"https://new.example.org"}""";
            await AssertStatusAsync(HttpStatusCode.BadRequest, await AsAdminAsync(HttpMethod.Post, "/endpoints/url/bulk-change", body, "application/json"));
        }
    }

    [TestMethod]
    public async Task Metadata_EndpointNeedsAUrlAndACertificate()
    {
        await CreateByApiAsync(Participant);
        foreach (var (endpoint, error) in new[] { (EndpointXml(url: string.Empty), "endpoint reference URL"), (EndpointXml(certificate: string.Empty), "no certificate") })
        {
            var response = await AsUserAsync(HttpMethod.Put, Path(Participant, Invoice), ServiceMetadataXml(Participant, Invoice, endpoint));
            await AssertStatusAsync(HttpStatusCode.BadRequest, response);
            StringAssert.Contains(await response.Content.ReadAsStringAsync(), error);
        }
    }

    [TestMethod]
    public async Task Exchange_ImportKeepsOneKindPerDocumentType()
    {
        var file = $"""
            <smp-data version="1.0">
              <servicegroup ownerid="x">
                <participant scheme="{Participant.Scheme}" value="{Participant.Value}"/>
                <serviceinfo>
                  <doctypeidentifier scheme="{Invoice.Scheme}" value="{Invoice.Value}"/>
                  <process><processidentifier scheme="{Billing.Scheme}" value="{Billing.Value}"/>
                    <endpoint transportprofile="peppol-transport-as4-v2_0" endpointref="https://ap.example.org/as4"><certificate>{Certificate}</certificate></endpoint>
                  </process>
                </serviceinfo>
                <redirect targethref="https://other-smp.example.org/x"><doctypeidentifier scheme="{Invoice.Scheme}" value="{Invoice.Value}"/></redirect>
              </servicegroup>
            </smp-data>
            """;
        using var result = await AsAdminAsync(HttpMethod.Put, "/exchange/import/xml/v1/" + UserName, file);
        await AssertStatusAsync(HttpStatusCode.OK, result);
        var report = await result.Content.ReadAsStringAsync();
        StringAssert.Contains(report, "is ignored because the file has a Redirect");
        Assert.DoesNotContain("Successfully created Service Information", report);
        Assert.IsNull(await Host.Get<ServiceInformationManager>().GetAsync(Participant, Invoice));
        Assert.IsNotNull(await Host.Get<RedirectManager>().GetAsync(Participant, Invoice));
        await AssertStatusAsync(HttpStatusCode.OK, await AsUserAsync(HttpMethod.Delete, Path(Participant, Invoice)));
        await AssertStatusAsync(HttpStatusCode.NotFound, await Host.Client.GetAsync(Path(Participant, Invoice)));
    }

    [TestMethod]
    public async Task Exchange_ImportRefusesWhatIsInvalid()
    {
        await AssertStatusAsync(HttpStatusCode.Forbidden, await AsUserAsync(HttpMethod.Put, "/exchange/import/xml/v1/" + UserName, "<smp-data version=\"1.0\"/>"));

        // the role is checked before the body is read
        await AssertStatusAsync(HttpStatusCode.Forbidden, await AsUserAsync(HttpMethod.Put, "/exchange/import/xml/v1/" + UserName, "<not-xml"));
        await AssertStatusAsync(HttpStatusCode.Forbidden, await AsUserAsync(HttpMethod.Post, "/endpoints/url/bulk-change", "not json", "application/json"));
        await AssertStatusAsync(HttpStatusCode.Forbidden, await AsUserAsync(HttpMethod.Put, "/accesspoint/name/x", "<not-xml"));
        await AssertStatusAsync(HttpStatusCode.BadRequest, await AsAdminAsync(HttpMethod.Put, "/exchange/import/xml/v1/" + UserName, "<smp-data version=\"9\"/>"));
        await AssertStatusAsync(HttpStatusCode.BadRequest, await AsAdminAsync(HttpMethod.Put, "/exchange/import/xml/v1/nobody", "<smp-data version=\"1.0\"/>"));

        // an invalid service group stops the whole import
        var bad = $"""
            <smp-data version="1.0">
              <servicegroup ownerid="x"><participant scheme="iso6523-actorid-upis" value="9915:good"/></servicegroup>
              <servicegroup ownerid="x"><participant scheme="iso6523-actorid-upis" value="9915:{new string('x', 200)}"/></servicegroup>
            </smp-data>
            """;
        var result = await AsAdminAsync(HttpMethod.Put, "/exchange/import/xml/v1/" + UserName, bad);
        StringAssert.Contains(await result.Content.ReadAsStringAsync(), "error");
        Assert.IsNull(await Host.Get<ServiceGroupManager>().GetAsync(new ParticipantIdentifier("iso6523-actorid-upis", "9915:good")));

        // a process twice in one service information is an error of that service group, not of the server
        var process = """<process><processidentifier scheme="cenbii-procid-ubl" value="urn:x"/></process>""";
        var twice = $"""
            <smp-data version="1.0">
              <servicegroup ownerid="x"><participant scheme="iso6523-actorid-upis" value="9915:good"/></servicegroup>
              <servicegroup ownerid="x"><participant scheme="iso6523-actorid-upis" value="9915:twice"/>
                <serviceinfo><doctypeidentifier scheme="busdox-docid-qns" value="{Invoice.Value}"/>{process}{process}</serviceinfo>
              </servicegroup>
            </smp-data>
            """;
        result = await AsAdminAsync(HttpMethod.Put, "/exchange/import/xml/v1/" + UserName, twice);
        await AssertStatusAsync(HttpStatusCode.OK, result);
        StringAssert.Contains(await result.Content.ReadAsStringAsync(), "already contained");
        Assert.IsNull(await Host.Get<ServiceGroupManager>().GetAsync(new ParticipantIdentifier("iso6523-actorid-upis", "9915:good")));
    }
}
