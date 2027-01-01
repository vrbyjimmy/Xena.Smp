using System.Net;
using System.Xml.Linq;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Xena.Smp.Data;
using Xena.Smp.Data.Managers;
using Xena.Smp.Domain;
using Xena.Smp.Identifiers;
using Xena.Smp.Server;
using Xena.Smp.Server.Sml;
using Xena.Smp.Sml;

namespace Xena.Smp.Tests;

/// <summary>Base of the tests with the fake SML and Peppol Directory, both enabled in the settings.</summary>
public abstract class PeppolNetworkTestBase : ManagementApiTestBase
{
    internal FakePeppolNetwork Network { get; } = new();

    internal FakeNaptrResolver Dns { get; } = new();

    internal static string Id => Participant.UriEncoded;

    internal override Dictionary<string, string?>? HostSettings => new()
    {
        ["Smp:Sml:SmpId"] = FakePeppolNetwork.SmpId,
        ["Smp:Sml:RepairChunkSize"] = "2",
        ["Smp:PublicUrl"] = "https://smp.example.org",
        ["Smp:Settings:SmlEnabled"] = "true",
        ["Smp:Settings:SmlInfoId"] = FakePeppolNetwork.Sml.Id,
        ["Smp:Settings:DirectoryHostName"] = FakePeppolNetwork.DirectoryUrl,
    };

    internal override void ConfigureHost(IServiceCollection services)
    {
        services.TryAddSingleton(p => new SmpOutboundHttp(p.GetRequiredService<SmpSigningKey>(), Network));
        services.TryAddSingleton<INaptrResolver>(Dns);
    }

    [TestInitialize]
    public async Task AddFakeSmlAsync()
    {
        await using var db = await Db.OpenAsync();
        var sml = FakePeppolNetwork.Sml;
        db.SmlInfos.Add(new Data.Entities.SmlInfoRow
        {
            Id = sml.Id,
            DisplayName = sml.DisplayName,
            DnsZone = sml.DnsZone,
            ServiceUrl = sml.ManagementServiceUrl,
            ManageSmp = sml.UrlSuffixManageSmp,
            ManageParticipant = sml.UrlSuffixManageParticipant,
            ClientCertificateRequired = true,
        });
        await db.SaveChangesAsync();
    }

    internal Task<HttpResponseMessage> PutServiceGroupAsync(ParticipantIdentifier? participant = null, string query = "")
        => AsUserAsync(HttpMethod.Put, Path(participant ?? Participant) + query, ServiceGroupXml(participant ?? Participant));

    internal Task<bool> ExistsAsync(ParticipantIdentifier? participant = null) => Host.Get<ServiceGroupManager>().ContainsAsync(participant ?? Participant);

    internal static ParticipantIdentifier P(string value) => new("iso6523-actorid-upis", value);
}

/// <summary>The registration in the SML by the REST API and the services around it.</summary>
[TestClass]
public sealed class SmlTests : PeppolNetworkTestBase
{
    [TestMethod]
    public async Task ServiceGroup_IsRegisteredAndRemoved()
    {
        await AssertStatusAsync(HttpStatusCode.OK, await PutServiceGroupAsync());
        Assert.AreEqual(FakePeppolNetwork.SmpId, Network.Participants[Id]);
        await AssertStatusAsync(HttpStatusCode.OK, await PutServiceGroupAsync());
        await AssertStatusAsync(HttpStatusCode.OK, await AsUserAsync(HttpMethod.Delete, Path(Participant)));
        Assert.IsEmpty(Network.Participants);
        CollectionAssert.AreEqual(new[] { "manageparticipantidentifier createIn", "manageparticipantidentifier deleteIn" }, Network.CallsSnapshot.ToArray());
    }

    [TestMethod]
    public async Task ServiceGroup_WithoutSml_ByQueryParameterOrSetting()
    {
        await AssertStatusAsync(HttpStatusCode.OK, await PutServiceGroupAsync(query: "?create-in-sml=false"));
        await AssertStatusAsync(HttpStatusCode.OK, await AsUserAsync(HttpMethod.Delete, Path(Participant) + "?delete-in-sml=false"));
        await SetSettingsAsync(s => s with { SmlEnabled = false });
        await AssertStatusAsync(HttpStatusCode.OK, await PutServiceGroupAsync());
        Assert.IsEmpty(Network.CallsSnapshot);
    }

