// Xena.Smp - .NET port of phoss-SMP (https://github.com/phax/phoss-smp). Copyright 2026-2027 Jakub Vrbata.
// Licensed under the Apache License, Version 2.0 (see LICENSE).

using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Xena.Smp.Data.Managers;
using Xena.Smp.Publishing;
using Xena.Smp.Server.Rest;

namespace Xena.Smp.Tests;

/// <summary>The REST API in XML and JSON, and its OpenAPI document.</summary>
[TestClass]
public sealed class RestFormatTests : ManagementApiTestBase
{
    private const string Json = "application/json";
    private const string Xml = "application/xml";

    [TestMethod]
    public async Task ServiceGroup_AllOfItInJson()
    {
        await EnableDirectoryAsync();

        // what one GET answers the PUT takes
        await PutAsync(Path(Participant), new JsonObject
        {
            ["ParticipantIdentifier"] = Id(Participant.Scheme, Participant.Value),
            ["ServiceMetadataReferenceCollection"] = new JsonObject { ["ServiceMetadataReference"] = new JsonArray() },
            ["Extension"] = new JsonObject { ["any"] = "<x xmlns=\"urn:x\">1 &lt; 2&#xD;\n</x>" },
        });
        var metadata = SmpXmlJson.ToJson(XElement.Parse(ServiceMetadataXml(Participant, Invoice)));
        await PutAsync(Path(Participant, Invoice), metadata);
        var group = await GetAsync(Path(Participant));
        Assert.AreEqual("<x xmlns=\"urn:x\">1 &lt; 2&#xD;\n</x>", (string?)group["Extension"]!["any"]);
        Assert.HasCount(1, group["ServiceMetadataReferenceCollection"]!["ServiceMetadataReference"]!.AsArray());
        await PutAsync(Path(Participant), group);

        var read = await GetAsync(Path(Participant, Invoice));
        var endpoint = read["ServiceInformation"]!["ProcessList"]!["Process"]![0]!["ServiceEndpointList"]!["Endpoint"]![0]!;
        Assert.IsFalse((bool)endpoint["RequireBusinessLevelSignature"]!);
        Assert.AreEqual("https://ap.example.org/as4", (string?)endpoint["EndpointReference"]!["Address"]);
        await PutAsync(Path(Participant, Invoice), read);
        Assert.IsTrue(JsonNode.DeepEquals(read, await GetAsync(Path(Participant, Invoice))));

        // the XML is as ever, and signed
        using var signed = await Host.Client.GetAsync(Path(Participant, Invoice));
        Assert.AreEqual("text/xml", signed.Content.Headers.ContentType!.MediaType);
        Assert.Contains("Accept", signed.Headers.Vary);
        Assert.IsNotNull(XDocument.Parse(await signed.Content.ReadAsStringAsync()).Root!.Element(SmpNamespaces.Ds + "Signature"));

        // one endpoint
        endpoint["transportProfile"] = "other";
        await PutAsync(Path(Participant, Invoice, Billing), endpoint.DeepClone().AsObject());
        var complete = await GetAsync("/complete" + Path(Participant));
        Assert.HasCount(2, complete["ServiceMetadata"]![0]!["ServiceInformation"]!["ProcessList"]!["Process"]![0]!["ServiceEndpointList"]!["Endpoint"]!.AsArray());

        var card = new JsonObject
        {
            ["ParticipantIdentifier"] = Id(Participant.Scheme, Participant.Value),
            ["BusinessEntity"] = new JsonArray(new JsonObject { ["Name"] = new JsonArray("Short"), ["CountryCode"] = "AT", ["Contact"] = new JsonArray() }),
        };
        await PutAsync("/businesscard" + Path(Participant), card);
        Assert.AreEqual("Short", (string?)(await GetAsync("/businesscard" + Path(Participant)))["BusinessEntity"]![0]!["Name"]![0]!["value"]);

        Assert.AreEqual(1, (int)(await GetAsync("/servicegroupids/all", UserName))["count"]!);
        Assert.HasCount(1, (await GetAsync("/list/" + UserName, UserName))["ServiceGroupReference"]!.AsArray());
    }

