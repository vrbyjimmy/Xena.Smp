// Xena.Smp - .NET port of phoss-SMP (https://github.com/phax/phoss-smp). Copyright 2026-2027 Jakub Vrbata.
// Licensed under the Apache License, Version 2.0 (see LICENSE).

using System.Net;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using Xena.Smp.Data.Managers;
using Xena.Smp.Domain;
using Xena.Smp.Identifiers;
using Xena.Smp.Server;

namespace Xena.Smp.Tests;

/// <summary>The API of the administration for service groups, endpoints, redirects, business cards, Access Points and transport profiles.</summary>
[TestClass]
public class AdminServiceGroupApiTests : ManagementApiTestBase
{
    private const string As4 = "peppol-transport-as4-v2_0";

    private static readonly string Id = Uri.EscapeDataString(Participant.UriEncoded);
    private static readonly string DocumentType = Uri.EscapeDataString(Invoice.UriEncoded);
    private static readonly string Process = Uri.EscapeDataString(Billing.UriEncoded);

    private readonly FakePeppolNetwork _network = new();

    internal override void ConfigureHost(IServiceCollection services)
        => services.AddSingleton(p => new SmpOutboundHttp(p.GetRequiredService<SmpSigningKey>(), _network));

    // ---- service groups

    [TestMethod]
    public async Task ServiceGroup_IsCreatedListedChangedAndDeleted()
    {
        var admin = await AdminAsync();
        var created = await admin.CallAsync(HttpMethod.Post, "/api/service-groups", NewServiceGroup(), HttpStatusCode.Created);
        Assert.AreEqual(Participant.UriEncoded, (string?)created["participant"]!["id"]);
        Assert.AreEqual(UserName, (string?)created["ownerName"]);
        Assert.AreEqual("<x:e xmlns:x=\"urn:x\">1</x:e>", (string?)created["extension"]);
        Assert.AreEqual("12345678901", (string?)created["customProperties"]![0]!["value"]);
        await admin.RefusedAsync(HttpStatusCode.Conflict, "Conflict", HttpMethod.Post, "/api/service-groups", NewServiceGroup());

        var list = await admin.GetAsync("/api/service-groups?search=api");
        Assert.AreEqual(1, (int)list["totalCount"]!);
        Assert.IsTrue((bool)list["items"]![0]!["hasExtension"]!);
        Assert.AreEqual(0, (int)list["items"]![0]!["endpointCount"]!);
        Assert.AreEqual(0, (int)(await admin.GetAsync("/api/service-groups?search=nothing"))["totalCount"]!);

        var change = new JsonObject { ["version"] = (string)created["version"]!, ["ownerId"] = AdminId, ["extension"] = null, ["customProperties"] = new JsonArray() };
        var changed = await admin.CallAsync(HttpMethod.Put, "/api/service-group?id=" + Id, change);
        Assert.AreEqual(AdminName, (string?)changed["ownerName"]);
        Assert.IsNull(changed["extension"]);
        await admin.RefusedAsync(HttpStatusCode.Conflict, "Outdated", HttpMethod.Put, "/api/service-group?id=" + Id, change);

        await admin.CallAsync(HttpMethod.Delete, $"/api/service-group?id={Id}&deleteInSml=false", expected: HttpStatusCode.NoContent);
        await admin.RefusedAsync(HttpStatusCode.NotFound, "NotFound", HttpMethod.Get, "/api/service-group?id=" + Id);
        await admin.RefusedAsync(HttpStatusCode.NotFound, "NotFound", HttpMethod.Delete, $"/api/service-group?id={Id}&deleteInSml=false");
    }