    [TestMethod]
    public async Task ServiceGroup_SmlRefuses_IsNotCreatedAndTheReasonIsTold()
    {
        Network.Participants[Id] = "OTHER-SMP";
        var response = await PutServiceGroupAsync();
        await AssertStatusAsync(HttpStatusCode.InternalServerError, response);
        StringAssert.Contains(await response.Content.ReadAsStringAsync(), "does already exist");
        Assert.IsFalse(await ExistsAsync());

        Network.Intercept = _ => new HttpResponseMessage(HttpStatusCode.BadGateway) { Content = new StringContent("<html/>") };
        response = await PutServiceGroupAsync();
        await AssertStatusAsync(HttpStatusCode.InternalServerError, response);
        StringAssert.Contains(await response.Content.ReadAsStringAsync(), "502");
        Network.Intercept = _ => FakePeppolNetwork.Fault("UnauthorizedFault", "who are you");
        StringAssert.Contains(await (await PutServiceGroupAsync()).Content.ReadAsStringAsync(), "invalid credentials! - who are you");
    }

    [TestMethod]
    public async Task ServiceGroup_DeleteRefusedBySml_Stays()
    {
        await AssertStatusAsync(HttpStatusCode.OK, await PutServiceGroupAsync());
        Network.Participants.Clear();
        var response = await AsUserAsync(HttpMethod.Delete, Path(Participant));
        await AssertStatusAsync(HttpStatusCode.InternalServerError, response);
        StringAssert.Contains(await response.Content.ReadAsStringAsync(), "was not present in the SML");
        Assert.IsTrue(await ExistsAsync());
    }

    [TestMethod]
    public async Task ServiceGroup_DatabaseRefuses_RegistrationIsTakenBack()
    {
        var groups = Host.Get<ServiceGroupManager>();
        await groups.CreateAsync(UserId, Participant, null, null, true);
        await Assert.ThrowsAsync<SmpServerException>(() => groups.CreateAsync(new string('x', 500), P("9915:other"), null, null, true));
        CollectionAssert.AreEqual(new[] { Id }, Network.Participants.Keys.ToArray());
    }

    /// <summary>The database is gone when the change is taken back, and so are the settings that tell which SML it was.</summary>
    [TestMethod]
    public async Task ServiceGroup_DatabaseIsGone_TheSmlIsStillCorrected()
    {
        async Task RenameAsync(FormattableString sql)
        {
            await using var db = await Db.OpenAsync();
            await db.Database.ExecuteSqlAsync(sql);
        }

        var broken = false;
        Network.Before = async _ =>
        {
            if (!broken)
            {
                broken = true;
                await RenameAsync($"ALTER TABLE smp_settings RENAME TO gone; ALTER TABLE smp_ownership RENAME TO gone_owner");
            }
        };
        await AssertStatusAsync(HttpStatusCode.InternalServerError, await PutServiceGroupAsync());
        CollectionAssert.AreEqual(new[] { "manageparticipantidentifier createIn", "manageparticipantidentifier deleteIn" }, Network.CallsSnapshot.ToArray());
        Assert.IsEmpty(Network.Participants);
        await RenameAsync($"ALTER TABLE gone RENAME TO smp_settings; ALTER TABLE gone_owner RENAME TO smp_ownership");
        await AssertStatusAsync(HttpStatusCode.OK, await PutServiceGroupAsync());
    }

