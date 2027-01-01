using System.Net;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json.Nodes;
using Xena.Smp.Data.Managers;
using Xena.Smp.Domain;
using Xena.Smp.Server;
using Xena.Smp.Server.Administration;

namespace Xena.Smp.Tests;

/// <summary>What the administration tells of the setup of the server.</summary>
[TestClass]
public sealed class SystemApiTests : ManagementApiTestBase
{
    private async Task<AdminApiClient> AdminAsync(SmpTestHost? host = null)
    {
        var client = new AdminApiClient((host ?? Host).Client);
        await client.LoginAsync(AdminName, Password);
        return client;
    }

    [TestMethod]
    public async Task Certificates_AreTold()
    {
        var host = await StartAsync(new() { ["Smp:Truststore:Path"] = "/nowhere.p12" });
        var admin = await AdminAsync(host);
        foreach (var stores in new[] { await admin.GetAsync("/api/certificates"), await admin.CallAsync(HttpMethod.Post, "/api/certificates/reload", new { }) })
        {
            var byKind = stores.AsArray().ToDictionary(s => (string)s!["kind"]!, s => s!);
            StringAssert.Contains((string?)byKind["keystore"]["certificates"]![0]!["subject"], "CN=Xena SMP Test RSA");
            Assert.IsNull(byKind["keystore"]["error"]);
            Assert.IsNotNull(byKind["truststore"]["error"]);
            Assert.IsNull(byKind["directory-keystore"]["path"]);
        }
    }

    [TestMethod]
    [DataRow("CN=PEPPOL SERVICE METADATA PUBLISHER TEST CA - G3, OU=FOR TEST ONLY, O=OpenPEPPOL AISBL, C=BE", "Peppol Pilot CA G3 (2025)")]
    [DataRow("C=BE, O=OpenPeppol AISBL, CN=PEPPOL SERVICE METADATA PUBLISHER CA - G2", "Peppol Production CA G2 (2018)")]
    [DataRow("CN=PEPPOL SERVICE METADATA PUBLISHER CA - G2", null)]
    public void Authority_IsFoundByTheIssuer(string issuer, string? expected) => Assert.AreEqual(expected, SmpCertificateAuthority.Find(new X500DistinguishedName(issuer))?.Name);

    [TestMethod]
    public async Task Configuration_KeepsItsSecrets()
    {
        var host = await StartAsync(new() { ["Smp:HttpProxy:Address"] = "http://user:hidden-1@proxy.example.org", ["Smp:HttpProxy:Password"] = "hidden-2", ["Smp:Sml:SmpId"] = "TEST-ID", ["Other:Key"] = "x" });
        var text = (await (await AdminAsync(host)).GetAsync("/api/configuration")).ToJsonString();
        StringAssert.Contains(text, "TEST-ID");
        foreach (var secret in new[] { "hidden-", "test-password", "Host=", "Other:Key" })
        {
            Assert.DoesNotContain(secret, text);
        }
    }