    [TestMethod]
    public async Task ServiceGroup_TellsAllErrorsWithTheirFields()
    {
        var admin = await AdminAsync();
        var request = NewServiceGroup();
        request["participant"] = new JsonObject { ["scheme"] = "iso6523-actorid-upis", ["value"] = "iso6523-actorid-upis::9915:api" };
        request["ownerId"] = "nobody";
        request["extension"] = "<x";
        request["customProperties"] = new JsonArray(
            Property("hr.oib", "1"), Property("a b", "1"), Property("ok", "1"), Property("ok", "2"));
        CollectionAssert.AreEqual(
            new[]
            {
                "participant.value SchemeInValue", "ownerId UnknownUser", "extension InvalidExtension", "customProperties[0].value InvalidValue", "customProperties[1].name InvalidName",
                "customProperties[3].name Duplicate",
            },
            await ErrorsAsync(admin, HttpMethod.Post, "/api/service-groups", request));
        request["participant"] = new JsonObject { ["scheme"] = null, ["value"] = " " };
        CollectionAssert.IsSubsetOf(new[] { "participant.scheme Required", "participant.value Required" }, await ErrorsAsync(admin, HttpMethod.Post, "/api/service-groups", request));
        Assert.AreEqual(0, (int)(await admin.GetAsync("/api/service-groups"))["totalCount"]!);
        request = NewServiceGroup();
        foreach (var extension in new[] { "[{\"id\":\"unknown member\"}]", "[{}]", "[]" })
        {
            request["extension"] = extension;
            CollectionAssert.AreEqual(new[] { "extension InvalidExtension" }, await ErrorsAsync(admin, HttpMethod.Post, "/api/service-groups", request), extension);
        }
    }

    [TestMethod]
    public async Task TextThatXmlCanNotHold_IsRefusedAtItsField()
    {
        var admin = await AdminWithServiceGroupAsync();
        var endpoint = NewEndpoint();
        endpoint["description"] = "a\vb";
        CollectionAssert.AreEqual(new[] { "description InvalidRequest" }, await ErrorsAsync(admin, HttpMethod.Post, "/api/endpoints", endpoint));
        var request = new JsonObject { ["serviceGroupId"] = Participant.UriEncoded, ["entities"] = new JsonArray(Entity("a\vb")) };
        CollectionAssert.AreEqual(new[] { "entities[0].names[0].name InvalidRequest" }, await ErrorsAsync(admin, HttpMethod.Post, "/api/business-cards", request));
    }

    [TestMethod]
    public async Task IdentifiersTheConfigurationRefusesNow_CanStillBeOpenedAndDeleted()
    {
        var admin = await AdminAsync();
        var old = new ParticipantIdentifier("old", "Upper CASE");
        await Host.Get<ServiceGroupManager>().CreateAsync(AdminId, old);
        var id = Uri.EscapeDataString(old.UriEncoded);
        Assert.AreEqual(old.UriEncoded, (string?)(await admin.GetAsync("/api/service-group?id=" + id))["participant"]!["id"]);
        var endpoint = NewEndpoint();
        endpoint["serviceGroupId"] = old.UriEncoded;
        await admin.CallAsync(HttpMethod.Post, "/api/endpoints", endpoint, HttpStatusCode.Created);
        await admin.CallAsync(HttpMethod.Delete, $"/api/service-group?id={id}&deleteInSml=false", expected: HttpStatusCode.NoContent);
    }

    [TestMethod]
    public async Task ServiceGroup_OfADeletedOwner_CanBeChanged()
    {
        await CreateByApiAsync(Participant);
        var admin = await AdminAsync();
        await admin.CallAsync(HttpMethod.Put, "/api/service-group?id=" + Id, await ChangeAsync(admin, AdminId));
        await Db.ExecuteAsync("UPDATE smp_ownership SET username = 'gone'");
        var group = await admin.GetAsync("/api/service-group?id=" + Id);
        Assert.IsNull(group["ownerName"]);
        await admin.CallAsync(HttpMethod.Put, "/api/service-group?id=" + Id, await ChangeAsync(admin, "gone"));
        CollectionAssert.AreEqual(new[] { "ownerId UnknownUser" }, await ErrorsAsync(admin, HttpMethod.Put, "/api/service-group?id=" + Id, await ChangeAsync(admin, "other")));
    }

    // ---- endpoints