    /// <summary>The SML does its work, but the answer gets lost: the work is taken back, so that the call can be repeated.</summary>
    [TestMethod]
    public async Task ServiceGroup_LostAnswerOfTheSml_IsTakenBack()
    {
        Network.LoseNextAnswer = true;
        var response = await PutServiceGroupAsync();
        await AssertStatusAsync(HttpStatusCode.InternalServerError, response);
        Assert.IsFalse((await response.Content.ReadAsStringAsync()).Contains("not known", StringComparison.Ordinal));
        Assert.IsEmpty(Network.Participants);
        await AssertStatusAsync(HttpStatusCode.OK, await PutServiceGroupAsync());

        // a deletion is not taken back, but the way on is told
        Network.LoseNextAnswer = true;
        response = await AsUserAsync(HttpMethod.Delete, Path(Participant));
        await AssertStatusAsync(HttpStatusCode.InternalServerError, response);
        StringAssert.Contains(await response.Content.ReadAsStringAsync(), "delete-in-sml=false");
        Assert.IsTrue(await ExistsAsync());
        Assert.IsEmpty(Network.Participants);
        await AssertStatusAsync(HttpStatusCode.OK, await AsUserAsync(HttpMethod.Delete, Path(Participant) + "?delete-in-sml=false"));

        // no connection at all, or an SML that may still be working on it: nobody knows
        Network.Intercept = _ => throw new HttpRequestException("no route");
        StringAssert.Contains(await (await PutServiceGroupAsync()).Content.ReadAsStringAsync(), "create-in-sml=false");
        Network.Intercept = call => call.EndsWith("createIn", StringComparison.Ordinal) ? new HttpResponseMessage(HttpStatusCode.GatewayTimeout) : null;
        StringAssert.Contains(await (await PutServiceGroupAsync()).Content.ReadAsStringAsync(), "create-in-sml=false");
    }

    /// <summary>The same call again on another node while the SML is slow: it must not take back what the first one did.</summary>
    [TestMethod]
    public async Task ServiceGroup_TwoCallsAtOnce_OnlyOneGoesToTheSml()
    {
        var node = await StartAsync(HostSettings, services: ConfigureHost);
        foreach (var (method, body) in new[] { (HttpMethod.Put, ServiceGroupXml(Participant)), (HttpMethod.Delete, null) })
        {
            var reached = new TaskCompletionSource();
            var release = new TaskCompletionSource();
            Network.Before = _ =>
            {
                reached.TrySetResult();
                return release.Task;
            };
            var first = AsUserAsync(method, Path(Participant), body);
            await reached.Task;
            await AssertStatusAsync(HttpStatusCode.Conflict, await SendAsync(method, Path(Participant), Basic(UserName), body, host: node));
            release.SetResult();
            await AssertStatusAsync(HttpStatusCode.OK, await first);
        }

        Assert.HasCount(2, Network.CallsSnapshot);
        Assert.IsEmpty(Network.Participants);
    }

    /// <summary>More calls at once than PgBouncer has connections: none waits for the connection of another.</summary>
    [TestMethod]
    public async Task ServiceGroups_ManyAtOnceAndASlowSml_AllSucceed()
    {
        var running = 0;
        var most = 0;
        Network.Before = async _ =>
        {
            InterlockedMax(ref most, Interlocked.Increment(ref running));
            await Task.Delay(100);
            Interlocked.Decrement(ref running);
        };
        var participants = Enumerable.Range(0, 40).Select(i => P("9915:many" + i)).ToArray();
        foreach (var response in await Task.WhenAll(participants.Select(p => PutServiceGroupAsync(p))))
        {
            await AssertStatusAsync(HttpStatusCode.OK, response);
        }

        Assert.HasCount(40, Network.Participants);
        foreach (var response in await Task.WhenAll(participants.Select(p => AsUserAsync(HttpMethod.Delete, Path(p)))))
        {
            await AssertStatusAsync(HttpStatusCode.OK, response);
        }

        Assert.IsEmpty(Network.Participants);
        Assert.AreEqual(4, most);

        // the SML is switched off while calls wait: those are not registered any more
        var release = new TaskCompletionSource();
        var reached = 0;
        var full = new TaskCompletionSource();
        Network.Before = _ =>
        {
            if (Interlocked.Increment(ref reached) == 4)
            {
                full.SetResult();
            }

            return release.Task;
        };
        var calls = participants[..10].Select(p => PutServiceGroupAsync(p)).ToArray();
        await full.Task;
        await SetSettingsAsync(s => s with { SmlEnabled = false });
        release.SetResult();
        foreach (var response in await Task.WhenAll(calls))
        {
            await AssertStatusAsync(HttpStatusCode.OK, response);
        }

        Assert.HasCount(4, Network.Participants);

        static void InterlockedMax(ref int target, int value)
        {
            for (var old = Volatile.Read(ref target); value > old; old = Volatile.Read(ref target))
            {
                Interlocked.CompareExchange(ref target, value, old);
            }
        }
    }

