using System.IO.Compression;
using System.Net;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xena.Smp.Data;
using Xena.Smp.Data.Entities;
using Xena.Smp.Data.Managers;
using Xena.Smp.Data.Security;
using Xena.Smp.Domain;
using Xena.Smp.Identifiers;
using Xena.Smp.Server;
using Xena.Smp.Server.Rest;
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
            Assert.AreEqual("""{"sml":false,"directoryPush":true,"import":false,"export":false,"bulkChange":false}""", (await admin.GetAsync("/api/jobs/running")).ToJsonString());
        }

        Assert.AreEqual("""{"sml":false,"directoryPush":false,"import":false,"export":false,"bulkChange":false}""", (await admin.GetAsync("/api/jobs/running")).ToJsonString());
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

    [TestMethod]
    public async Task ServiceGroup_IsRegisteredInTheSmlAndUnregistered()
    {
        await Host.Get<ServiceGroupManager>().CreateAsync(UserId, Participant, null, null, false);
        var user = await LogInAsync(UserName);
        var path = "/api/service-group/sml?id=" + Uri.EscapeDataString(Id);
        await user.CallAsync(HttpMethod.Post, path, expected: HttpStatusCode.NoContent);
        Assert.IsTrue(Network.Participants.ContainsKey(Id));
        Assert.Contains("Failed to register", await RefusalAsync(user, HttpMethod.Post, path));
        await user.CallAsync(HttpMethod.Delete, path, expected: HttpStatusCode.NoContent);
        Assert.IsEmpty(Network.Participants);
        Assert.Contains("was not present in the SML", await RefusalAsync(user, HttpMethod.Delete, path));

        // without an answer nothing is taken back: it may have been registered before
        Network.LoseNextAnswer = true;
        Assert.Contains("Check the DNS later", await RefusalAsync(user, HttpMethod.Post, path));
        Assert.IsTrue(Network.Participants.ContainsKey(Id));
        await user.CallAsync(HttpMethod.Delete, path, expected: HttpStatusCode.NoContent);

        // the service group stays, whatever the SML says
        Assert.IsTrue(await Host.Get<ServiceGroupManager>().ContainsAsync(Participant));
        await user.RefusedAsync(HttpStatusCode.NotFound, "NotFound", HttpMethod.Post, "/api/service-group/sml?id=iso6523-actorid-upis%3A%3A9915%3Anone");
        Assert.IsEmpty(Network.Participants);

        await using (var db = await Db.OpenAsync())
        {
            var actions = await db.AuditItems.AsNoTracking().Where(a => a.Action!.Contains("-sml")).Select(a => a.Success).ToListAsync();
            Assert.HasCount(7, actions);
            Assert.AreEqual(3, actions.Count(a => a));
        }

        var settings = await Host.Get<SettingsManager>().GetAsync();
        await Host.Get<SettingsManager>().UpdateAsync(settings with { SmlEnabled = false });
        await user.RefusedAsync(HttpStatusCode.PreconditionFailed, "PreconditionFailed", HttpMethod.Post, path);
    }

    private static async Task<string> RefusalAsync(AdminApiClient client, HttpMethod method, string path)
    {
        using var response = await client.SendAsync(method, path);
        Assert.IsFalse(response.IsSuccessStatusCode);
        return await response.Content.ReadAsStringAsync();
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
        foreach (var (client, path, count) in new[] { (user, "own", 1), (user, "service-group?id=" + escaped, 1), (admin, "own", 0) })
        {
            await AssertExportAsync(client, "/api/export/" + path, count);
        }

        string? file = null;
        foreach (var (what, ownerId, count) in new[] { ("outboundMigrations", null, 0), ("owner", AdminId, 0), ("owner", UserId, 1), ("all", (string?)null, 1) })
        {
            var id = (string)(await admin.CallAsync(HttpMethod.Post, "/api/exports", new { what, ownerId, includeBusinessCards = true }, HttpStatusCode.Accepted))["jobId"]!;
            await WaitAsync(admin, "export");
            file = await AssertExportAsync(admin, $"/api/exports/{id}/file", count);
            var job = await admin.GetAsync("/api/jobs/" + id);
            Assert.IsTrue((bool)job["success"]!);
            StringAssert.Contains((string)job["description"]!, count + " service groups");
            Assert.AreEqual(string.Empty, (string?)job["result"]);
        }

        Assert.AreEqual(4, (int)(await admin.GetAsync("/api/exports"))["totalCount"]!);
        await admin.CallAsync(HttpMethod.Get, "/api/exports/x/file", expected: HttpStatusCode.NotFound);
        await admin.CallAsync(HttpMethod.Post, "/api/exports", new { what = "owner", ownerId = "nobody", includeBusinessCards = true }, HttpStatusCode.BadRequest);
        await admin.CallAsync(HttpMethod.Post, "/api/exports", new { what = "owner", ownerId = (string?)null, includeBusinessCards = true }, HttpStatusCode.BadRequest);
        using (var response = await admin.SendAsync(HttpMethod.Get, "/api/export/service-group?id=a%3A%3Ab"))
        {
            await AssertStatusAsync(HttpStatusCode.NotFound, response);
            Assert.IsNull(response.Content.Headers.ContentDisposition);
        }

        await Host.Get<ServiceGroupManager>().DeleteAsync(Participant, false);
        var (report, success) = await ImportAsync(admin, $"ownerId={AdminId}&dry-run=true", file!);
        Assert.IsTrue(success);
        Assert.IsTrue((bool)report["settings"]!["dryRun"]!);
        Assert.IsTrue(report["actions"]!.AsArray().Any(a => (string?)a!["participantID"] == Id));
        Assert.IsFalse(await ExistsAsync());
        (_, success) = await ImportAsync(admin, "ownerId=" + AdminId, file!);
        Assert.IsTrue(success);
        Assert.AreEqual(UserId, (await Host.Get<ServiceGroupManager>().GetAsync(Participant))!.OwnerId);
        (report, success) = await ImportAsync(admin, "ownerId=" + AdminId, "<smp-data version=\"1.0\"><servicegroup/></smp-data>");
        Assert.IsFalse(success);
        Assert.IsTrue(report["actions"]!.AsArray().Any(a => (string?)a!["level"] == "error"));
        await admin.RefusedAsync(HttpStatusCode.BadRequest, "BadRequest", HttpMethod.Post, "/api/import?ownerId=" + AdminId, "<x/>");
        await admin.CallAsync(HttpMethod.Get, "/api/import/x", expected: HttpStatusCode.NotFound);
    }

    /// <summary>The file may be larger than the other calls.</summary>
    [TestMethod]
    public async Task Import_MayBeLargerThanOtherCalls()
    {
        var admin = await LogInAsync(AdminName);
        await ImportAsync(admin, $"ownerId={AdminId}&dry-run=true", $"<smp-data version=\"1.0\"><!--{new string('x', 3 * 1024 * 1024)}--></smp-data>");
    }

    /// <summary>A server that stops ends the import at once: the other service groups are no failures of their own.</summary>
    [TestMethod]
    public async Task Import_StopsWithTheServer()
    {
        var serviceGroups = Host.Get<ServiceGroupManager>();
        await serviceGroups.CreateAsync(UserId, Participant, null, null, false);
        await serviceGroups.CreateAsync(UserId, new ParticipantIdentifier(Participant.Scheme, "9915:second"), null, null, false);
        var admin = await LogInAsync(AdminName);
        string id;
        string file;
        using (var response = await (await LogInAsync(UserName)).SendAsync(HttpMethod.Get, "/api/export/own"))
        {
            file = await response.Content.ReadAsStringAsync();
        }

        await using (var db = await Host.Get<IDbContextFactory<SmpDbContext>>().CreateDbContextAsync())
        {
            await using var transaction = await db.Database.BeginTransactionAsync();
            await db.Database.ExecuteSqlRawAsync("SELECT 1 FROM smp_service_group FOR UPDATE");
            id = (string)(await admin.CallAsync(HttpMethod.Post, $"/api/import?ownerId={AdminId}&overwrite-existing=true", file, HttpStatusCode.Accepted))["jobId"]!;
            await Task.Delay(300);
            await Host.Get<SmpBackgroundWork>().StopAsync(new CancellationToken(true));
        }

        var errors = (await admin.GetAsync("/api/import/" + id))["actions"]!.AsArray().Where(a => (string?)a!["level"] == "error").ToList();
        Assert.HasCount(1, errors);
        StringAssert.Contains((string?)errors[0]!["message"], "the server stops");
    }

    /// <summary>The files of old exports are deleted when another one starts; other jobs stay.</summary>
    [TestMethod]
    public async Task Export_DeletesOldFiles()
    {
        var jobs = Host.Get<LongRunningJobManager>();
        foreach (var (id, type) in new[] { ("old", SmpExchangeApi.ExportJobType), ("other", SmpExchangeApi.ImportJobType) })
        {
            await jobs.AddAsync(new SmpJobResult(id, type, "x", DateTimeOffset.UtcNow.AddDays(-31), DateTimeOffset.UtcNow.AddDays(-31), true, AdminId, "text", "x"));
        }

        var admin = await LogInAsync(AdminName);
        await admin.CallAsync(HttpMethod.Post, "/api/exports", new { what = "all", ownerId = (string?)null, includeBusinessCards = false }, HttpStatusCode.Accepted);
        await WaitAsync(admin, "export");
        Assert.IsNull(await jobs.GetAsync("old"));
        Assert.IsNotNull(await jobs.GetAsync("other"));

        // an import that ended without a report tells why
        var report = await admin.GetAsync("/api/import/other");
        Assert.AreEqual("x", (string?)report["actions"]![0]!["message"]);
        Assert.AreEqual("error", (string?)report["actions"]![0]!["level"]);
    }

    /// <summary>The lock is of the cluster: a second export waits for its turn.</summary>
    [TestMethod]
    public async Task Jobs_RunOneAtATime()
    {
        var admin = await LogInAsync(AdminName);
        await using (await SmpClusterLock.TryAcquireAsync(Host.Get<IDbContextFactory<SmpDbContext>>(), SmpClusterLock.ServiceGroupExport))
        {
            Assert.IsTrue((bool)(await admin.GetAsync("/api/jobs/running"))["export"]!);
            await admin.CallAsync(HttpMethod.Post, "/api/exports", new { what = "all", ownerId = (string?)null, includeBusinessCards = false }, HttpStatusCode.ServiceUnavailable);
        }
    }

    // ---- bulk changes

    [TestMethod]
    public async Task BulkChange_ListsAndReplacesValues()
    {
        await Host.Get<ServiceGroupManager>().CreateAsync(UserId, Participant, null, null, false);
        var information = Host.Get<ServiceInformationManager>();
        await information.MergeAsync(new SmpServiceInformation(
            Participant, Invoice, [new SmpProcess(Billing, [new SmpEndpoint(SmpEndpoint.CreateUniqueId(), "peppol-transport-as4-v2_0", "https://old.example.org/as4", Certificate)])]));
        var admin = await LogInAsync(AdminName);

        var row = (await admin.GetAsync("/api/bulk-changes/url")).AsArray().Single()!;
        Assert.AreEqual("https://old.example.org/as4", (string?)row["key"]);
        Assert.AreEqual(1, (int)row["endpointCount"]!);
        var detail = await admin.GetAsync("/api/bulk-changes/url/value?key=" + Uri.EscapeDataString((string)row["key"]!));
        CollectionAssert.AreEqual(new[] { Id }, detail["serviceGroupIds"]!.AsArray().Select(n => (string)n!).ToArray());
        var job = await ChangeAsync("url", new { oldURL = (string)detail["text"]!, newURL = "https://new.example.org/as4", serviceGroupID = Id });
        Assert.IsTrue((bool)job["success"]!);
        StringAssert.StartsWith((string)job["result"]!, "1 endpoint was changed");
        Assert.AreEqual("https://new.example.org/as4", (string?)(await admin.GetAsync("/api/bulk-changes/url")).AsArray().Single()!["key"]);
        await admin.CallAsync(HttpMethod.Get, "/api/bulk-changes/url/value?key=" + Uri.EscapeDataString((string)row["key"]!), expected: HttpStatusCode.NotFound);

        // a certificate is found by its hash, and its text is what the change takes
        row = (await admin.GetAsync("/api/bulk-changes/certificate")).AsArray().Single()!;
        Assert.IsTrue((bool)row["certificate"]!["isValid"]!);
        Assert.AreEqual(64, ((string)row["key"]!).Length);
        var old = (string)(await admin.GetAsync("/api/bulk-changes/certificate/value?key=" + row["key"]))["text"]!;
        job = await ChangeAsync("certificate", new { oldCertificate = old, newCertificate = TestKeys.Ec.ExportCertificatePem() });
        StringAssert.Contains((string)job["result"]!, "CN=Xena SMP Test EC");
        StringAssert.Contains((string?)(await admin.GetAsync("/api/bulk-changes/certificate")).AsArray().Single()!["name"], "CN=Xena SMP Test EC");

        row = (await admin.GetAsync("/api/bulk-changes/servicevalidity")).AsArray().Single()!;
        job = await ChangeAsync("servicevalidity", new { documentTypeID = (string)row["key"]!, serviceExpirationDate = "2030-01-31" });
        StringAssert.Contains((string)job["result"]!, "Valid to: 2030-01-31");
        Assert.IsNotNull((await information.GetAllOfServiceGroupAsync(Participant))[0].Processes[0].Endpoints[0].ServiceExpiration);

        await admin.RefusedAsync(HttpStatusCode.BadRequest, "BadRequest", HttpMethod.Post, "/api/bulk-changes/url", new { oldURL = "https://a.example.org", newURL = "x" });
        await admin.CallAsync(HttpMethod.Get, "/api/bulk-changes/nothing", expected: HttpStatusCode.NotFound);

        async Task<JsonNode> ChangeAsync(string kind, object body)
        {
            var id = (string)(await admin.CallAsync(HttpMethod.Post, "/api/bulk-changes/" + kind, body, HttpStatusCode.Accepted))["jobId"]!;
            await WaitAsync(admin, "bulkChange");
            return await admin.GetAsync("/api/jobs/" + id);
        }
    }

    [TestMethod]
    public async Task BulkChange_Owner()
    {
        var serviceGroups = Host.Get<ServiceGroupManager>();
        var second = new ParticipantIdentifier(Participant.Scheme, "9915:second");
        var third = new ParticipantIdentifier(Participant.Scheme, "9915:third");
        await serviceGroups.CreateAsync(UserId, Participant, "<a xmlns=\"urn:x\"/>", null, false);
        await serviceGroups.CreateAsync(UserId, second, null, null, false);
        await serviceGroups.CreateAsync(AdminId, third, null, null, false);
        var admin = await LogInAsync(AdminName);
        var rows = (await admin.GetAsync("/api/bulk-changes/owner")).AsArray();
        Assert.AreEqual(2, (int)rows.Single(r => (string?)r!["name"] == UserName)!["serviceGroupCount"]!);

        foreach (object body in new object[] { new { oldOwnerID = UserId }, new { oldOwnerID = UserId, newOwnerID = UserId }, new { oldOwnerID = UserId, newOwnerID = "x" }, new { oldOwnerID = UserId, newOwnerID = AdminId, serviceGroupIDs = Array.Empty<string>() } })
        {
            await admin.CallAsync(HttpMethod.Post, "/api/bulk-changes/owner", body, HttpStatusCode.BadRequest);
        }

        // one of another owner is left out
        await admin.CallAsync(HttpMethod.Post, "/api/bulk-changes/owner", new { oldOwnerID = UserId, newOwnerID = AdminId, serviceGroupIDs = new[] { Id, third.UriEncoded } }, HttpStatusCode.Accepted);
        await WaitAsync(admin, "bulkChange");
        var changed = (await serviceGroups.GetAsync(Participant))!;
        Assert.AreEqual(AdminId, changed.OwnerId);
        StringAssert.Contains(changed.Extensions.ToJsonString(), "urn:x");
        Assert.AreEqual(UserId, (await serviceGroups.GetAsync(second))!.OwnerId);

        // many names are more than other calls may have
        await admin.CallAsync(HttpMethod.Post, "/api/bulk-changes/owner", new { oldOwnerID = UserId, newOwnerID = AdminId, serviceGroupIDs = Enumerable.Range(0, 60_000).Select(i => $"{Participant.Scheme}::9915:{i}") }, HttpStatusCode.Accepted);
        await WaitAsync(admin, "bulkChange");
        Assert.AreEqual(1, await serviceGroups.ChangeOwnerAsync(UserId, AdminId, null));
        Assert.AreEqual(3, await serviceGroups.GetCountOfOwnerAsync(AdminId));
    }

    private static async Task<string> AssertExportAsync(AdminApiClient client, string path, int count)
    {
        using var response = await client.SendAsync(HttpMethod.Get, path);
        await AssertStatusAsync(HttpStatusCode.OK, response);
        StringAssert.Matches(response.Content.Headers.ContentDisposition!.FileName, new("^\"?smp-data-[0-9]{8}-[0-9]{6}[.]xml\"?$"));
        var text = await response.Content.ReadAsStringAsync();
        Assert.AreEqual(count, System.Xml.Linq.XDocument.Parse(text).Root!.Elements("servicegroup").Count(), path);
        return text;
    }

    private static async Task<(JsonNode Report, bool Success)> ImportAsync(AdminApiClient admin, string query, string file)
    {
        var id = (string)(await admin.CallAsync(HttpMethod.Post, "/api/import?" + query, file, HttpStatusCode.Accepted))["jobId"]!;
        await WaitAsync(admin, "import");
        return (await admin.GetAsync("/api/import/" + id), (bool)(await admin.GetAsync("/api/jobs/" + id))["success"]!);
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

    private static async Task WaitAsync(AdminApiClient admin, string job = "sml")
    {
        while ((bool)(await admin.GetAsync("/api/jobs/running"))[job]!)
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
