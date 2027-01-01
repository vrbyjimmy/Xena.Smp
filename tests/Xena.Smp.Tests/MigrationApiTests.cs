using System.Net;
using System.Xml.Linq;
using Xena.Smp.Data.Managers;
using Xena.Smp.Domain;
using Xena.Smp.Identifiers;
using Xena.Smp.Sml;

namespace Xena.Smp.Tests;

/// <summary>The migration of participants and the updates of the Peppol Directory.</summary>
[TestClass]
public sealed class MigrationApiTests : PeppolNetworkTestBase
{
    private static readonly string Escaped = Uri.EscapeDataString(Participant.UriEncoded);

    private static string CardXml => $"""
        <BusinessCard xmlns="http://www.peppol.eu/schema/pd/businesscard/20180621/">
          <ParticipantIdentifier scheme="{Participant.Scheme}">{Participant.Value}</ParticipantIdentifier>
          <BusinessEntity><Name>Company</Name><CountryCode>CZ</CountryCode></BusinessEntity>
        </BusinessCard>
        """;

    [TestMethod]
    public async Task Outbound_StartRenewFinalize()
    {
        await AssertStatusAsync(HttpStatusCode.BadRequest, await StartAsync());
        await PutServiceGroupAsync();
        var xml = await ReadXmlAsync(await StartAsync());
        var key = xml.Root!.Element("migrationKey")!.Value;
        Assert.AreEqual("true", xml.Root.Attribute("success")!.Value);
        Assert.AreEqual(Network.MigrationKeys[Id], key);
        await AssertStatusAsync(HttpStatusCode.BadRequest, await StartAsync());

        var renewed = (await ReadXmlAsync(await StartAsync("?renew=true"))).Root!.Element("migrationKey")!.Value;
        Assert.AreNotEqual(key, renewed);
        Assert.AreEqual(Network.MigrationKeys[Id], renewed);
        var list = await ReadXmlAsync(await AsUserAsync(HttpMethod.Get, "/migration/outbound?state=inprogress"));
        Assert.AreEqual(renewed, list.Root!.Elements("migration").Single().Element("migrationKey")!.Value);

        await AssertStatusAsync(HttpStatusCode.OK, await AsUserAsync(HttpMethod.Put, "/businesscard/" + Escaped, CardXml));
        await WaitForDirectoryAsync(1);

        // the other SMP takes it; here it goes without the SML
        Network.Participants[Id] = "OTHER-SMP";
        await AssertStatusAsync(HttpStatusCode.OK, await AsUserAsync(HttpMethod.Put, "/migration/outbound/finalize/" + Escaped));
        Assert.IsFalse(await ExistsAsync());
        Assert.AreEqual("OTHER-SMP", Network.Participants[Id]);

        // not taken over from the other SMP by a PUT
        await WaitForDirectoryAsync(2);
        Assert.AreEqual("DELETE", Network.CallsSnapshot[^1].Split(' ')[0]);
        await AssertStatusAsync(HttpStatusCode.BadRequest, await AsUserAsync(HttpMethod.Put, "/migration/outbound/finalize/" + Escaped));
    }

    [TestMethod]
    public async Task Outbound_Cancel()
    {
        await PutServiceGroupAsync();
        await AssertStatusAsync(HttpStatusCode.BadRequest, await CancelAsync());
        await StartAsync();
        Network.Intercept = _ => FakePeppolNetwork.Fault("BadRequestFault", "[ERR-106] The migration code can not be null or empty");
        var response = await CancelAsync();
        await AssertStatusAsync(HttpStatusCode.InternalServerError, response);
        StringAssert.Contains(await response.Content.ReadAsStringAsync(), "renew=true");
        Assert.IsTrue(await Host.Get<ParticipantMigrationManager>().ContainsOutboundInProgressAsync(Participant));

        Network.Intercept = null;
        await AssertStatusAsync(HttpStatusCode.OK, await CancelAsync());
        Assert.IsEmpty(Network.MigrationKeys);
        Assert.AreEqual("1", (await ReadXmlAsync(await AsUserAsync(HttpMethod.Get, "/migration/outbound?state=cancelled"))).Root!.Attribute("count")!.Value);
        await AssertStatusAsync(HttpStatusCode.OK, await StartAsync());
        await AssertStatusAsync(HttpStatusCode.BadRequest, await AsUserAsync(HttpMethod.Get, "/migration/outbound?state=x"));
    }