    [TestMethod]
    public async Task Repair_LeavesWhatChangesWhileItRuns_AndTellsWhatItDidWhenStopped()
    {
        foreach (var name in new[] { "9915:o1", "9915:o2", "9915:o3", "9915:o4", "9915:o5" })
        {
            Network.Participants[P(name).UriEncoded] = FakePeppolNetwork.SmpId;
        }

        var reconciliation = Host.Get<SmlReconciliation>();
        var job = await reconciliation.SyncAsync(AdminId);
        using var stop = new CancellationTokenSource();
        var calls = 0;
        Network.Before = async _ =>
        {
            if (++calls == 1)
            {
                await Host.Get<ServiceGroupManager>().CreateAsync(UserId, P("9915:o3"), null, null, false);
            }
            else
            {
                await stop.CancelAsync();
            }
        };
        await Assert.ThrowsAsync<OperationCanceledException>(() => reconciliation.RepairAsync(job.Id, SmlRepairAction.RemoveOrphans, null, AdminId, stop.Token));
        CollectionAssert.AreEquivalent(new[] { P("9915:o3").UriEncoded, P("9915:o5").UriEncoded }, Network.Participants.Keys.ToArray());
        var result = (await Host.Get<LongRunningJobManager>().GetAllAsync(SmlReconciliation.RepairJobType)).Single();
        Assert.IsFalse(result.Success);
        StringAssert.Contains(result.Result, "OK - " + P("9915:o4").UriEncoded);
        StringAssert.Contains(result.Result, "It was stopped before its end\n\nSucceeded: 3\nAlready done: 1\nFailed: 0");
    }

    [TestMethod]
    public async Task Sml_NotConfigured_IsTold()
    {
        await SetSettingsAsync(s => s with { SmlInfoId = null });
        var response = await PutServiceGroupAsync();
        await AssertStatusAsync(HttpStatusCode.InternalServerError, response);
        StringAssert.Contains(await response.Content.ReadAsStringAsync(), "no SML is available");
        await AssertStatusAsync(HttpStatusCode.PreconditionFailed, await AsUserAsync(HttpMethod.Put, "/migration/outbound/start/" + Uri.EscapeDataString(Id)));
    }

    [TestMethod]
    public async Task Publisher_RegisterUpdateReadUnregister()
    {
        var registration = Host.Get<SmlPublisherRegistration>();
        Assert.AreEqual(SmlRegistrationState.NotRegistered, (await registration.GetRegistrationAsync())!.State);
        await registration.RegisterAsync();
        Assert.AreEqual(("https://smp.example.org", "1.1.1.1"), Network.Publishers[FakePeppolNetwork.SmpId]);
        var read = await registration.GetRegistrationAsync();
        Assert.AreEqual((SmlRegistrationState.Registered, "https://smp.example.org"), (read!.State, read.LogicalAddress));

        // cached until it changes
        var calls = Network.CallsSnapshot.Count;
        await registration.GetRegistrationAsync();
        Assert.HasCount(calls, Network.CallsSnapshot);
        await registration.UpdateAsync("http://new.example.org");
        Assert.AreEqual("http://new.example.org", (await registration.GetRegistrationAsync())!.LogicalAddress);
        await Assert.ThrowsExactlyAsync<SmpBadRequestException>(() => registration.UpdateAsync("ftp://x"));

        await AssertStatusAsync(HttpStatusCode.OK, await PutServiceGroupAsync());
        Assert.AreEqual((1, false), await registration.CountFirstPageAsync());
        await registration.UnregisterAsync();
        Assert.IsEmpty(Network.Participants);
        Assert.AreEqual(SmlRegistrationState.NotRegistered, (await registration.GetRegistrationAsync())!.State);

        Network.Intercept = _ => FakePeppolNetwork.Fault("InternalErrorFault", "broken");
        StringAssert.Contains((await Assert.ThrowsExactlyAsync<SmpSmlException>(() => registration.RegisterAsync())).Message, "broken");
        Assert.AreEqual((SmlRegistrationState.CheckFailed, "broken"), (await registration.GetRegistrationAsync()) is { } failed ? (failed.State, failed.Error) : default);
        Network.Intercept = null;
        Assert.AreEqual(SmlRegistrationState.NotRegistered, (await registration.GetRegistrationAsync())!.State, "a failure is not kept");
        await using var db = await Db.OpenAsync();
        Assert.AreEqual(1, await db.AuditItems.CountAsync(a => !a.Success && a.Action!.Contains("smp-sml-create")));
    }