    [TestMethod]
    public async Task Endpoint_IsCreatedChangedAndDeleted()
    {
        var admin = await AdminWithServiceGroupAsync();
        var created = await admin.CallAsync(HttpMethod.Post, "/api/endpoints", NewEndpoint(), HttpStatusCode.Created);
        Assert.AreEqual(Billing.UriEncoded, (string?)created["process"]!["id"]);
        Assert.AreEqual("2026-01-01", (string?)created["validFrom"]);
        Assert.AreEqual(TestKeys.Rsa.Subject, (string?)created["certificateInfo"]!["subject"]);
        var path = EndpointPath((string)created["id"]!);

        // both are for the same and overlap
        await admin.RefusedAsync(HttpStatusCode.Conflict, "Conflict", HttpMethod.Post, "/api/endpoints", NewEndpoint());
        var later = NewEndpoint();
        (later["validFrom"], later["validTo"]) = ("2031-01-01", null);
        await admin.CallAsync(HttpMethod.Post, "/api/endpoints", later, HttpStatusCode.Created);

        var change = EndpointChange(created);
        change["url"] = "https://new.example.org/as4";
        var changed = await admin.CallAsync(HttpMethod.Put, path, change);
        Assert.AreEqual("https://new.example.org/as4", (string?)changed["url"]);
        await admin.RefusedAsync(HttpStatusCode.Conflict, "Outdated", HttpMethod.Put, path, change);
        change = EndpointChange(changed);
        change["validTo"] = "2032-01-01";
        await admin.RefusedAsync(HttpStatusCode.Conflict, "Conflict", HttpMethod.Put, path, change);

        var list = await admin.GetAsync("/api/endpoints");
        Assert.AreEqual(1, (int)list["totalCount"]!);
        Assert.AreEqual(2, list["items"]![0]!["processes"]![0]!["endpoints"]!.AsArray().Count);
        Assert.AreEqual(2, (int)(await admin.GetAsync("/api/service-groups"))["items"]![0]!["endpointCount"]!);
        Assert.AreEqual(2, (int)(await admin.GetAsync("/api/overview"))["endpoints"]!);

        await admin.CallAsync(HttpMethod.Delete, path, expected: HttpStatusCode.NoContent);
        await admin.RefusedAsync(HttpStatusCode.NotFound, "NotFound", HttpMethod.Get, path);
        await admin.RefusedAsync(HttpStatusCode.NotFound, "NotFound", HttpMethod.Delete, path);
        await admin.CallAsync(HttpMethod.Delete, $"/api/endpoints?serviceGroupId={Id}&documentTypeId={DocumentType}&processId={Process}", expected: HttpStatusCode.NoContent);
        Assert.AreEqual(0, (int)(await admin.GetAsync("/api/endpoints"))["totalCount"]!);
        await admin.RefusedAsync(HttpStatusCode.NotFound, "NotFound", HttpMethod.Delete, $"/api/endpoints?serviceGroupId={Id}&documentTypeId={DocumentType}x");
    }

    [TestMethod]
    public async Task Endpoint_TellsAllErrorsWithTheirFields()
    {
        var admin = await AdminAsync();
        var request = NewEndpoint();
        request["documentType"] = new JsonObject { ["scheme"] = "busdox-docid-qns", ["value"] = "" };
        request["transportProfile"] = "nothing";
        request["url"] = "ftp://example.org";
        request["certificate"] = "x";
        (request["validFrom"], request["validTo"]) = ("2026-02-02", "2026-02-01");
        request["description"] = " ";
        request["technicalContact"] = null;
        request["extension"] = "{";
        CollectionAssert.AreEqual(
            new[]
            {
                "serviceGroupId UnknownServiceGroup", "documentType.value Required", "transportProfile UnknownTransportProfile", "url InvalidUrl", "certificate InvalidCertificate",
                "validTo InvalidPeriod", "description Required", "technicalContact Required", "extension InvalidExtension",
            },
            await ErrorsAsync(admin, HttpMethod.Post, "/api/endpoints", request));
    }