    [TestMethod]
    public async Task Outbound_SmlRefuses_NothingIsRecorded()
    {
        await PutServiceGroupAsync();
        Network.Intercept = _ => FakePeppolNetwork.Fault("BadRequestFault", "not now");
        var response = await StartAsync();
        await AssertStatusAsync(HttpStatusCode.InternalServerError, response);
        StringAssert.Contains(await response.Content.ReadAsStringAsync(), "not now");
        Assert.IsFalse(await Host.Get<ParticipantMigrationManager>().ContainsOutboundInProgressAsync(Participant));
    }

    [TestMethod]
    public async Task OnlyOwnerAndAdministrator()
    {
        await AssertStatusAsync(HttpStatusCode.OK, await AsAdminAsync(HttpMethod.Put, Path(Participant), ServiceGroupXml(Participant)));
        await AssertStatusAsync(HttpStatusCode.Forbidden, await StartAsync());
        await AssertStatusAsync(HttpStatusCode.OK, await AsAdminAsync(HttpMethod.Put, "/migration/outbound/start/" + Escaped));
        await AssertStatusAsync(HttpStatusCode.Forbidden, await CancelAsync());
        await AssertStatusAsync(HttpStatusCode.Forbidden, await AsUserAsync(HttpMethod.Put, "/migration/outbound/finalize/" + Escaped));
        await AssertStatusAsync(HttpStatusCode.Forbidden, await AsUserAsync(HttpMethod.Put, InboundPath(Network.MigrationKeys[Id])));
        Assert.AreEqual("0", (await ReadXmlAsync(await AsUserAsync(HttpMethod.Get, "/migration/outbound"))).Root!.Attribute("count")!.Value);
        Assert.AreEqual("1", (await ReadXmlAsync(await AsAdminAsync(HttpMethod.Get, "/migration/outbound"))).Root!.Attribute("count")!.Value);
        await AssertStatusAsync(HttpStatusCode.Forbidden, await SendAsync(HttpMethod.Get, "/migration/outbound", null));

        await SetSettingsAsync(s => s with { RestWritableApiDisabled = true });
        await AssertStatusAsync(HttpStatusCode.PreconditionFailed, await AsAdminAsync(HttpMethod.Put, "/migration/outbound/cancel/" + Escaped));
    }

    [TestMethod]
    public async Task Inbound_ByPathAndByXml()
    {
        const string Key = "aB3$%()[]{}*^-!~|+=xY7@#";
        Network.Participants[Id] = "OTHER-SMP";
        Network.MigrationKeys[Id] = Key;
        await AssertStatusAsync(HttpStatusCode.InternalServerError, await AsUserAsync(HttpMethod.Put, InboundPath("wrong")));
        Assert.IsFalse(await ExistsAsync());
        var answer = (await ReadXmlAsync(await AsUserAsync(HttpMethod.Put, InboundPath(Key)))).Root!;
        Assert.AreEqual(("true", "true", "true"), (answer.Attribute("success")!.Value, answer.Attribute("serviceGroupCreated")!.Value, answer.Attribute("migrationCreated")!.Value));
        Assert.AreEqual(FakePeppolNetwork.SmpId, Network.Participants[Id]);
        Assert.AreEqual(UserId, (await Host.Get<ServiceGroupManager>().GetAsync(Participant))!.OwnerId);
        await AssertStatusAsync(HttpStatusCode.BadRequest, await AsUserAsync(HttpMethod.Put, InboundPath(Key)));

        var other = P("9915:xml");
        Network.MigrationKeys[other.UriEncoded] = Key;
        await AssertStatusAsync(HttpStatusCode.BadRequest, await AsUserAsync(HttpMethod.Put, "/migration/inbound", $"<m><participantID>{other.UriEncoded}</participantID></m>"));
        await AssertStatusAsync(HttpStatusCode.OK, await AsUserAsync(
            HttpMethod.Put, "/migration/inbound", $"<m><participantID>{other.UriEncoded}</participantID><migrationKey>{Key}</migrationKey></m>"));
        Assert.IsTrue(await ExistsAsync(other));
        Assert.AreEqual("2", (await ReadXmlAsync(await AsUserAsync(HttpMethod.Get, "/migration/inbound?state=migrated"))).Root!.Attribute("count")!.Value);

        // a percent sign before two hexadecimal digits is no encoding
        foreach (var (participant, key) in new[] { (P("9915:hex"), "aB3$%FF[]{}*^-!~|+=xY7@#"), (P("9915:letter"), "aB3$%4A[]{}*^-!~|+=xY7@#") })
        {
            Network.MigrationKeys[participant.UriEncoded] = key;
            await ReadXmlAsync(await AsUserAsync(HttpMethod.Put, $"/migration/inbound/{Uri.EscapeDataString(participant.UriEncoded)}/{Uri.EscapeDataString(key)}"));
            Assert.IsTrue(await ExistsAsync(participant));
        }
    }