    [TestMethod]
    public async Task WrongJson_IsRefusedWithTheReason()
    {
        await CreateByApiAsync(Participant);
        foreach (var (body, reason) in new[]
        {
            ("{", "as JSON"),
            ("[]", "JSON object"),
            ("""{"ParticipantIdentifier":{"scheme":"a","value":"b"},"ParticipantIdentifier":null}""", "as JSON"),
            ("""{"ServiceGroup":{}}""", "ServiceGroup.ServiceGroup"),
            ("""{"ParticipantIdentifier":{"scheme":{},"value":"b"}}""", "ServiceGroup.ParticipantIdentifier.scheme"),
            ("""{"ParticipantIdentifier":[]}""", "must not be an array"),
            ("""{"ParticipantIdentifier":{"scheme":"a","value":"\u0001"}}""", "can not hold"),
            ("""{"ParticipantIdentifier":{"scheme":"a","value":"\ud800"}}""", "as JSON"),
            ("""{"Extension":{"any":"<a"}}""", "as XML"),
            ("{}", "ServiceGroup"),
        })
        {
            using var response = await SendAsync(HttpMethod.Put, Path(Participant), body, Json, Json);
            Assert.AreEqual(HttpStatusCode.BadRequest, response.StatusCode, body);
            var error = JsonNode.Parse(await response.Content.ReadAsStringAsync())!;
            Assert.AreEqual(400, (int)error["status"]!);
            Assert.Contains(reason, (string)error["message"]!, body);
        }

        // a text for those who do not ask for JSON
        using var text = await SendAsync(HttpMethod.Put, Path(Participant), "{}", Json, null);
        Assert.AreEqual("text/plain", text.Content.Headers.ContentType!.MediaType);
    }

    [TestMethod]
    public async Task CustomProperties_AsTextXmlAndJson()
    {
        await CreateByApiAsync(Participant);
        var path = Path(Participant) + "/customproperties";
        await PutAsync(path, new JsonObject { ["customproperty"] = new JsonArray(new JsonObject { ["type"] = "private", ["name"] = "a", ["value"] = "1" }) });
        await PutAsync(path + "/public/b", new JsonObject { ["value"] = "2" });
        await AssertStatusAsync(HttpStatusCode.NoContent, await SendAsync(HttpMethod.Put, path + "/public/c", "<customproperty value='3'/>", Xml, null));
        await AssertStatusAsync(HttpStatusCode.NoContent, await SendAsync(HttpMethod.Put, path + "/public/d", "<other/>", Xml, null));
        await AssertStatusAsync(HttpStatusCode.BadRequest, await SendAsync(HttpMethod.Put, path + "/public/e", "{}", Json, null));
        Assert.HasCount(3, (await GetAsync(path))["customproperty"]!.AsArray());
        Assert.HasCount(4, (await GetAsync(path, UserName))["customproperty"]!.AsArray());
        Assert.AreEqual("2", await Host.Client.GetStringAsync(path + "/b"));
        Assert.AreEqual("3", (string?)(await GetAsync(path + "/c"))["value"]);
        Assert.AreEqual("<other/>", await Host.Client.GetStringAsync(path + "/d"));
        using var text = await SendAsync(HttpMethod.Get, path + "/b", null, Xml, "text/plain, application/json;q=0.5");
        Assert.AreEqual("2", await text.Content.ReadAsStringAsync());
        using var error = await SendAsync(HttpMethod.Get, path + "/none", null, Xml, "text/plain, application/json;q=0.5");
        Assert.AreEqual("text/plain", error.Content.Headers.ContentType!.MediaType);
        using var xml = await SendAsync(HttpMethod.Get, path + "/b", null, Xml, Xml);
        Assert.AreEqual("2", XElement.Parse(await xml.Content.ReadAsStringAsync()).Attribute("value")!.Value);
        using var deleted = await SendAsync(HttpMethod.Delete, path, null, Json, Json);
        Assert.AreEqual(4, (int)JsonNode.Parse(await deleted.Content.ReadAsStringAsync())!["deleted"]!);
        Assert.IsEmpty((await GetAsync(path, UserName))["customproperty"]!.AsArray());
    }