    [TestMethod]
    public async Task Endpoint_UsesAnAccessPoint()
    {
        var admin = await AdminWithServiceGroupAsync();
        var accessPoint = await admin.CallAsync(HttpMethod.Post, "/api/access-points", new { name = "ap1", url = "https://ap1.example.org/as4", certificate = Certificate }, HttpStatusCode.Created);
        var id = (string)accessPoint["id"]!;
        var request = NewEndpoint();
        request["accessPointId"] = id;
        CollectionAssert.AreEqual(new[] { "accessPointId AccessPointAndOwnData" }, await ErrorsAsync(admin, HttpMethod.Post, "/api/endpoints", request));
        (request["url"], request["certificate"]) = (null, null);
        var endpoint = await admin.CallAsync(HttpMethod.Post, "/api/endpoints", request, HttpStatusCode.Created);
        Assert.AreEqual("ap1", (string?)endpoint["accessPoint"]!["name"]);
        Assert.IsNull(endpoint["url"]);
        var row = (await admin.GetAsync("/api/endpoints"))["items"]![0]!["processes"]![0]!["endpoints"]![0]!;
        Assert.AreEqual("https://ap1.example.org/as4", (string?)row["url"]);

        var change = new JsonObject { ["version"] = (string)accessPoint["version"]!, ["name"] = "ap2", ["url"] = "https://ap2.example.org/as4", ["certificate"] = Certificate };
        await admin.CallAsync(HttpMethod.Put, "/api/access-points/" + id, change);
        await admin.RefusedAsync(HttpStatusCode.Conflict, "Outdated", HttpMethod.Put, "/api/access-points/" + id, change);
        await admin.RefusedAsync(HttpStatusCode.Conflict, "Conflict", HttpMethod.Delete, "/api/access-points/" + id);

        // back to data of its own
        var own = EndpointChange(await admin.GetAsync(EndpointPath((string)endpoint["id"]!)));
        (own["accessPointId"], own["url"], own["certificate"]) = (null, "https://own.example.org/as4", Certificate);
        Assert.IsNull((await admin.CallAsync(HttpMethod.Put, EndpointPath((string)endpoint["id"]!), own))["accessPoint"]);
        await admin.CallAsync(HttpMethod.Delete, "/api/access-points/" + id, expected: HttpStatusCode.NoContent);
        request["accessPointId"] = id;
        CollectionAssert.AreEqual(new[] { "accessPointId UnknownAccessPoint" }, await ErrorsAsync(admin, HttpMethod.Post, "/api/endpoints", request));
        CollectionAssert.AreEqual(
            new[] { "name InvalidName", "url Required", "certificate Required" }, await ErrorsAsync(admin, HttpMethod.Post, "/api/access-points", new { name = "a b", url = "", certificate = "" }));
    }

    [TestMethod]
    public async Task Endpoint_KeepsTheTimeOfAnUnchangedDay()
    {
        var auth = Basic(UserName);
        await CreateByApiAsync(Participant);
        await AssertStatusAsync(HttpStatusCode.OK, await SendAsync(
            HttpMethod.Put, Path(Participant, Invoice), auth, ServiceMetadataXml(Participant, Invoice, EndpointXml(activation: "2026-01-01T10:30:00Z", expiration: "2030-01-01T10:30:00Z"))));
        var admin = await AdminAsync();
        var row = (await admin.GetAsync("/api/endpoints"))["items"]![0]!["processes"]![0]!["endpoints"]![0]!;
        var path = EndpointPath((string)row["id"]!);
        var change = EndpointChange(await admin.GetAsync(path));
        change["validTo"] = "2029-12-31";
        await admin.CallAsync(HttpMethod.Put, path, change);
        var endpoint = (await Host.Get<ServiceInformationManager>().GetAsync(Participant, Invoice))!.Processes[0].Endpoints[0];
        Assert.AreEqual(new DateTimeOffset(2026, 1, 1, 10, 30, 0, TimeSpan.Zero), endpoint.ServiceActivation);
        Assert.AreEqual(new DateTimeOffset(2029, 12, 31, 0, 0, 0, TimeSpan.Zero), endpoint.ServiceExpiration);
    }

    // ---- redirects