    [TestMethod]
    public async Task Inbound_FromThisSmp_KeepsTheServiceGroup()
    {
        await PutServiceGroupAsync();
        await StartAsync();
        var answer = (await ReadXmlAsync(await AsUserAsync(HttpMethod.Put, InboundPath(Network.MigrationKeys[Id])))).Root!;
        Assert.AreEqual(("true", "false", "true"), (answer.Attribute("success")!.Value, answer.Attribute("serviceGroupCreated")!.Value, answer.Attribute("outboundMigrationFinalized")!.Value));
        Assert.IsTrue(await ExistsAsync());
        Assert.IsFalse(await Host.Get<ParticipantMigrationManager>().ContainsOutboundInProgressAsync(Participant));
    }

    [TestMethod]
    public async Task OneMigrationCallOfAParticipantAtATime_OnAllNodes()
    {
        await PutServiceGroupAsync();
        var node = await StartAsync(HostSettings, services: ConfigureHost);
        var reached = new TaskCompletionSource();
        var release = new TaskCompletionSource();
        Network.Before = _ =>
        {
            reached.TrySetResult();
            return release.Task;
        };
        var first = StartAsync();
        await reached.Task;
        await AssertStatusAsync(HttpStatusCode.ServiceUnavailable, await SendAsync(HttpMethod.Put, "/migration/outbound/start/" + Escaped, Basic(UserName), host: node));
        release.SetResult();
        await AssertStatusAsync(HttpStatusCode.OK, await first);
    }

    [TestMethod]
    public void MigrationKey_MeetsTheRulesOfTheSml()
    {
        for (var i = 0; i < 200; i++)
        {
            var key = SmlMigrationKey.Create();
            Assert.AreEqual(24, key.Length);
            Assert.IsTrue(key.Count(char.IsAsciiLetterUpper) >= 2 && key.Count(char.IsAsciiLetterLower) >= 2 && key.Count(char.IsAsciiDigit) >= 2
                && key.Count(SmlMigrationKey.SpecialCharacters.Contains) >= 2, key);
        }
    }

    // ---- Peppol Directory

    [TestMethod]
    public async Task Directory_LearnsOfCardsAndServiceInformation()
    {
        await CreateByApiAsync(Participant);
        await WaitForDirectoryAsync(0);
        await AssertStatusAsync(HttpStatusCode.BadRequest, await AsUserAsync(HttpMethod.Post, $"/businesscard/{Escaped}/push"));
        await AssertStatusAsync(HttpStatusCode.OK, await AsUserAsync(HttpMethod.Put, "/businesscard/" + Escaped, CardXml));
        await WaitForDirectoryAsync(1);
        CollectionAssert.AreEqual(new[] { Id }, Network.Directory.ToArray());

        await AssertStatusAsync(HttpStatusCode.OK, await AsUserAsync(HttpMethod.Delete, Path(Participant, Invoice)));
        await WaitForDirectoryAsync(2);
        await AssertStatusAsync(HttpStatusCode.OK, await AsUserAsync(HttpMethod.Post, $"/businesscard/{Escaped}/push"));
        await WaitForDirectoryAsync(3);
        await AssertStatusAsync(HttpStatusCode.Forbidden, await AsAdminAsync(HttpMethod.Post, $"/businesscard/{Escaped}/push"));

        // with the service group its card goes: added first, so that this SMP owns the entry
        await AssertStatusAsync(HttpStatusCode.OK, await AsUserAsync(HttpMethod.Delete, Path(Participant)));
        await WaitForDirectoryAsync(5);
        Assert.IsEmpty(Network.Directory);
        CollectionAssert.AreEqual(
            new[] { "PUT /indexer/1.0/", "DELETE /indexer/1.0/iso6523-actorid-upis%3A%3A9915%3Aapi" },
            Network.CallsSnapshot.Where(c => c.Contains("/indexer/", StringComparison.Ordinal)).TakeLast(2).ToArray());
    }

