using System.IO.Compression;
using System.Net;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Xena.Smp.Data;
using Xena.Smp.Data.Entities;
using Xena.Smp.Data.Managers;
using Xena.Smp.Data.Security;
using Xena.Smp.Identifiers;
using Xena.Smp.Sml;

namespace Xena.Smp.Tests;

/// <summary>The API of the administration for the SML, the migrations, the DNS check, the Access Points and the exchange files.</summary>
[TestClass]
public sealed class AdminSmlApiTests : PeppolNetworkTestBase
{
    [TestInitialize]
    public async Task LetTheUserLogInAsync()
    {
        await using var scope = Host.Services.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<SmpUser>>();
        Assert.IsTrue((await users.AddToRoleAsync((await users.FindByIdAsync(UserId))!, SmpRoles.Config)).Succeeded);
    }

    // ---- SMLs

    [TestMethod]
    public async Task Smls_CreateChangeDelete()
    {
        var admin = await LogInAsync(AdminName);
        var list = (await admin.GetAsync("/api/smls")).AsArray();
        Assert.HasCount(3, list);
        Assert.AreEqual(FakePeppolNetwork.Sml.Id, (string?)list.Single(s => (bool)s!["isSelected"]!)!["id"]);

        var sml = NewSml();
        var created = (await admin.CallAsync(HttpMethod.Post, "/api/smls", sml, HttpStatusCode.Created)).AsObject();
        Assert.AreEqual("sml.example.org.", (string?)created["dnsZone"]);
        Assert.IsFalse((bool)created["isDeprecated"]!);
        var path = "/api/smls/" + (string?)created["id"];
        created["dnsZone"] = "acc.edelivery.tech.ec.europa.eu.";
        var changed = await admin.CallAsync(HttpMethod.Put, path, created);
        Assert.IsTrue((bool)changed["isDeprecated"]!);
        Assert.AreEqual(changed.ToJsonString(), (await admin.GetAsync(path)).ToJsonString());
        await admin.RefusedAsync(HttpStatusCode.Conflict, "Outdated", HttpMethod.Put, path, created);

        // a user reads them for the settings
        var user = await LogInAsync(UserName);
        await user.GetAsync(path);
        await user.CallAsync(HttpMethod.Delete, path, expected: HttpStatusCode.Forbidden);

        await admin.CallAsync(HttpMethod.Delete, path, expected: HttpStatusCode.NoContent);
        await admin.RefusedAsync(HttpStatusCode.NotFound, "NotFound", HttpMethod.Delete, path);
        await admin.RefusedAsync(HttpStatusCode.NotFound, "NotFound", HttpMethod.Put, path, created);
        await admin.RefusedAsync(HttpStatusCode.Conflict, "Conflict", HttpMethod.Delete, "/api/smls/" + FakePeppolNetwork.Sml.Id);
    }

    [TestMethod]
    public async Task Sml_WrongValues_AreAllTold()
    {
        var admin = await LogInAsync(AdminName);
        var sml = NewSml();
        sml["displayName"] = " ";
        sml["dnsZone"] = "a b";
        sml["managementServiceUrl"] = "ftp://sml.example.org";
        sml["urlSuffixManageSmp"] = "manage";
        sml["urlSuffixManageParticipant"] = "/";
        CollectionAssert.AreEqual(
            new[] { "displayName Required", "dnsZone InvalidDnsZone", "managementServiceUrl InvalidUrl", "urlSuffixManageSmp InvalidSuffix", "urlSuffixManageParticipant InvalidSuffix" },
            await ErrorsAsync(admin, HttpMethod.Post, "/api/smls", sml));
        sml["displayName"] = new string('x', 257);
        sml["dnsZone"] = "example.org";
        sml["managementServiceUrl"] = "https://sml.example.org/" + new string('x', 500);
        sml["urlSuffixManageSmp"] = "/" + new string('x', 256);
        sml["urlSuffixManageParticipant"] = null;
        CollectionAssert.AreEqual(
            new[] { "displayName TooLong", "managementServiceUrl TooLong", "urlSuffixManageSmp TooLong" }, await ErrorsAsync(admin, HttpMethod.Post, "/api/smls", sml));
    }