    [TestMethod]
    public async Task Redirect_IsCreatedChangedAndDeleted_AndExcludesEndpoints()
    {
        var admin = await AdminWithServiceGroupAsync();
        var request = new JsonObject
        {
            ["serviceGroupId"] = Participant.UriEncoded, ["documentType"] = Identifier(Invoice.Scheme, Invoice.Value), ["targetUrl"] = "https://other.example.org/x", ["subjectUniqueIdentifier"] = "CN=Other",
            ["certificate"] = null, ["extension"] = null,
        };
        var created = await admin.CallAsync(HttpMethod.Post, "/api/redirects", request, HttpStatusCode.Created);
        await admin.RefusedAsync(HttpStatusCode.Conflict, "Conflict", HttpMethod.Post, "/api/redirects", request);
        await admin.RefusedAsync(HttpStatusCode.Conflict, "Conflict", HttpMethod.Post, "/api/endpoints", NewEndpoint());
        Assert.AreEqual(1, (await admin.GetAsync("/api/service-group?id=" + Id))["redirects"]!.AsArray().Count);

        var path = $"/api/redirect?serviceGroupId={Id}&documentTypeId={DocumentType}";
        var change = new JsonObject
        {
            ["version"] = (string)created["version"]!, ["targetUrl"] = "https://third.example.org/x", ["subjectUniqueIdentifier"] = "CN=Third", ["certificate"] = Certificate, ["extension"] = null,
        };
        var changed = await admin.CallAsync(HttpMethod.Put, path, change);
        Assert.AreEqual("https://third.example.org/x", (string?)changed["targetUrl"]);
        Assert.AreEqual(TestKeys.Rsa.Subject, (string?)changed["certificateInfo"]!["subject"]);
        await admin.RefusedAsync(HttpStatusCode.Conflict, "Outdated", HttpMethod.Put, path, change);
        (change["targetUrl"], change["subjectUniqueIdentifier"], change["certificate"]) = ("x", "", "y");
        CollectionAssert.AreEqual(
            new[] { "targetUrl InvalidUrl", "subjectUniqueIdentifier Required", "certificate InvalidCertificate" }, await ErrorsAsync(admin, HttpMethod.Put, path, change));

        Assert.AreEqual(1, (int)(await admin.GetAsync("/api/redirects?search=third"))["totalCount"]!);
        await admin.CallAsync(HttpMethod.Delete, path, expected: HttpStatusCode.NoContent);
        await admin.RefusedAsync(HttpStatusCode.NotFound, "NotFound", HttpMethod.Get, path);
        await admin.CallAsync(HttpMethod.Post, "/api/endpoints", NewEndpoint(), HttpStatusCode.Created);
        await admin.RefusedAsync(HttpStatusCode.Conflict, "Conflict", HttpMethod.Post, "/api/redirects", request);
    }

    // ---- business cards