    [TestMethod]
    public async Task Directory_ChangesWhileOneIsSent_EndWithTheLastState()
    {
        await PutServiceGroupAsync(query: "?create-in-sml=false");
        var release = new TaskCompletionSource();
        Network.Before = _ => release.Task;
        for (var i = 0; i < 3; i++)
        {
            await AssertStatusAsync(HttpStatusCode.OK, await AsUserAsync(HttpMethod.Put, "/businesscard/" + Escaped, CardXml));
            await AssertStatusAsync(HttpStatusCode.OK, await AsUserAsync(HttpMethod.Delete, "/businesscard/" + Escaped));
        }

        release.SetResult();
        await Host.Get<Server.SmpBackgroundWork>().StopAsync(CancellationToken.None);
        Assert.IsEmpty(Network.Directory);
        Assert.IsLessThanOrEqualTo(6, Network.CallsSnapshot.Count);
        Assert.IsTrue(Network.CallsSnapshot[^1].StartsWith("DELETE", StringComparison.Ordinal));
    }

    /// <summary>The participant moves while its card is being sent: the entry is deleted, but not taken over once more.</summary>
    [TestMethod]
    public async Task Directory_ParticipantMovesWhileItsCardIsSent()
    {
        await PutServiceGroupAsync();
        await StartAsync();
        var reached = new TaskCompletionSource();
        var release = new TaskCompletionSource();
        Network.Before = _ =>
        {
            reached.TrySetResult();
            return release.Task;
        };
        await AssertStatusAsync(HttpStatusCode.OK, await AsUserAsync(HttpMethod.Put, "/businesscard/" + Escaped, CardXml));
        await reached.Task;
        await AssertStatusAsync(HttpStatusCode.OK, await AsUserAsync(HttpMethod.Put, "/migration/outbound/finalize/" + Escaped));
        release.SetResult();
        await Host.Get<Server.SmpBackgroundWork>().StopAsync(CancellationToken.None);
        var calls = Network.CallsSnapshot.Where(c => c.Contains("/indexer/", StringComparison.Ordinal)).Select(c => c.Split(' ')[0]).ToArray();
        Assert.AreEqual("PUT", calls[0]);
        Assert.IsTrue(calls.Length > 1 && calls.Skip(1).All(c => c == "DELETE"), string.Join(' ', calls));
    }

    [TestMethod]
    public async Task Directory_OffOrBroken_ChangesStillWork()
    {
        await PutServiceGroupAsync(query: "?create-in-sml=false");
        await SetSettingsAsync(s => s with { DirectoryIntegrationAutoUpdate = false });
        await AssertStatusAsync(HttpStatusCode.OK, await AsUserAsync(HttpMethod.Put, "/businesscard/" + Escaped, CardXml));
        await WaitForDirectoryAsync(0);

        await SetSettingsAsync(s => s with { DirectoryIntegrationAutoUpdate = true });
        Network.Intercept = _ => new HttpResponseMessage(HttpStatusCode.Forbidden);
        await AssertStatusAsync(HttpStatusCode.OK, await AsUserAsync(HttpMethod.Put, "/businesscard/" + Escaped, CardXml));
        await WaitForDirectoryAsync(1);
        var response = await AsUserAsync(HttpMethod.Post, $"/businesscard/{Escaped}/push");
        await AssertStatusAsync(HttpStatusCode.InternalServerError, response);
        StringAssert.Contains(await response.Content.ReadAsStringAsync(), "403");
        await SetSettingsAsync(s => s with { DirectoryIntegrationEnabled = false });
        await AssertStatusAsync(HttpStatusCode.PreconditionFailed, await AsUserAsync(HttpMethod.Post, $"/businesscard/{Escaped}/push"));
    }

    private async Task WaitForDirectoryAsync(int calls)
    {
        await Host.Get<Server.SmpBackgroundWork>().StopAsync(CancellationToken.None);
        Assert.AreEqual(calls, Network.CallsSnapshot.Count(c => c.Contains("/indexer/", StringComparison.Ordinal)));
    }

    private Task<HttpResponseMessage> StartAsync(string query = "") => AsUserAsync(HttpMethod.Put, "/migration/outbound/start/" + Escaped + query);

    private Task<HttpResponseMessage> CancelAsync() => AsUserAsync(HttpMethod.Put, "/migration/outbound/cancel/" + Escaped);

    private static string InboundPath(string key) => $"/migration/inbound/{Escaped}/{Uri.EscapeDataString(key)}";

    private static async Task<XDocument> ReadXmlAsync(HttpResponseMessage response)
    {
        await AssertStatusAsync(HttpStatusCode.OK, response);
        return XDocument.Parse(await response.Content.ReadAsStringAsync());
    }
}