    // ---- registration

    [TestMethod]
    public async Task Registration_RegisterUpdateUnregister()
    {
        var admin = await LogInAsync(AdminName);
        var status = await admin.GetAsync("/api/sml/registration");
        Assert.AreEqual(FakePeppolNetwork.SmpId, (string?)status["smpId"]);
        Assert.AreEqual("https://smp.example.org", (string?)status["defaultLogicalAddress"]);
        Assert.AreEqual("notRegistered", (string?)status["registration"]!["state"]);

        CollectionAssert.AreEqual(new[] { "logicalAddress InvalidUrl" }, await ErrorsAsync(admin, HttpMethod.Post, "/api/sml/registration", new { logicalAddress = "smp" }));
        status = await admin.CallAsync(HttpMethod.Post, "/api/sml/registration", new { logicalAddress = "https://smp.example.org" });
        Assert.AreEqual("registered", (string?)status["registration"]!["state"]);
        status = await admin.CallAsync(HttpMethod.Put, "/api/sml/registration", new { logicalAddress = "https://new.example.org" });
        Assert.AreEqual("https://new.example.org", (string?)status["registration"]!["logicalAddress"]);

        Network.Participants[Id] = FakePeppolNetwork.SmpId;
        Assert.AreEqual("""{"count":1,"hasMore":false}""", (await admin.GetAsync("/api/sml/participant-count")).ToJsonString());
        Network.Intercept = _ => FakePeppolNetwork.Fault("UnauthorizedFault", "who are you");
        await admin.RefusedAsync(HttpStatusCode.InternalServerError, "Sml", HttpMethod.Delete, "/api/sml/registration");
        Network.Intercept = null;
        status = await admin.CallAsync(HttpMethod.Delete, "/api/sml/registration");
        Assert.AreEqual("notRegistered", (string?)status["registration"]!["state"]);

        await SetSettingsAsync(s => s with { SmlEnabled = false });
        status = await admin.GetAsync("/api/sml/registration");
        Assert.IsFalse((bool)status["smlEnabled"]!);
        Assert.IsNull(status["registration"]);
        await admin.RefusedAsync(HttpStatusCode.PreconditionFailed, "PreconditionFailed", HttpMethod.Post, "/api/sml/registration", new { logicalAddress = "https://smp.example.org" });
    }

    [TestMethod]
    public async Task Certificate_IsCheckedAndAnnounced()
    {
        var admin = await LogInAsync(AdminName);
        CollectionAssert.AreEqual(new[] { "certificate Required" }, await ErrorsAsync(admin, HttpMethod.Post, "/api/sml/certificate", new { certificate = "", migrationDate = (string?)null }));
        CollectionAssert.AreEqual(new[] { "certificate InvalidCertificate" }, await ErrorsAsync(admin, HttpMethod.Post, "/api/sml/certificate", new { certificate = "x", migrationDate = (string?)null }));
        var certificate = TestKeys.Rsa.ExportCertificatePem();
        CollectionAssert.AreEqual(new[] { "migrationDate InvalidDate" }, await ErrorsAsync(admin, HttpMethod.Post, "/api/sml/certificate", new { certificate, migrationDate = "2020-01-01" }));
        Assert.IsEmpty(Network.CallsSnapshot);
        var date = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(1);
        await admin.CallAsync(
            HttpMethod.Post, "/api/sml/certificate", new { certificate, migrationDate = date.ToString("yyyy-MM-dd", null) }, HttpStatusCode.NoContent);
        StringAssert.Contains(Network.CallsSnapshot.Single(), "prepareChangeCertificateIn");
    }