    [TestMethod]
    public async Task BusinessCard_IsCreatedChangedAndDeleted()
    {
        var admin = await AdminWithServiceGroupAsync();
        var created = await admin.CallAsync(HttpMethod.Post, "/api/business-cards", new JsonObject { ["serviceGroupId"] = Participant.UriEncoded, ["entities"] = new JsonArray(Entity("Alpha")) }, HttpStatusCode.Created);
        var entity = created["entities"]![0]!;
        Assert.AreEqual("AT", (string?)entity["countryCode"]);
        Assert.AreEqual("2020-02-29", (string?)entity["registrationDate"]);
        Assert.AreEqual(1, entity["contacts"]!.AsArray().Count, "the empty contact is none");
        await admin.RefusedAsync(
            HttpStatusCode.Conflict, "Conflict", HttpMethod.Post, "/api/business-cards", new JsonObject { ["serviceGroupId"] = Participant.UriEncoded, ["entities"] = new JsonArray(Entity("Alpha")) });
        Assert.AreEqual("Alpha", (string?)(await admin.GetAsync("/api/service-groups"))["items"]![0]!["businessCardName"]);

        var path = "/api/business-card?serviceGroupId=" + Id;
        var foreign = Entity("Beta");
        foreign["id"] = "of-another-card";
        var change = new JsonObject { ["version"] = (string)created["version"]!, ["entities"] = new JsonArray(entity.DeepClone(), foreign) };
        var changed = await admin.CallAsync(HttpMethod.Put, path, change);
        CollectionAssert.AreEqual(new[] { "Alpha", "Beta" }, changed["entities"]!.AsArray().Select(e => (string?)e!["names"]![0]!["name"]).ToArray());
        Assert.AreNotEqual("of-another-card", (string?)changed["entities"]![1]!["id"]);
        var same = new JsonObject { ["version"] = (string)changed["version"]!, ["entities"] = changed["entities"]!.DeepClone() };
        Assert.AreEqual((string?)changed["version"], (string?)(await admin.CallAsync(HttpMethod.Put, path, same))["version"], "without a new entity the IDs stay");

        // an ID of phoss-SMP comes after the new ones
        await Db.ExecuteAsync($"UPDATE smp_bce SET id = 'id1' WHERE id = '{changed["entities"]![0]!["id"]}'");
        await Db.ExecuteAsync($"DELETE FROM smp_bce WHERE id <> 'id1'");
        var old = await admin.GetAsync(path);
        var third = new JsonObject { ["version"] = (string)old["version"]!, ["entities"] = new JsonArray(old["entities"]![0]!.DeepClone(), Entity("Beta")) };
        var added = await admin.CallAsync(HttpMethod.Put, path, third);
        CollectionAssert.AreEqual(new[] { "Alpha", "Beta" }, added["entities"]!.AsArray().Select(e => (string?)e!["names"]![0]!["name"]).ToArray());
        await admin.RefusedAsync(HttpStatusCode.Conflict, "Outdated", HttpMethod.Put, path, change);
        Assert.AreEqual(1, (int)(await admin.GetAsync("/api/business-cards?search=beta"))["totalCount"]!);

        await admin.CallAsync(HttpMethod.Delete, path, expected: HttpStatusCode.NoContent);
        await admin.RefusedAsync(HttpStatusCode.NotFound, "NotFound", HttpMethod.Get, path);
        await admin.RefusedAsync(HttpStatusCode.NotFound, "NotFound", HttpMethod.Put, path, change);
    }

    [TestMethod]
    public async Task BusinessCard_TellsAllErrorsWithTheirFields()
    {
        var admin = await AdminWithServiceGroupAsync();
        var entity = Entity(" ");
        entity["countryCode"] = "AUT";
        entity["names"]!.AsArray().Add((JsonNode)new JsonObject { ["name"] = "x", ["languageCode"] = "d" });
        entity["identifiers"] = new JsonArray(Identifier("", "1"));
        entity["websiteUris"] = new JsonArray("nothing");
        entity["contacts"]![0]!["email"] = "a b";
        var second = Entity("x");
        (second["countryCode"], second["names"]) = ("", new JsonArray());
        var request = new JsonObject { ["serviceGroupId"] = Participant.UriEncoded, ["entities"] = new JsonArray(entity, second) };
        CollectionAssert.AreEqual(
            new[]
            {
                "entities[0].countryCode InvalidCode", "entities[0].names[0].name Required", "entities[0].names[1].languageCode InvalidCode", "entities[0].identifiers[0].scheme Required",
                "entities[0].websiteUris[0] InvalidUrl", "entities[0].contacts[0].email InvalidEmail", "entities[1].countryCode Required", "entities[1].names Required",
            },
            await ErrorsAsync(admin, HttpMethod.Post, "/api/business-cards", request));
        request["entities"] = new JsonArray();
        CollectionAssert.AreEqual(new[] { "entities Required" }, await ErrorsAsync(admin, HttpMethod.Post, "/api/business-cards", request));
    }