    [TestMethod]
    public async Task CertificateChange_IsCheckedAndAnnounced()
    {
        var registration = Host.Get<SmlPublisherRegistration>();
        var pem = TestKeys.Rsa.ExportCertificatePem();
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        await Assert.ThrowsExactlyAsync<SmpBadRequestException>(() => registration.PrepareCertificateChangeAsync("no certificate", null));
        await Assert.ThrowsExactlyAsync<SmpBadRequestException>(() => registration.PrepareCertificateChangeAsync(pem, null), "is valid already");
        await Assert.ThrowsExactlyAsync<SmpBadRequestException>(() => registration.PrepareCertificateChangeAsync(pem, today));
        await Assert.ThrowsExactlyAsync<SmpBadRequestException>(() => registration.PrepareCertificateChangeAsync(pem, today.AddYears(3)));
        Assert.IsNull(Network.CertificateChange);
        await registration.PrepareCertificateChangeAsync(pem, today.AddDays(5));
        XNamespace ns = "ec:services:wsdl:BDMSL:data:1.0";
        Assert.AreEqual(pem.Trim(), Network.CertificateChange!.Element(ns + "newCertificatePublicKey")!.Value.Trim());
        Assert.AreEqual(today.AddDays(5).ToString("yyyy-MM-dd", null), Network.CertificateChange.Element(ns + "migrationDate")!.Value);
    }