    // ---- comparison

    [TestMethod]
    public async Task Comparison_ReportAndRepair()
    {
        var admin = await LogInAsync(AdminName);
        await Host.Get<ServiceGroupManager>().CreateAsync(UserId, Participant, null, null, false);
        Network.Participants["iso6523-actorid-upis::9915:o1"] = FakePeppolNetwork.SmpId;
        Network.Participants["iso6523-actorid-upis::9915:o2"] = FakePeppolNetwork.SmpId;
        var id = (string)(await admin.CallAsync(HttpMethod.Post, "/api/sml/comparisons", expected: HttpStatusCode.Accepted))["jobId"]!;
        await WaitAsync(admin);
        var path = "/api/sml/comparisons/" + id;
        var comparison = await admin.GetAsync(path);
        Assert.AreEqual(1, (int)comparison["summary"]!["missingInSmlCount"]!);
        Assert.AreEqual(2, (int)comparison["summary"]!["orphansInSmlCount"]!);
        Assert.AreEqual(AdminName, (string?)comparison["job"]!["userName"]);
        Assert.IsNull(comparison["job"]!["result"]);
        Assert.AreEqual($$"""{"items":["{{Id}}"],"totalCount":1}""", (await admin.GetAsync(path + "/participants?action=registerMissing")).ToJsonString());
        var orphans = await admin.GetAsync(path + "/participants?action=removeOrphans&search=O2&take=1");
        Assert.AreEqual("iso6523-actorid-upis::9915:o2", (string?)orphans["items"]!.AsArray().Single());
        using (var response = await admin.SendAsync(HttpMethod.Get, path + "/report"))
        {
            Assert.AreEqual("application/zip", response.Content.Headers.ContentType!.MediaType);
            using var zip = new ZipArchive(await response.Content.ReadAsStreamAsync());
            Assert.HasCount(4, zip.Entries);
        }

        await admin.RefusedAsync(HttpStatusCode.BadRequest, "BadRequest", HttpMethod.Post, path + "/repair", new { action = "removeOrphans", participants = Array.Empty<string>() });
        await admin.CallAsync(HttpMethod.Post, path + "/repair", new { action = "removeOrphans", participants = new[] { "iso6523-actorid-upis::9915:o2" } }, HttpStatusCode.Accepted);
        await WaitAsync(admin);
        await admin.CallAsync(HttpMethod.Post, path + "/repair", new { action = "registerMissing", participants = (string[]?)null }, HttpStatusCode.Accepted);
        await WaitAsync(admin);
        CollectionAssert.AreEquivalent(new[] { Id, "iso6523-actorid-upis::9915:o1" }, Network.Participants.Keys.ToArray());

        var jobs = (await admin.GetAsync("/api/sml/comparisons"))["items"]!.AsArray();
        CollectionAssert.AreEqual(new[] { "sml-repair", "sml-repair", "sml-sync" }, jobs.Select(j => (string?)j!["jobType"]).ToArray());
        Assert.AreEqual(1, (int)(await admin.GetAsync("/api/jobs?type=sml-sync"))["totalCount"]!);

        // a repair is no comparison
        await admin.RefusedAsync(HttpStatusCode.NotFound, "NotFound", HttpMethod.Get, "/api/sml/comparisons/" + (string?)jobs[0]!["id"]);
    }

    [TestMethod]
    public async Task Repair_RefusedBySml_IsNotDone()
    {
        var admin = await LogInAsync(AdminName);
        await Host.Get<ServiceGroupManager>().CreateAsync(UserId, Participant, null, null, false);
        var id = (string)(await admin.CallAsync(HttpMethod.Post, "/api/sml/comparisons", expected: HttpStatusCode.Accepted))["jobId"]!;
        await WaitAsync(admin);
        Network.Intercept = _ => FakePeppolNetwork.Fault("BadRequestFault", "it belongs to another SMP");
        var repair = (string)(await admin.CallAsync(HttpMethod.Post, $"/api/sml/comparisons/{id}/repair", new { action = "registerMissing", participants = (string[]?)null }, HttpStatusCode.Accepted))["jobId"]!;
        await WaitAsync(admin);
        var job = await admin.GetAsync("/api/jobs/" + repair);
        Assert.IsFalse((bool)job["success"]!);
        StringAssert.Contains((string?)job["result"], "Failed: 1");
    }