    [TestMethod]
    public async Task BusinessCards_ArePushedToTheDirectory()
    {
        var admin = await AdminWithServiceGroupAsync();
        await admin.CallAsync(HttpMethod.Post, "/api/business-cards", new JsonObject { ["serviceGroupId"] = Participant.UriEncoded, ["entities"] = new JsonArray(Entity("Alpha")) }, HttpStatusCode.Created);
        var path = "/api/business-card/push?serviceGroupId=" + Id;
        await SetSettingsAsync(s => s with { DirectoryIntegrationEnabled = false });
        await admin.RefusedAsync(HttpStatusCode.PreconditionFailed, "PreconditionFailed", HttpMethod.Post, path);
        await admin.RefusedAsync(HttpStatusCode.PreconditionFailed, "PreconditionFailed", HttpMethod.Post, "/api/business-cards/push");

        await SetSettingsAsync(s => s with { DirectoryIntegrationEnabled = true, DirectoryIntegrationAutoUpdate = false, DirectoryHostName = FakePeppolNetwork.DirectoryUrl });
        await admin.CallAsync(HttpMethod.Post, path, expected: HttpStatusCode.NoContent);
        Assert.HasCount(1, _network.CallsSnapshot);
        await admin.RefusedAsync(HttpStatusCode.NotFound, "NotFound", HttpMethod.Post, "/api/business-card/push?serviceGroupId=" + Uri.EscapeDataString("iso6523-actorid-upis::9915:other"));

        var job = await PushAllAsync(admin);
        Assert.IsTrue((bool)job["success"]!);
        Assert.Contains("1 business cards were sent, 0 failed", (string)job["result"]!);
        Assert.AreEqual(AdminName, (string?)job["userName"]);

        _network.IsReachable = false;
        await admin.RefusedAsync(HttpStatusCode.BadGateway, "DirectoryFailed", HttpMethod.Post, path);
        job = await PushAllAsync(admin);
        Assert.IsFalse((bool)job["success"]!);
        Assert.Contains(Participant.UriEncoded, (string)job["result"]!);
    }

    // ---- shared data

    [TestMethod]
    public async Task TransportProfile_IsCreatedChangedAndDeleted()
    {
        var admin = await AdminAsync();
        await admin.CallAsync(HttpMethod.Post, "/api/transport-profiles", new { id = "a/b c", name = "New", isDeprecated = false }, HttpStatusCode.Created);
        await admin.RefusedAsync(HttpStatusCode.Conflict, "Conflict", HttpMethod.Post, "/api/transport-profiles", new { id = "a/b c", name = "New", isDeprecated = false });
        await admin.CallAsync(HttpMethod.Put, "/api/transport-profile?id=a%2Fb%20c", new { name = "Old", isDeprecated = true });
        var profile = (await admin.GetAsync("/api/transport-profiles")).AsArray().Single(p => (string?)p!["id"] == "a/b c")!;
        Assert.AreEqual("Old", (string?)profile["name"]);
        Assert.IsTrue((bool)profile["isDeprecated"]!);
        await admin.CallAsync(HttpMethod.Delete, "/api/transport-profile?id=a%2Fb%20c", expected: HttpStatusCode.NoContent);
        await admin.RefusedAsync(HttpStatusCode.NotFound, "NotFound", HttpMethod.Delete, "/api/transport-profile?id=a%2Fb%20c");
        await admin.RefusedAsync(HttpStatusCode.Conflict, "Conflict", HttpMethod.Delete, "/api/transport-profile?id=" + As4);
        CollectionAssert.AreEqual(
            new[] { "id Required", "name TooLong" }, await ErrorsAsync(admin, HttpMethod.Post, "/api/transport-profiles", new { id = " ", name = new string('x', 257), isDeprecated = false }));
    }

    [TestMethod]
    public async Task FormOptions_AreThoseOfTheConfiguration()
    {
        var admin = await AdminAsync();
        var options = await admin.GetAsync("/api/form-options");
        Assert.AreEqual("iso6523-actorid-upis", (string?)options["participant"]!["default"]);
        Assert.IsTrue((bool)options["participant"]!["isMandatory"]!);
        Assert.AreEqual("hr.oib", (string?)options["predefinedCustomProperties"]![0]!["name"]);
        var owners = await admin.GetAsync("/api/owners?search=user@");
        Assert.AreEqual(UserId, (string?)owners["items"]!.AsArray().Single()!["id"]);
        Assert.HasCount(2, owners["items"]![0]!.AsObject());
    }

    // ---- helpers

    private static JsonObject Identifier(string scheme, string value) => new() { ["scheme"] = scheme, ["value"] = value };

    private static JsonObject Property(string name, string value) => new() { ["type"] = "public", ["name"] = name, ["value"] = value };

    private static string EndpointPath(string id) => $"/api/endpoint?serviceGroupId={Id}&documentTypeId={DocumentType}&processId={Process}&endpointId={id}";