    [TestMethod]
    public async Task AccessPoints_BulkChangesAndHealth_InBoth()
    {
        await CreateByApiAsync(Participant);
        var path = "/accesspoint/name/main";
        await PutAsync(path, new JsonObject { ["endpointreference"] = "https://ap.example.org/as4", ["certificate"] = Certificate }, AdminName);
        Assert.AreEqual("main", (string?)(await GetAsync(path, AdminName))["name"]);
        Assert.HasCount(1, (await GetAsync("/accesspoint/list", AdminName))["accesspoint"]!.AsArray());

        const string Change = "<bulkChange><oldURL>https://ap.example.org/as4</oldURL><newURL>https://new.example.org/as4</newURL></bulkChange>";
        using (var changed = await SendAsync(HttpMethod.Post, "/endpoints/url/bulk-change?wait=true", Change, Xml, Xml, AdminName))
        {
            Assert.AreEqual("1", XElement.Parse(await changed.Content.ReadAsStringAsync()).Element("endpointsChanged")!.Value);
        }

        using (var wrong = await SendAsync(HttpMethod.Post, "/endpoints/url/bulk-change", "<bulkChange><oldURL/><oldURL/></bulkChange>", Xml, null, AdminName))
        {
            Assert.AreEqual(HttpStatusCode.BadRequest, wrong.StatusCode);
        }

        using var ready = await SendAsync(HttpMethod.Get, "/smp-ready", null, Xml, "text/xml");
        Assert.AreEqual("true", XElement.Parse(await ready.Content.ReadAsStringAsync()).Element("ready")!.Value);

        // a browser names XML, but wants to see what it has always seen
        using var browser = await SendAsync(HttpMethod.Get, "/smp-status/", null, Xml, "text/html,application/xhtml+xml,application/xml;q=0.9,*/*;q=0.8");
        Assert.AreEqual(Json, browser.Content.Headers.ContentType!.MediaType);
        Assert.IsEmpty((await GetAsync("/migration/outbound", UserName))["migration"]!.AsArray());
    }

    [TestMethod]
    public async Task Exchange_TheJsonFileIsTheXmlFile()
    {
        await EnableDirectoryAsync();
        await CreateByApiAsync(Participant);
        var file = await GetAsync("/exchange/export/all/json/v1", AdminName, null);
        var xml = XElement.Parse(await (await AsAdminAsync(HttpMethod.Get, "/exchange/export/all/xml/v1")).Content.ReadAsStringAsync());
        Assert.IsTrue(XNode.DeepEquals(XElement.Parse(Sorted(xml).ToString()), Sorted(SmpXmlJson.ToXml("smp-data", file).Root!)));

        await AssertStatusAsync(HttpStatusCode.OK, await AsUserAsync(HttpMethod.Delete, Path(Participant)));
        using var imported = await SendAsync(HttpMethod.Put, "/exchange/import/json/v1/" + UserName, file.ToJsonString(), Json, null, AdminName);
        Assert.AreEqual(HttpStatusCode.OK, imported.StatusCode, await imported.Content.ReadAsStringAsync());
        Assert.IsNotNull(await Host.Get<ServiceInformationManager>().GetAsync(Participant, Invoice));

        // the order of attributes means nothing
        static XElement Sorted(XElement e) => new(e.Name, e.Attributes().OrderBy(a => a.Name.LocalName), e.HasElements ? e.Elements().Select(Sorted) : e.Value);
    }