    [TestMethod]
    public async Task Comparison_Failed_TellsWhy()
    {
        var admin = await LogInAsync(AdminName);
        Network.Intercept = _ => FakePeppolNetwork.Fault("UnauthorizedFault", "who are you");
        var id = (string)(await admin.CallAsync(HttpMethod.Post, "/api/sml/comparisons", expected: HttpStatusCode.Accepted))["jobId"]!;
        await WaitAsync(admin);
        var comparison = await admin.GetAsync("/api/sml/comparisons/" + id);
        Assert.IsNull(comparison["summary"]);
        StringAssert.Contains((string?)comparison["failure"], "who are you");
        await admin.RefusedAsync(HttpStatusCode.NotFound, "NotFound", HttpMethod.Get, $"/api/sml/comparisons/{id}/report");
    }

    [TestMethod]
    public async Task RunningJobs_AreThoseOfAllNodes()
    {
        var admin = await LogInAsync(AdminName);
        var contexts = Host.Get<Microsoft.EntityFrameworkCore.IDbContextFactory<SmpDbContext>>();
        await using (await SmpClusterLock.TryAcquireAsync(contexts, SmpClusterLock.DirectoryPush))
        await using (await SmpClusterLock.TryAcquireAsync(contexts, SmpClusterLock.ParticipantMigration(Participant)))
        {
            Assert.AreEqual("""{"sml":false,"directoryPush":true,"import":false}""", (await admin.GetAsync("/api/jobs/running")).ToJsonString());
        }

        Assert.AreEqual("""{"sml":false,"directoryPush":false,"import":false}""", (await admin.GetAsync("/api/jobs/running")).ToJsonString());
    }

    // ---- migrations

    [TestMethod]
    public async Task Migration_Outbound()
    {
        var user = await LogInAsync(UserName);
        CollectionAssert.AreEqual(new[] { "serviceGroupId UnknownServiceGroup" }, await ErrorsAsync(user, HttpMethod.Post, "/api/migrations/outbound", new { serviceGroupId = Id }));
        await PutServiceGroupAsync();
        var migration = await user.CallAsync(HttpMethod.Post, "/api/migrations/outbound", new { serviceGroupId = Id }, HttpStatusCode.Created);
        Assert.AreEqual(Network.MigrationKeys[Id], (string?)migration["migrationKey"]);
        Assert.AreEqual("inProgress", (string?)migration["state"]);
        CollectionAssert.AreEqual(new[] { "serviceGroupId InProgress" }, await ErrorsAsync(user, HttpMethod.Post, "/api/migrations/outbound", new { serviceGroupId = Id }));

        var renewed = await user.CallAsync(HttpMethod.Post, $"/api/migrations/{migration["id"]}/renew");
        Assert.AreNotEqual((string?)migration["migrationKey"], (string?)renewed["migrationKey"]);
        Assert.AreEqual(Network.MigrationKeys[Id], (string?)renewed["migrationKey"]);
        await user.RefusedAsync(HttpStatusCode.NotFound, "NotFound", HttpMethod.Post, $"/api/migrations/{migration["id"]}/renew");
        var path = "/api/migrations/" + (string?)renewed["id"];

        Network.Intercept = _ => FakePeppolNetwork.Fault("BadRequestFault", "[ERR-106] The migration code can not be null or empty");
        await user.RefusedAsync(HttpStatusCode.Conflict, "CancelUnsupported", HttpMethod.Post, path + "/cancel");
        Network.Intercept = null;
        await user.CallAsync(HttpMethod.Post, path + "/cancel", expected: HttpStatusCode.NoContent);
        await user.RefusedAsync(HttpStatusCode.Conflict, "Conflict", HttpMethod.Post, path + "/finalize");
        await user.CallAsync(HttpMethod.Delete, path, expected: HttpStatusCode.NoContent);

        migration = await user.CallAsync(HttpMethod.Post, "/api/migrations/outbound", new { serviceGroupId = Id }, HttpStatusCode.Created);
        Network.Participants[Id] = "OTHER-SMP";
        await user.CallAsync(HttpMethod.Post, $"/api/migrations/{migration["id"]}/finalize", expected: HttpStatusCode.NoContent);
        Assert.IsFalse(await ExistsAsync());
        Assert.AreEqual("OTHER-SMP", Network.Participants[Id]);
    }