    [TestMethod]
    public async Task Sync_FindsTheDifferences_AndRepairsThem()
    {
        var groups = Host.Get<ServiceGroupManager>();
        foreach (var name in new[] { "9915:a", "9915:b", "9915:c", "9915:missing1", "9915:missing2", "9915:missing3" })
        {
            await groups.CreateAsync(UserId, P(name), null, null, false);
        }

        foreach (var name in new[] { "9915:A", "9915:b", "9915:c", "9915:orphan1", "9915:orphan2", "9915:orphan3" })
        {
            Network.Participants[P(name).UriEncoded] = FakePeppolNetwork.SmpId;
        }

        // registered by a call whose answer was lost: a list with it is refused
        Network.Participants[P("9915:foreign").UriEncoded] = "OTHER-SMP";
        var reconciliation = Host.Get<SmlReconciliation>();
        var job = await reconciliation.SyncAsync(AdminId);
        var summary = SmlReconciliation.GetSummary(job)!;
        Assert.AreEqual((3, 6, 6, 3, 3), (summary.SmlPageCount, summary.SmlParticipantCount, summary.LocalParticipantCount, summary.MissingInSmlCount, summary.OrphansInSmlCount));
        var report = SmlReconciliation.GetReport(job)!;
        CollectionAssert.AreEqual(
            new[] { "9915:missing1", "9915:missing2", "9915:missing3" }.Select(v => P(v).UriEncoded).ToArray(), SmlSyncReport.ReadLines(report, SmlSyncReport.EntryMissingInSml).ToArray());
        Assert.HasCount(6, SmlSyncReport.ReadLines(report, SmlSyncReport.EntryAllInSml));

        // changes since the report: one is registered, one deleted, one created
        Network.Participants[P("9915:missing1").UriEncoded] = FakePeppolNetwork.SmpId;
        await groups.DeleteAsync(P("9915:missing3"));
        var repair = await reconciliation.RepairAsync(job.Id, SmlRepairAction.RegisterMissing, null, AdminId);
        StringAssert.Contains(repair.Result, "Succeeded: 1\nAlready done: 2\nFailed: 0");
        Assert.IsTrue(Network.Participants.ContainsKey(P("9915:missing2").UriEncoded));
        Assert.IsFalse(Network.Participants.ContainsKey(P("9915:missing3").UriEncoded));

        var onlyOne = new HashSet<string> { P("9915:orphan1").UriEncoded };
        var create = await reconciliation.RepairAsync(job.Id, SmlRepairAction.CreateLocally, onlyOne, AdminId);
        StringAssert.Contains(create.Result, "Succeeded: 1\n");
        Assert.AreEqual(AdminId, (await groups.GetAsync(P("9915:orphan1")))!.OwnerId);

        var remove = await reconciliation.RepairAsync(job.Id, SmlRepairAction.RemoveOrphans, null, AdminId);
        StringAssert.Contains(remove.Result, "Succeeded: 2\nAlready done: 1\nFailed: 0");
        Assert.IsTrue(Network.Participants.ContainsKey(P("9915:orphan1").UriEncoded), "it has a service group now");

        // another node has the results too
        var node = await StartAsync(HostSettings, services: ConfigureHost);
        Assert.HasCount(1, await node.Get<LongRunningJobManager>().GetAllAsync(SmlReconciliation.SyncJobType));
        Assert.HasCount(3, await node.Get<LongRunningJobManager>().GetAllAsync(SmlReconciliation.RepairJobType));
        Assert.AreEqual(job.Id, (await node.Get<LongRunningJobManager>().GetAsync(job.Id))!.Id);

        await SetSettingsAsync(s => s with { SmlInfoId = "peppoltest" });
        await Assert.ThrowsExactlyAsync<SmpConflictException>(() => reconciliation.RepairAsync(job.Id, SmlRepairAction.RemoveOrphans, null, AdminId));
        await Assert.ThrowsExactlyAsync<SmpNotFoundException>(() => reconciliation.RepairAsync("none", SmlRepairAction.RemoveOrphans, null, AdminId));
    }

    [TestMethod]
    public async Task Sync_RunsOnceInTheCluster_AndStoresFailures()
    {
        var release = new TaskCompletionSource();
        Network.Before = _ => release.Task;
        var reconciliation = Host.Get<SmlReconciliation>();
        var id = await reconciliation.StartSyncAsync(AdminId);
        var node = await StartAsync(HostSettings, services: ConfigureHost);
        await Assert.ThrowsExactlyAsync<SmpServiceUnavailableException>(() => node.Get<SmlReconciliation>().SyncAsync(AdminId));

        // a page twice: the list would never end
        Network.Intercept = _ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("""<e:Envelope xmlns:e="http://schemas.xmlsoap.org/soap/envelope/"><e:Body><ParticipantIdentifierPage xmlns="http://busdox.org/serviceMetadata/locator/1.0/"><NextPageIdentifier>7</NextPageIdentifier></ParticipantIdentifierPage></e:Body></e:Envelope>"""),
        };
        release.SetResult();
        var jobs = Host.Get<LongRunningJobManager>();
        SmpJobResult? job = null;
        for (var i = 0; i < 100 && job is null; i++)
        {
            await Task.Delay(50);
            job = await jobs.GetAsync(id);
        }