    [TestMethod]
    [DataRow(null, SmpRestFormat.Xml, SmpRestFormat.Json)]
    [DataRow("*/*", SmpRestFormat.Xml, SmpRestFormat.Json)]
    [DataRow("image/png", SmpRestFormat.Xml, SmpRestFormat.Json)]
    [DataRow("application/json", SmpRestFormat.Json, SmpRestFormat.Json)]
    [DataRow("application/json, text/plain, */*", SmpRestFormat.Json, SmpRestFormat.Json)]
    [DataRow("application/json;q=0.5, */*", SmpRestFormat.Xml, SmpRestFormat.Xml)]
    [DataRow("application/json;q=0, */*", SmpRestFormat.Xml, SmpRestFormat.Xml)]
    [DataRow("text/xml, application/json;q=0.9", SmpRestFormat.Xml, SmpRestFormat.Xml)]
    [DataRow("application/xml, application/json", SmpRestFormat.Xml, SmpRestFormat.Json)]
    [DataRow("text/html, application/xml;q=0.9", SmpRestFormat.Xml, SmpRestFormat.Json)]
    [DataRow("application/json, text/html;q=0.1", SmpRestFormat.Json, SmpRestFormat.Json)]
    [DataRow("application/xml; charset=utf-8, application/json;q=0.5", SmpRestFormat.Xml, SmpRestFormat.Xml)]
    [DataRow("application/json; charset=utf-8", SmpRestFormat.Json, SmpRestFormat.Json)]
    [DataRow("no type at all", SmpRestFormat.Xml, SmpRestFormat.Json)]
    public void Accept_SelectsTheFormat(string? accept, SmpRestFormat ofXml, SmpRestFormat ofJson)
    {
        var context = new Microsoft.AspNetCore.Http.DefaultHttpContext();
        context.Request.Headers.Accept = accept;
        Assert.AreEqual(ofXml, SmpRestIo.GetFormat(context, SmpRestFormat.Xml));
        Assert.AreEqual(ofJson, SmpRestIo.GetFormat(context, SmpRestFormat.Json));
    }

    [TestMethod]
    [DataRow("peppol", "peppol")]
    [DataRow("bdxr", "bdxr1")]
    [DataRow("bdxr2", "bdxr2")]
    public async Task OpenApi_DescribesTheCallsThatAreAnswered(string restType, string identifierType)
    {
        var host = await StartAsync(new() { ["Smp:RestType"] = restType, ["Smp:IdentifierType"] = identifierType, ["Smp:Rest:RemoteQueryEnabled"] = "true", ["Smp:PublicUrl"] = "https://smp.example.org/x" });
        using var response = await host.Client.GetAsync("/openapi/v1.json");
        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
        var text = await response.Content.ReadAsStringAsync();
        if (Environment.GetEnvironmentVariable("XENA_SMP_OPENAPI_DIRECTORY") is { Length: > 0 } directory)
        {
            await File.WriteAllTextAsync(System.IO.Path.Combine(directory, restType + ".json"), text);
        }

        var document = JsonNode.Parse(text)!;
        Assert.AreEqual("https://smp.example.org/x", (string?)document["servers"]![0]!["url"]);
        foreach (var reference in Regex.Matches(text, "\"#/components/schemas/([^\"]+)\"").Select(m => m.Groups[1].Value).Distinct())
        {
            Assert.IsNotNull(document["components"]!["schemas"]![reference], reference);
        }

        var ids = new HashSet<string>();
        foreach (var (path, item) in document["paths"]!.AsObject())
        {
            foreach (var (method, operation) in item!.AsObject())
            {
                Assert.IsTrue(ids.Add((string)operation!["operationId"]!), path);

                // both formats, but for the files that have theirs in the path, and for the ping
                foreach (var content in operation["responses"]!.AsObject().Select(r => r.Value!["content"]).Append(operation["requestBody"]?["content"]).OfType<JsonObject>())
                {
                    if (!path.StartsWith("/exchange/", StringComparison.Ordinal) && path != "/ping")
                    {
                        Assert.IsTrue(content.ContainsKey(Json), path);
                        Assert.IsTrue(content.ContainsKey(Xml) || content.ContainsKey("text/xml") || content.ContainsKey("text/plain"), path);
                    }
                }

                // it is a call of the server: one that is not falls through to an empty 404
                var url = Regex.Replace(path, @"\{(\w+)\}", m => m.Groups[1].Value == "PropertyType" ? "public" : m.Groups[1].Value is "ServiceGroupId" ? "a%3A%3Ab" : "x");
                using var answer = await host.Client.SendAsync(new HttpRequestMessage(new HttpMethod(method.ToUpperInvariant()), url) { Headers = { { "Accept", Json } } });
                Assert.IsTrue(answer.StatusCode != HttpStatusCode.NotFound || (await answer.Content.ReadAsStringAsync()).Length > 0, $"{method} {path}: {answer.StatusCode}");
            }
        }

        // the other way round: each route of the server is described
        var source = await File.ReadAllTextAsync(FindFile("src/Xena.Smp.Server/Rest/SmpManagementApiMiddleware.cs"));
        foreach (var template in Regex.Matches(source, "(?:Read|Write|Admin|Public|Remote)\\(\"[^\"]+\", \"(/[^\"]+)\"").Select(m => m.Groups[1].Value).Where(t => restType != "bdxr2" || !t.StartsWith("/list/", StringComparison.Ordinal)))
        {
            Assert.IsTrue(document["paths"]!.AsObject().Any(p => p.Key.StartsWith(template, StringComparison.Ordinal)), template);
        }
    }