    [TestMethod]
    public async Task Migration_OfAnotherUser_IsNotShownAndNotChanged()
    {
        var admin = await LogInAsync(AdminName);
        await Host.Get<ServiceGroupManager>().CreateAsync(AdminId, Participant, null, null, true);
        var migration = await admin.CallAsync(HttpMethod.Post, "/api/migrations/outbound", new { serviceGroupId = Id }, HttpStatusCode.Created);
        var user = await LogInAsync(UserName);
        Assert.AreEqual(0, (int)(await user.GetAsync("/api/migrations?direction=outbound"))["totalCount"]!);
        Assert.AreEqual(1, (int)(await admin.GetAsync("/api/migrations?direction=outbound&state=inProgress&search=API"))["totalCount"]!);
        foreach (var action in new[] { "renew", "cancel", "finalize" })
        {
            await user.RefusedAsync(HttpStatusCode.Forbidden, "Unauthorized", HttpMethod.Post, $"/api/migrations/{migration["id"]}/{action}");
        }

        await user.RefusedAsync(HttpStatusCode.Forbidden, "Unauthorized", HttpMethod.Delete, "/api/migrations/" + migration["id"]);
        Assert.AreEqual((string?)migration["migrationKey"], Network.MigrationKeys[Id]);
    }

    [TestMethod]
    public async Task Migration_Inbound()
    {
        var user = await LogInAsync(UserName);
        object Request(string key) => new { participant = new { scheme = Participant.Scheme, value = Participant.Value }, migrationKey = key };
        CollectionAssert.AreEqual(new[] { "migrationKey Required" }, await ErrorsAsync(user, HttpMethod.Post, "/api/migrations/inbound", Request(" ")));
        CollectionAssert.AreEqual(new[] { "migrationKey TooLong" }, await ErrorsAsync(user, HttpMethod.Post, "/api/migrations/inbound", Request(new string('x', 46))));
        Network.Participants[Id] = "OTHER-SMP";
        Network.MigrationKeys[Id] = "Key-1234567890";
        await user.RefusedAsync(HttpStatusCode.InternalServerError, "Sml", HttpMethod.Post, "/api/migrations/inbound", Request("wrong"));
        Network.Intercept = _ => throw new HttpRequestException("The connection was closed");
        await user.RefusedAsync(HttpStatusCode.InternalServerError, "SmlUncertain", HttpMethod.Post, "/api/migrations/inbound", Request("Key-1234567890"));
        Network.Intercept = null;
        var result = await user.CallAsync(HttpMethod.Post, "/api/migrations/inbound", Request(" Key-1234567890 "));
        Assert.AreEqual("""{"serviceGroupCreated":true,"serviceGroupReady":true,"migrationCreated":true,"outboundMigrationFinalized":null,"success":true}""", result.ToJsonString());
        Assert.AreEqual(FakePeppolNetwork.SmpId, Network.Participants[Id]);
        Assert.AreEqual(UserId, (await Host.Get<ServiceGroupManager>().GetAsync(Participant))!.OwnerId);
        Assert.AreEqual("migrated", (string?)(await user.GetAsync("/api/migrations?direction=inbound"))["items"]![0]!["state"]);
    }