        Assert.IsFalse(job!.Success);
        StringAssert.Contains(job.Result, "twice");
        Assert.IsNull(SmlReconciliation.GetSummary(job));
    }

    /// <summary>The Peppol test SML answers so for an SMP that has no participants yet.</summary>
    [TestMethod]
    public async Task Sync_TakesAnEmptySoapBodyAsNoParticipants_ButNotAnEmptyAnswer()
    {
        var content = """<soap:Envelope xmlns:soap="http://schemas.xmlsoap.org/soap/envelope/"><soap:Body/></soap:Envelope>""";
        Network.Intercept = _ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(content) };
        Assert.AreEqual((0, false), await Host.Get<SmlPublisherRegistration>().CountFirstPageAsync());
        var reconciliation = Host.Get<SmlReconciliation>();
        var job = await reconciliation.SyncAsync(AdminId);
        Assert.IsTrue(job.Success, job.Result);
        Assert.AreEqual(0, SmlReconciliation.GetSummary(job)!.SmlParticipantCount);

        // no SOAP at all says nothing: with an empty list every participant would look missing
        content = string.Empty;
        await Assert.ThrowsExactlyAsync<SmpSmlException>(() => Host.Get<SmlPublisherRegistration>().CountFirstPageAsync());
        await Assert.ThrowsExactlyAsync<SmpSmlException>(() => reconciliation.SyncAsync(AdminId));
    }

    [TestMethod]
    public async Task Sync_DeletesOldReports()
    {
        var jobs = Host.Get<LongRunningJobManager>();
        var old = new SmpJobResult("old", SmlReconciliation.SyncJobType, "x", DateTimeOffset.UtcNow.AddDays(-31), DateTimeOffset.UtcNow, true, AdminId, "text", "bad \u0001 character");
        await jobs.AddAsync(old);
        await jobs.AddAsync(old with { Id = "new", Start = DateTimeOffset.UtcNow.AddDays(-29) });
        await Host.Get<SmlReconciliation>().SyncAsync(AdminId);
        Assert.IsNull(await jobs.GetAsync("old"));
        Assert.AreEqual("bad  character", (await jobs.GetAsync("new"))!.Result);
    }

    [TestMethod]
    public void DnsOptions_TakeTheServersOfTheSystemWithoutOwnOnes()
    {
        var system = NaptrResolver.CreateOptions([]);
        Assert.IsTrue(system.AutoResolveNameServers);
        Assert.IsEmpty(system.NameServers);

        var own = NaptrResolver.CreateOptions([System.Net.IPAddress.Parse("192.0.2.53")]);
        Assert.IsFalse(own.AutoResolveNameServers);
        Assert.AreEqual("192.0.2.53", own.NameServers.Single().Address);
        Assert.IsFalse(own.UseCache);
    }

    [TestMethod]
    public async Task DnsCheck_TellsRegisteredMissingAndFailed()
    {
        ParticipantIdentifier[] all = [P("9915:one"), P("9915:two"), P("9915:three")];
        var names = all.Select(p => BdxlLookup.GetDnsName(p, FakePeppolNetwork.Sml.DnsZone)).ToArray();
        Dns.Records[names[0]] = [new(100, 20, "U", "Meta:SMP", "!.*!https://second.example.org!"), new(100, 10, "u", "meta:smp", "!^.*$!https://smp.example.org!"), new(1, 1, "U", "Other", "!.*!https://x!")];
        Dns.Failing.Add(names[2]);
        var result = await Host.Get<SmpDnsChecker>().CheckAsync(all);
        CollectionAssert.AreEqual(new[] { DnsCheckState.Resolved, DnsCheckState.NotRegistered, DnsCheckState.LookupFailed }, result.Select(r => r.State).ToArray());
        Assert.AreEqual("https://smp.example.org", result[0].SmpUrl);
        Assert.IsEmpty(await Host.Get<SmpDnsChecker>().CheckAsync([]));
    }

    [TestMethod]
    public async Task Import_RegistersNewServiceGroupsOnly()
    {
        await CreateByApiAsync(Participant);
        await CreateByApiAsync(P("9915:kept"));
        var export = await (await AsAdminAsync(HttpMethod.Get, "/exchange/export/all/xml/v1")).Content.ReadAsStringAsync();
        await AssertStatusAsync(HttpStatusCode.OK, await AsUserAsync(HttpMethod.Delete, Path(Participant)));
        var before = Network.CallsSnapshot.Count(c => c.EndsWith("createIn", StringComparison.Ordinal));
        await AssertStatusAsync(HttpStatusCode.OK, await AsAdminAsync(HttpMethod.Put, $"/exchange/import/xml/v1/{AdminName}?overwrite-existing=true", export));
        Assert.AreEqual(before + 1, Network.CallsSnapshot.Count(c => c.EndsWith("createIn", StringComparison.Ordinal)));
        Assert.HasCount(2, Network.Participants);
    }
}