    [TestMethod]
    public async Task IdentifierNames_BuiltInAndOfAFile()
    {
        var admin = await AdminAsync();
        var types = (await admin.GetAsync("/api/identifier-names/document-types")).AsArray();
        Assert.IsTrue(types.Any(t => (string?)t!["id"] == Invoice.UriEncoded && ((string)t["name"]!).Length > 0), Invoice.UriEncoded);
        Assert.IsNotEmpty((await admin.GetAsync("/api/identifier-names/processes")).AsArray());
        await admin.CallAsync(HttpMethod.Get, "/api/identifier-names/x", expected: HttpStatusCode.NotFound);

        var path = System.IO.Path.GetTempFileName();
        try
        {
            await File.WriteAllTextAsync(path, "<root><item id=\"a::b\" name=\"Mine\" state=\"rem\"><procid scheme=\"c\" value=\"d\"/></item></root>");
            var host = await StartAsync(new() { ["Smp:IdentifierNames:DocumentTypesPath"] = path, ["Smp:IdentifierNames:ProcessesPath"] = "/nowhere.xml" });
            var own = await AdminAsync(host);
            Assert.AreEqual("[{\"id\":\"a::b\",\"name\":\"Mine\",\"state\":\"removed\",\"processIds\":[\"c::d\"]}]", (await own.GetAsync("/api/identifier-names/document-types")).ToJsonString());
            Assert.IsNotEmpty((await own.GetAsync("/api/identifier-names/processes")).AsArray());
            await File.WriteAllTextAsync(path, "<root/>");
            await own.CallAsync(HttpMethod.Post, "/api/identifier-names/reload", new { }, HttpStatusCode.NoContent);
            Assert.IsEmpty((await own.GetAsync("/api/identifier-names/document-types")).AsArray());

            // a broken file changes nothing, and is told
            await File.WriteAllTextAsync(path, "<root><item id='a::b' name='Mine'/></root>");
            await own.CallAsync(HttpMethod.Post, "/api/identifier-names/reload", new { }, HttpStatusCode.NoContent);
            await File.WriteAllTextAsync(path, "<root>");
            await own.CallAsync(HttpMethod.Post, "/api/identifier-names/reload", new { }, HttpStatusCode.NoContent);
            Assert.HasCount(1, (await own.GetAsync("/api/identifier-names/document-types")).AsArray());
            Assert.AreEqual(2, (await own.GetAsync("/api/problems")).AsArray().Count(p => (string?)p!["title"] == "The file of the names of identifiers can not be read"));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [TestMethod]
    public async Task Problems_AreFound()
    {
        var host = await StartAsync(new() { ["Smp:InitialAdministrator:UserName"] = AdminName, ["Smp:InitialAdministrator:Password"] = Password, ["Smp:PublicUrl"] = "https://smp.example.org" });
        var admin = await AdminAsync(host);
        var problems = await ReadAsync();
        foreach (var title in new[] { $"Change the password of the user {AdminName}", "There is no service group", "The SML is needed, but it is switched off" })
        {
            Assert.IsTrue(problems.Exists(p => (string?)p["title"] == title), title);
        }

        Assert.IsFalse(problems.Exists(p => ((string)p["title"]!).Contains("public URL", StringComparison.Ordinal)));

        var groups = host.Get<ServiceGroupManager>();
        var empty = new Identifiers.ParticipantIdentifier(Participant.Scheme, "9915:empty");
        await groups.CreateAsync(AdminId, Participant, null, null, false);
        await groups.CreateAsync(AdminId, empty, null, null, false);
        var now = DateTimeOffset.UtcNow;
        using var key = System.Security.Cryptography.ECDsa.Create();
        using var expired = new CertificateRequest("CN=Old", key, System.Security.Cryptography.HashAlgorithmName.SHA256).CreateSelfSigned(now.AddDays(-9), now.AddDays(-1));
        await host.Get<TransportProfileManager>().CreateAsync("gone", "Gone");
        await host.Get<ServiceInformationManager>().MergeAsync(new SmpServiceInformation(Participant, Invoice, [new SmpProcess(Billing,
        [
            new SmpEndpoint("ended", "peppol-transport-as4-v2_0", "https://a.example.org", Convert.ToBase64String(expired.RawData)) { ServiceExpiration = now.AddDays(-1) },
            new SmpEndpoint("future", "gone", "https://a.example.org", Certificate) { ServiceActivation = now.AddDays(1), ServiceExpiration = now.AddDays(5) },
            new SmpEndpoint("broken", "bdxr-transport-ebms3-as4-v1p0", "https://a.example.org", "AAAA"),
        ])]));
        await using (var db = await Db.OpenAsync())
        {
            await Microsoft.EntityFrameworkCore.RelationalDatabaseFacadeExtensions.ExecuteSqlRawAsync(db.Database, "DELETE FROM smp_tprofile WHERE id = 'gone'");
        }

        problems = await ReadAsync();
        AssertProblem("A service group has no endpoint and no redirect", empty.UriEncoded, null);
        AssertProblem("An endpoint is not valid any more", Participant.UriEncoded, "ended");
        AssertProblem("An endpoint is not valid yet", Participant.UriEncoded, "future");
        AssertProblem("An endpoint ends soon", Participant.UriEncoded, "future");
        AssertProblem("An endpoint has a transport profile that is not in the list", Participant.UriEncoded, "future");
        AssertProblem("A certificate of endpoints has expired", null, null);
        AssertProblem("The certificate of endpoints can not be read", null, null);
        var levels = problems.ConvertAll(p => Array.IndexOf(["error", "warning", "info"], (string)p["level"]!));
        CollectionAssert.AreEqual(levels.Order().ToList(), levels);

        async Task<List<JsonNode>> ReadAsync() => [.. (await admin.GetAsync("/api/problems")).AsArray().Select(p => p!)];

        void AssertProblem(string title, string? serviceGroupId, string? endpointId)
        {
            var found = problems.Single(p => (string?)p["title"] == title);
            Assert.AreEqual(serviceGroupId, (string?)found["serviceGroupId"]);
            Assert.AreEqual(endpointId, (string?)found["endpoint"]?["endpointId"]);
        }
    }

    [TestMethod]
    public async Task TransportProfiles_MissingDefaultsComeBack()
    {
        var admin = await AdminAsync();
        await Host.Get<TransportProfileManager>().UpdateAsync("peppol-transport-as4-v2_0", "My name", false);
        await Host.Get<TransportProfileManager>().DeleteAsync("bdxr-transport-ebms3-as4-v1p0");
        await admin.CallAsync(HttpMethod.Post, "/api/transport-profiles/defaults", new { }, HttpStatusCode.NoContent);
        var names = (await admin.GetAsync("/api/transport-profiles")).AsArray().Select(p => (string?)p!["name"]).ToList();
        CollectionAssert.AreEquivalent(new[] { "My name", "CEF AS4" }, names);
    }
}