    [TestMethod]
    public async Task ApiReference_IsPublicAndRunsOnlyItsOwnScript()
    {
        using var page = await Host.Client.GetAsync("/scalar/");
        Assert.AreEqual(HttpStatusCode.OK, page.StatusCode);
        var html = await page.Content.ReadAsStringAsync();
        Assert.Contains("\"openapi/v1.json\"", html);
        Assert.DoesNotContain("cdn.", html);
        var nonce = Regex.Match(page.Headers.GetValues("Content-Security-Policy").Single(), "'nonce-([0-9a-f]{32})'").Groups[1].Value;
        foreach (Match script in Regex.Matches(html, "<script[^>]*>"))
        {
            Assert.Contains($"nonce=\"{nonce}\"", script.Value);
        }

        using var head = await Host.Client.SendAsync(new HttpRequestMessage(HttpMethod.Head, "/scalar/"));
        Assert.AreEqual(HttpStatusCode.OK, head.StatusCode);
        Assert.IsEmpty(await head.Content.ReadAsByteArrayAsync());
        Assert.Contains("../scalar/", await Host.Client.GetStringAsync("/public/"));
    }

    private static string FindFile(string path)
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(System.IO.Path.Combine(directory!.FullName, path)))
        {
            directory = directory.Parent;
        }

        return System.IO.Path.Combine(directory.FullName, path);
    }

    private static JsonObject Id(string scheme, string value) => new() { ["scheme"] = scheme, ["value"] = value };

    private async Task EnableDirectoryAsync()
    {
        var settings = Host.Get<SettingsManager>();
        await settings.UpdateAsync((await settings.GetAsync()) with { DirectoryIntegrationEnabled = true });
    }

    private async Task<HttpResponseMessage> SendAsync(HttpMethod method, string path, string? body, string contentType, string? accept, string? user = UserName)
    {
        using var request = new HttpRequestMessage(method, path);
        request.Headers.Authorization = user is null ? null : Basic(user);
        if (accept is not null)
        {
            request.Headers.Add("Accept", accept);
        }

        request.Content = body is null ? null : new StringContent(body, Encoding.UTF8, contentType);
        return await Host.Client.SendAsync(request);
    }

    private async Task PutAsync(string path, JsonObject body, string user = UserName)
    {
        using var response = await SendAsync(HttpMethod.Put, path, body.ToJsonString(), Json, Json, user);
        Assert.IsTrue(response.IsSuccessStatusCode, path + ": " + await response.Content.ReadAsStringAsync());
    }

    private async Task<JsonObject> GetAsync(string path, string? user = null, string? accept = Json)
    {
        using var response = await SendAsync(HttpMethod.Get, path, null, Json, accept, user);
        var text = await response.Content.ReadAsStringAsync();
        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode, path + ": " + text);
        Assert.AreEqual(Json, response.Content.Headers.ContentType!.MediaType);
        return JsonNode.Parse(text)!.AsObject();
    }
}