    // ---- DNS

    [TestMethod]
    public async Task DnsCheck_TellsTheSmpOfEachParticipant()
    {
        var user = await LogInAsync(UserName);
        var failing = new ParticipantIdentifier(Participant.Scheme, "9915:failing");
        Dns.Records[BdxlLookup.GetDnsName(Participant, FakePeppolNetwork.Sml.DnsZone)] = [new NaptrRecord(100, 10, "U", BdxlLookup.Service, "!^.*$!https://smp.example.org!")];
        Dns.Failing.Add(BdxlLookup.GetDnsName(failing, FakePeppolNetwork.Sml.DnsZone));
        var result = (await user.CallAsync(HttpMethod.Post, "/api/dns-check", new { serviceGroupIds = new[] { Id, failing.UriEncoded, "iso6523-actorid-upis::9915:none" } })).AsArray();
        CollectionAssert.AreEqual(new[] { "resolved", "lookupFailed", "notRegistered" }, result.Select(r => (string?)r!["state"]).ToArray());
        Assert.AreEqual("https://smp.example.org", (string?)result[0]!["smpUrl"]);
        await user.RefusedAsync(HttpStatusCode.BadRequest, "BadRequest", HttpMethod.Post, "/api/dns-check", new { serviceGroupIds = Array.Empty<string>() });
    }

    // ---- Access Points

    [TestMethod]
    public async Task AccessPoint_IsUsedForMatchingEndpoints()
    {
        var admin = await LogInAsync(AdminName);
        await admin.CallAsync(HttpMethod.Post, "/api/service-groups", new { participant = new { scheme = Participant.Scheme, value = Participant.Value }, ownerId = AdminId, extension = (string?)null, customProperties = Array.Empty<object>(), createInSml = false }, HttpStatusCode.Created);
        await admin.CallAsync(
            HttpMethod.Post,
            "/api/endpoints",
            new
            {
                serviceGroupId = Id, documentType = new { scheme = Invoice.Scheme, value = Invoice.Value }, process = new { scheme = Billing.Scheme, value = Billing.Value }, transportProfile = "peppol-transport-as4-v2_0",
                accessPointId = (string?)null, url = "https://old.example.org/as4", certificate = Certificate, validFrom = (string?)null, validTo = (string?)null, description = "Test", technicalContact = "help@example.org",
                technicalInformation = (string?)null, requireBusinessLevelSignature = false, minimumAuthenticationLevel = (string?)null, extension = (string?)null,
            },
            HttpStatusCode.Created);
        var path = "/api/access-points/" + (string?)(await admin.CallAsync(HttpMethod.Post, "/api/access-points", new { name = "ap1", url = "https://ap1.example.org/as4", certificate = Certificate }, HttpStatusCode.Created))["id"];
        Assert.AreEqual(0, (int)(await admin.CallAsync(HttpMethod.Post, path + "/use-for-matching-endpoints", new { requireSameUrl = true }))["count"]!);
        Assert.AreEqual(1, (int)(await admin.CallAsync(HttpMethod.Post, path + "/use-for-matching-endpoints", new { requireSameUrl = false }))["count"]!);
        Assert.AreEqual(1, (int)(await admin.GetAsync(path + "/endpoint-count"))["count"]!);
        await admin.RefusedAsync(HttpStatusCode.NotFound, "NotFound", HttpMethod.Post, "/api/access-points/nothing/use-for-matching-endpoints", new { requireSameUrl = true });
    }

    // ---- exchange