    private static JsonObject Entity(string name) => new()
    {
        ["id"] = null,
        ["names"] = new JsonArray(new JsonObject { ["name"] = name, ["languageCode"] = null }),
        ["countryCode"] = "at",
        ["geographicalInformation"] = "Vienna",
        ["identifiers"] = new JsonArray(Identifier("vat", "ATU1")),
        ["websiteUris"] = new JsonArray("https://example.org/"),
        ["contacts"] = new JsonArray(
            new JsonObject { ["type"] = "support", ["name"] = "Jane", ["phoneNumber"] = null, ["email"] = "jane@example.org" },
            new JsonObject { ["type"] = "", ["name"] = null, ["phoneNumber"] = null, ["email"] = "" }),
        ["additionalInformation"] = null,
        ["registrationDate"] = "2020-02-29",
    };

    private static JsonObject NewEndpoint() => new()
    {
        ["serviceGroupId"] = Participant.UriEncoded,
        ["documentType"] = Identifier(Invoice.Scheme, Invoice.Value),
        ["process"] = Identifier(Billing.Scheme, Billing.Value),
        ["transportProfile"] = As4,
        ["accessPointId"] = null,
        ["url"] = "https://ap.example.org/as4",
        ["certificate"] = Certificate,
        ["validFrom"] = "2026-01-01",
        ["validTo"] = "2030-01-01",
        ["description"] = "Test",
        ["technicalContact"] = "help@example.org",
        ["technicalInformation"] = null,
        ["requireBusinessLevelSignature"] = false,
        ["minimumAuthenticationLevel"] = null,
        ["extension"] = null,
    };

    private static JsonObject EndpointChange(JsonNode endpoint)
    {
        var change = (JsonObject)endpoint.DeepClone();
        foreach (var name in new[] { "id", "serviceGroupId", "documentType", "process", "transportProfile", "accessPoint", "certificateInfo" })
        {
            change.Remove(name);
        }

        return change;
    }

    private static async Task<string[]> ErrorsAsync(AdminApiClient client, HttpMethod method, string path, object body)
        => [.. (await client.CallAsync(method, path, body, HttpStatusCode.BadRequest))["errors"]!.AsArray().Select(e => (string?)e!["field"] + " " + (string?)e["code"])];

    private static async Task<JsonNode> PushAllAsync(AdminApiClient client)
    {
        var id = (string)(await client.CallAsync(HttpMethod.Post, "/api/business-cards/push", expected: HttpStatusCode.Accepted))["jobId"]!;
        for (var i = 0; i < 100; i++)
        {
            using var response = await client.SendAsync(HttpMethod.Get, "/api/jobs/" + id);
            if (response.StatusCode == HttpStatusCode.OK)
            {
                return JsonNode.Parse(await response.Content.ReadAsStringAsync())!;
            }

            await Task.Delay(100);
        }

        throw new AssertFailedException("The job did not end");
    }

    private static async Task<JsonObject> ChangeAsync(AdminApiClient client, string ownerId)
        => new() { ["version"] = (string)(await client.GetAsync("/api/service-group?id=" + Id))["version"]!, ["ownerId"] = ownerId, ["extension"] = null, ["customProperties"] = new JsonArray() };

    private JsonObject NewServiceGroup() => new()
    {
        ["participant"] = Identifier(Participant.Scheme, Participant.Value),
        ["ownerId"] = UserId,
        ["extension"] = "<x:e xmlns:x=\"urn:x\">1</x:e>",
        ["customProperties"] = new JsonArray(Property("hr.oib", "12345678901")),
        ["createInSml"] = false,
    };

    private async Task<AdminApiClient> AdminAsync()
    {
        var client = new AdminApiClient(Host.Client);
        await client.LoginAsync(AdminName);
        return client;
    }

    private async Task<AdminApiClient> AdminWithServiceGroupAsync()
    {
        var client = await AdminAsync();
        await client.CallAsync(HttpMethod.Post, "/api/service-groups", NewServiceGroup(), HttpStatusCode.Created);
        return client;
    }
}