    [TestMethod]
    public async Task Exchange_ExportAndImport()
    {
        await Host.Get<ServiceGroupManager>().CreateAsync(UserId, Participant, null, null, false);
        var admin = await LogInAsync(AdminName);
        var user = await LogInAsync(UserName);
        var escaped = Uri.EscapeDataString(Id);
        string? file = null;
        foreach (var (client, path, count) in new[]
        {
            (user, "own", 1), (user, "service-group?id=" + escaped, 1), (admin, "own", 0), (admin, "all", 1), (admin, "owner?ownerId=" + UserId, 1), (admin, "outbound-migrations", 0),
        })
        {
            using var response = await client.SendAsync(HttpMethod.Get, "/api/export/" + path);
            await AssertStatusAsync(HttpStatusCode.OK, response);
            StringAssert.Matches(response.Content.Headers.ContentDisposition!.FileName, new("^\"?smp-data-[0-9]{8}-[0-9]{6}[.]xml\"?$"));
            var text = await response.Content.ReadAsStringAsync();
            Assert.AreEqual(count, System.Xml.Linq.XDocument.Parse(text).Root!.Elements("servicegroup").Count(), path);
            file = count == 1 ? text : file;
        }

        await user.CallAsync(HttpMethod.Get, "/api/export/all", expected: HttpStatusCode.Forbidden);
        using (var response = await admin.SendAsync(HttpMethod.Get, "/api/export/service-group?id=a%3A%3Ab"))
        {
            await AssertStatusAsync(HttpStatusCode.NotFound, response);
            Assert.IsNull(response.Content.Headers.ContentDisposition);
        }

        await user.CallAsync(HttpMethod.Post, "/api/import?ownerId=" + UserId, file, HttpStatusCode.Forbidden);
        await Host.Get<ServiceGroupManager>().DeleteAsync(Participant, false);
        var report = await admin.CallAsync(HttpMethod.Post, $"/api/import?ownerId={AdminId}&dry-run=true", file);
        Assert.IsTrue(report["actions"]!.AsArray().Count > 0);
        Assert.IsFalse(await ExistsAsync());
        await admin.CallAsync(HttpMethod.Post, "/api/import?ownerId=" + AdminId, file);
        Assert.AreEqual(UserId, (await Host.Get<ServiceGroupManager>().GetAsync(Participant))!.OwnerId);
        await admin.RefusedAsync(HttpStatusCode.BadRequest, "BadRequest", HttpMethod.Post, "/api/import?ownerId=" + AdminId, "<x/>");
    }

    /// <summary>The file may be larger than the other calls.</summary>
    [TestMethod]
    public async Task Import_MayBeLargerThanOtherCalls()
    {
        var admin = await LogInAsync(AdminName);
        var file = $"<smp-data version=\"1.0\"><!--{new string('x', 3 * 1024 * 1024)}--></smp-data>";
        await admin.CallAsync(HttpMethod.Post, $"/api/import?ownerId={AdminId}&dry-run=true", file);
    }

    private static JsonObject NewSml() => new()
    {
        ["displayName"] = " Test SML ",
        ["dnsZone"] = "SML.example.org.",
        ["managementServiceUrl"] = "https://sml.example.org/edelivery-sml",
        ["urlSuffixManageSmp"] = "/manageservicemetadata",
        ["urlSuffixManageParticipant"] = "/manageparticipantidentifier",
        ["clientCertificateRequired"] = true,
    };

    private static async Task WaitAsync(AdminApiClient admin)
    {
        while ((bool)(await admin.GetAsync("/api/jobs/running"))["sml"]!)
        {
            await Task.Delay(50);
        }
    }

    private static async Task<string[]> ErrorsAsync(AdminApiClient client, HttpMethod method, string path, object body)
        => [.. (await client.CallAsync(method, path, body, HttpStatusCode.BadRequest))["errors"]!.AsArray().Select(e => $"{e!["field"]} {e["code"]}")];

    private async Task<AdminApiClient> LogInAsync(string userName)
    {
        var client = new AdminApiClient(Host.Client);
        await client.LoginAsync(userName);
        return client;
    }
}
