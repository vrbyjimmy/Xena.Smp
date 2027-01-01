using System.Diagnostics;
using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using StackExchange.Redis;
using Xena.Smp.Data.Managers;
using Xena.Smp.Domain;
using Xena.Smp.Identifiers;
using Xena.Smp.Publishing;
using Xena.Smp.Server;
using Xena.Smp.Server.Caching;
using Xena.Smp.Server.Telemetry;

namespace Xena.Smp.Tests;

/// <summary>The cache of the public data on one node and on several nodes sharing a Garnet.</summary>
[TestClass]
[DoNotParallelize]
public sealed class CacheTests
{
    private static readonly ParticipantIdentifier Participant = SmpXmlTests.Participant;
    private static readonly string MetadataPath = "/" + SmpUrlCoder.EncodeIdentifier(Participant) + "/services/" + SmpUrlCoder.EncodeIdentifier(SmpXmlTests.Invoice);
    private const string OldUrl = "https://ap.example.org/as4";
    private const string NewUrl = "https://new.example.org/as4";

    private TestDatabase _db = null!;
    private TestGarnet? _garnet;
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

        _garnet?.Dispose();
        await _db.DisposeAsync();
    }

    private async Task<(SmpTestHost Host, TestSource Source)> StartNodeAsync(
        string? garnet = null, string? secondInvalidationDelay = null, IDictionary<string, string?>? more = null)
    {
        TestSource? source = null;
        var settings = new Dictionary<string, string?> { ["Smp:Cache:Garnet"] = garnet };
        if (secondInvalidationDelay is not null)
        {
            settings["Smp:Cache:SecondInvalidationDelay"] = secondInvalidationDelay;
        }

        foreach (var (key, value) in more ?? new Dictionary<string, string?>())
        {
            settings[key] = value;
        }

        var host = await SmpTestHost.StartAsync(_db.ConnectionString, settings, s => s.AddSingleton<ISmpPublicDataSource>(sp =>
            source = new TestSource(ActivatorUtilities.CreateInstance<SmpPublicDataSource>(sp))));
        _hosts.Add(host);
        _ = host.Get<ISmpPublicDataSource>();
        return (host, source!);
    }

    private static async Task<string> GetMetadataAsync(SmpTestHost host)
    {
        using var response = await host.Client.GetAsync(MetadataPath);
        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
        return await response.Content.ReadAsStringAsync();
    }

    private static Task ChangeUrlAsync(SmpTestHost host, string to)
        => host.Get<ServiceInformationManager>().MergeAsync(new SmpServiceInformation(Participant, SmpXmlTests.Invoice,
            [new SmpProcess(new ProcessIdentifier("cenbii-procid-ubl", "urn:fdc:peppol.eu:2017:poacc:billing:01:1.0"),
                [new SmpEndpoint(SmpEndpoint.CreateUniqueId(), "peppol-transport-as4-v2_0", to, Convert.ToBase64String(TestKeys.Rsa.RawData))])]));

    [TestMethod]
    public async Task OneNode_ReadsTheDatabaseOnce()
    {
        var (host, source) = await StartNodeAsync();
        await PublicApiTests.CreateParticipantAsync(host, url: OldUrl);

        // after the second invalidation of the changes
        await Task.Delay(TimeSpan.FromSeconds(1));
        await GetMetadataAsync(host);
        await GetMetadataAsync(host);
        await host.Client.GetAsync("/" + SmpUrlCoder.EncodeIdentifier(Participant));
        Assert.AreEqual(1, source.Loads);

        // a change named in another case drops the same entry
        await host.Get<SmpPublicDataCache>().InvalidateParticipantAsync(new ParticipantIdentifier(Participant.Scheme.ToUpperInvariant(), Participant.Value.ToUpperInvariant()));
        await GetMetadataAsync(host);
        Assert.AreEqual(2, source.Loads);
    }

    [TestMethod]
    public async Task OneNode_ReadStartedBeforeAChangeDoesNotPutTheOldValueBack()
    {
        var (host, source) = await StartNodeAsync();
        await PublicApiTests.CreateParticipantAsync(host, url: OldUrl);

        // a read loads the old data, then waits; the change and its invalidation happen meanwhile
        var gate = source.Arm();
        var read = GetMetadataAsync(host);
        await gate.Loaded.Task.WaitAsync(TimeSpan.FromSeconds(10));
        await ChangeUrlAsync(host, NewUrl);
        gate.Release.SetResult();
        Assert.Contains(OldUrl, await read);

        Assert.Contains(NewUrl, await GetMetadataAsync(host));
    }

    [TestMethod]
    public async Task TwoNodes_ShareGarnetAndSeeEachOthersChanges()
    {
        _garnet = new TestGarnet();
        var (a, sourceA) = await StartNodeAsync(_garnet.Configuration);
        var (b, sourceB) = await StartNodeAsync(_garnet.Configuration);
        await PublicApiTests.CreateParticipantAsync(a, url: OldUrl);
        await Task.Delay(TimeSpan.FromSeconds(1));

        Assert.Contains(OldUrl, await GetMetadataAsync(a));
        Assert.Contains(OldUrl, await GetMetadataAsync(b));
        Assert.AreEqual(1, sourceA.Loads + sourceB.Loads, "the second node reads what the first stored in Garnet");

        await ChangeUrlAsync(a, NewUrl);
        Assert.Contains(NewUrl, await GetMetadataAsync(a));

        // the message to the other node goes over Garnet: it arrives a moment after the commit
        await WaitForAsync(async () => (await GetMetadataAsync(b)).Contains(NewUrl, StringComparison.Ordinal));
    }

    [TestMethod]
    public async Task TwoNodes_ChangeOfManyParticipantsDropsEverything()
    {
        _garnet = new TestGarnet();
        var (a, _) = await StartNodeAsync(_garnet.Configuration);
        var (b, _) = await StartNodeAsync(_garnet.Configuration);
        await PublicApiTests.CreateParticipantAsync(a, url: OldUrl);
        Assert.Contains(OldUrl, await GetMetadataAsync(b));

        // a bulk change tells only "endpoints changed": a new epoch on all nodes
        await a.Get<ServiceInformationManager>().UpdateAllEndpointUrlsAsync(null, OldUrl, NewUrl);
        await WaitForAsync(async () => (await GetMetadataAsync(b)).Contains(NewUrl, StringComparison.Ordinal));
        Assert.Contains(NewUrl, await GetMetadataAsync(a));
    }

    [TestMethod]
    public async Task NodeThatChangesBeforeItReads_RemovesTheKeyOfTheCurrentEpoch()
    {
        _garnet = new TestGarnet();
        var (a, sourceA) = await StartNodeAsync(_garnet.Configuration);
        await PublicApiTests.CreateParticipantAsync(a, url: OldUrl);

        // a bulk change moves the epoch away from 0; then the old value is cached under the new epoch
        await a.Get<ServiceInformationManager>().UpdateAllEndpointUrlsAsync(null, OldUrl, OldUrl + "x");
        await a.Get<ServiceInformationManager>().UpdateAllEndpointUrlsAsync(null, OldUrl + "x", OldUrl);
        await Task.Delay(TimeSpan.FromSeconds(1));
        Assert.Contains(OldUrl, await GetMetadataAsync(a));
        var loads = sourceA.Loads;
        Assert.Contains(OldUrl, await GetMetadataAsync(a));
        Assert.AreEqual(loads, sourceA.Loads, "the old value is cached");

        // a node that has not answered a read yet (as an administration node) makes the change
        var (b, _) = await StartNodeAsync(_garnet.Configuration);
        await ChangeUrlAsync(b, NewUrl);
        await WaitForAsync(async () => (await GetMetadataAsync(a)).Contains(NewUrl, StringComparison.Ordinal));
    }

    [TestMethod]
    public async Task TwoNodes_ReadOfOtherNodeStartedBeforeAChangeDoesNotStayOld()
    {
        _garnet = new TestGarnet();
        var (a, _) = await StartNodeAsync(_garnet.Configuration);
        var (b, sourceB) = await StartNodeAsync(_garnet.Configuration);
        await PublicApiTests.CreateParticipantAsync(a, url: OldUrl);

        // node B loads the old data and stores it only after node A changed it and dropped it everywhere
        var gate = sourceB.Arm();
        var read = GetMetadataAsync(b);
        await gate.Loaded.Task.WaitAsync(TimeSpan.FromSeconds(10));
        await ChangeUrlAsync(a, NewUrl);
        gate.Release.SetResult();
        Assert.Contains(OldUrl, await read);

        // at the latest after the second invalidation both nodes serve the change, and keep serving it
        await WaitForAsync(async () => (await GetMetadataAsync(a)).Contains(NewUrl, StringComparison.Ordinal)
            && (await GetMetadataAsync(b)).Contains(NewUrl, StringComparison.Ordinal));
        await Task.Delay(TimeSpan.FromSeconds(1));
        Assert.Contains(NewUrl, await GetMetadataAsync(a));
        Assert.Contains(NewUrl, await GetMetadataAsync(b));
    }

    [TestMethod]
    public async Task TwoNodes_ReadOfOtherNodeDoesNotStoreWhatWasLoadedBeforeTheMessage()
    {
        // without the second invalidation: the message of the change alone keeps node B from storing old data
        _garnet = new TestGarnet();
        var (a, _) = await StartNodeAsync(_garnet.Configuration, "01:00:00");
        var (b, sourceB) = await StartNodeAsync(_garnet.Configuration, "01:00:00");
        await PublicApiTests.CreateParticipantAsync(a, url: OldUrl);

        var gate = sourceB.Arm();
        var read = GetMetadataAsync(b);
        await gate.Loaded.Task.WaitAsync(TimeSpan.FromSeconds(10));
        await ChangeUrlAsync(a, NewUrl);
        await Task.Delay(TimeSpan.FromSeconds(1));
        gate.Release.SetResult();
        Assert.Contains(OldUrl, await read);

        Assert.Contains(NewUrl, await GetMetadataAsync(a));
        Assert.Contains(NewUrl, await GetMetadataAsync(b));
    }

    [TestMethod]
    public async Task NodeStoppedJustAfterAChange_StillMakesTheSecondRemoval()
    {
        _garnet = new TestGarnet();
        var (a, _) = await StartNodeAsync(_garnet.Configuration, "01:00:00");
        await PublicApiTests.CreateParticipantAsync(a, url: OldUrl);
        await GetMetadataAsync(a);

        using var redis = await StackExchange.Redis.ConnectionMultiplexer.ConnectAsync(_garnet.Configuration + ",allowAdmin=true");
        var database = redis.GetDatabase();
        var keys = redis.GetServer(redis.GetEndPoints()[0]).Keys(pattern: "*:p:*").ToList();
        Assert.HasCount(1, keys, "the participant is in Garnet");
        var key = keys[0];
        var stale = await database.HashGetAllAsync(key);

        // the late store of an old value by another node, after the first removal of the change
        await ChangeUrlAsync(a, NewUrl);
        Assert.IsFalse(await database.KeyExistsAsync(key));
        await database.HashSetAsync(key, stale);

        _hosts.Remove(a);
        await a.DisposeAsync();
        Assert.IsFalse(await database.KeyExistsAsync(key), "the second removal is made when the node stops");
    }

    [TestMethod]
    public async Task Epoch_ConcurrentStartsAreOneStart()
    {
        _garnet = new TestGarnet();
        var (a, _) = await StartNodeAsync(_garnet.Configuration);
        var epoch = a.Get<SmpCacheEpoch>();
        using var go = new ManualResetEventSlim();
        var callers = Enumerable.Range(0, 16).Select(_ => Task.Factory.StartNew(() =>
        {
            go.Wait();
            return epoch.StartAsync();
        }, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default)).ToList();
        go.Set();
        var starts = await Task.WhenAll(callers);
        await Task.WhenAll(starts);
        Assert.HasCount(1, starts.Distinct());
    }

    [TestMethod]
    public async Task GarnetUnreachable_ServesFromTheDatabase()
    {
        var (host, _) = await StartNodeAsync("127.0.0.1:" + TestGarnet.GetFreePort());
        await PublicApiTests.CreateParticipantAsync(host, url: OldUrl);
        Assert.Contains(OldUrl, await GetMetadataAsync(host));
        await ChangeUrlAsync(host, NewUrl);
        Assert.Contains(NewUrl, await GetMetadataAsync(host));
        await host.Get<ServiceInformationManager>().UpdateAllEndpointUrlsAsync(null, NewUrl, OldUrl);
        Assert.Contains(OldUrl, await GetMetadataAsync(host));
    }

    [TestMethod]
    public async Task GarnetGoesDown_ServesFromTheDatabase()
    {
        _garnet = new TestGarnet();
        var (a, _) = await StartNodeAsync(_garnet.Configuration);
        await PublicApiTests.CreateParticipantAsync(a, url: OldUrl);
        Assert.Contains(OldUrl, await GetMetadataAsync(a));

        _garnet.Stop();
        await ChangeUrlAsync(a, NewUrl);
        Assert.Contains(NewUrl, await GetMetadataAsync(a));
        using var unknown = await a.Client.GetAsync("/" + SmpUrlCoder.EncodeIdentifier(new ParticipantIdentifier("iso6523-actorid-upis", "9915:none")));
        Assert.AreEqual(HttpStatusCode.NotFound, unknown.StatusCode);
    }

    [TestMethod]
    public async Task GarnetRestartsEmpty_BulkChangeStillReachesAllNodes()
    {
        _garnet = new TestGarnet();
        var (a, _) = await StartNodeAsync(_garnet.Configuration);
        var (b, _) = await StartNodeAsync(_garnet.Configuration);
        await PublicApiTests.CreateParticipantAsync(a, url: OldUrl);
        await a.Get<ServiceInformationManager>().UpdateAllEndpointUrlsAsync(null, OldUrl, NewUrl);
        await a.Get<ServiceInformationManager>().UpdateAllEndpointUrlsAsync(null, NewUrl, OldUrl);
        await WaitForAsync(async () => (await GetMetadataAsync(b)).Contains(OldUrl, StringComparison.Ordinal));

        // the epoch counter of Garnet starts again below the epoch of the nodes
        _garnet.Stop();
        _garnet.Start();
        await WaitForAsync(async () => (await GetMetadataAsync(b)).Contains(OldUrl, StringComparison.Ordinal)
            && await IsConnectedAsync(a) && await IsConnectedAsync(b));
        await a.Get<ServiceInformationManager>().UpdateAllEndpointUrlsAsync(null, OldUrl, NewUrl);
        await WaitForAsync(async () => (await GetMetadataAsync(b)).Contains(NewUrl, StringComparison.Ordinal)
            && (await GetMetadataAsync(a)).Contains(NewUrl, StringComparison.Ordinal));
    }

    [TestMethod]
    public async Task GarnetRestartsEmpty_NodeStartedLaterAgreesOnTheEpoch()
    {
        _garnet = new TestGarnet();
        var (a, _) = await StartNodeAsync(_garnet.Configuration);
        await PublicApiTests.CreateParticipantAsync(a, url: OldUrl);
        await a.Get<ServiceInformationManager>().UpdateAllEndpointUrlsAsync(null, OldUrl, NewUrl);
        await a.Get<ServiceInformationManager>().UpdateAllEndpointUrlsAsync(null, NewUrl, OldUrl);

        // the running node gives its epoch back to the empty Garnet, so a node started now takes it
        _garnet.Stop();
        _garnet.Start();
        await WaitForAsync(async () => await IsConnectedAsync(a)
            && (await (await a.Get<SmpGarnetConnection>().GetAsync()).GetDatabase().StringGetAsync("xena-smp:epoch")).HasValue);
        var (c, _) = await StartNodeAsync(_garnet.Configuration);
        Assert.Contains(OldUrl, await GetMetadataAsync(c));
        Assert.AreEqual(a.Get<SmpCacheEpoch>().Current, c.Get<SmpCacheEpoch>().Current);

        await ChangeUrlAsync(a, NewUrl);
        await WaitForAsync(async () => (await GetMetadataAsync(c)).Contains(NewUrl, StringComparison.Ordinal));
    }

    [TestMethod]
    public async Task NodeStartedWhileGarnetWasDown_HearsOfChangesLater()
    {
        _garnet = new TestGarnet();
        _garnet.Stop();
        var (b, _) = await StartNodeAsync(_garnet.Configuration);
        await PublicApiTests.CreateParticipantAsync(b, url: OldUrl);
        Assert.Contains(OldUrl, await GetMetadataAsync(b));

        _garnet.Start();
        var (a, _) = await StartNodeAsync(_garnet.Configuration);
        await WaitForAsync(async () => (await GetMetadataAsync(b)).Contains(OldUrl, StringComparison.Ordinal) && await IsConnectedAsync(b));
        await Task.Delay(TimeSpan.FromSeconds(6));
        Assert.Contains(OldUrl, await GetMetadataAsync(b));
        await a.Get<ServiceInformationManager>().UpdateAllEndpointUrlsAsync(null, OldUrl, NewUrl);
        await WaitForAsync(async () => (await GetMetadataAsync(b)).Contains(NewUrl, StringComparison.Ordinal));
    }

    /// <summary>A change of one participant is told by the backplane alone: no new epoch and no expired memory helps.</summary>
    [TestMethod]
    public async Task NodeStartedWhileGarnetWasDown_HearsAndTellsOfOneChange()
    {
        var more = new Dictionary<string, string?> { ["Smp:Cache:MemoryDuration"] = "01:00:00", ["Smp:Cache:Duration"] = "01:00:00" };
        _garnet = new TestGarnet();
        _garnet.Stop();
        var (b, _) = await StartNodeAsync(_garnet.Configuration, more: more);
        await PublicApiTests.CreateParticipantAsync(b, url: OldUrl);
        _garnet.Start();
        var (a, _) = await StartNodeAsync(_garnet.Configuration, more: more);

        // both nodes are on the backplane and of one epoch
        var channel = RedisChannel.Literal("xena-smp.Backplane:v2");
        var server = (await a.Get<SmpGarnetConnection>().GetAsync()).GetServers().Single();
        await WaitForAsync(async () => await IsConnectedAsync(b)
            && await server.SubscriptionSubscriberCountAsync(channel) == 2
            && a.Get<SmpCacheEpoch>().Current == b.Get<SmpCacheEpoch>().Current);
        await Task.Delay(TimeSpan.FromSeconds(2));
        Assert.Contains(OldUrl, await GetMetadataAsync(a));
        Assert.Contains(OldUrl, await GetMetadataAsync(b));

        await ChangeUrlAsync(a, NewUrl);
        await WaitForAsync(async () => (await GetMetadataAsync(b)).Contains(NewUrl, StringComparison.Ordinal));
        Assert.Contains(NewUrl, await GetMetadataAsync(a));
        await ChangeUrlAsync(b, OldUrl);
        await WaitForAsync(async () => (await GetMetadataAsync(a)).Contains(OldUrl, StringComparison.Ordinal));
    }

    private static async Task<bool> IsConnectedAsync(SmpTestHost host)
        => (await host.Get<SmpGarnetConnection>().GetAsync()).IsConnected;

    [TestMethod]
    public async Task UnknownParticipant_IsNotKeptInGarnet()
    {
        _garnet = new TestGarnet();
        var (a, _) = await StartNodeAsync(_garnet.Configuration);
        var (b, _) = await StartNodeAsync(_garnet.Configuration);
        var unknown = "/" + SmpUrlCoder.EncodeIdentifier(Participant);
        using (var response = await b.Client.GetAsync(unknown))
        {
            Assert.AreEqual(HttpStatusCode.NotFound, response.StatusCode);
        }

        var connection = await a.Get<SmpGarnetConnection>().GetAsync();
        var server = connection.GetServers().Single();
        Assert.IsFalse(server.Keys(pattern: "*:p:*").Any(), "a miss is kept in the memory of the node only");

        // created on another node: the miss is dropped at once
        await PublicApiTests.CreateParticipantAsync(a, url: OldUrl);
        await WaitForAsync(async () => (await b.Client.GetAsync(MetadataPath)).StatusCode == HttpStatusCode.OK);
    }

    private static readonly Dictionary<string, string?> ReadOnly = new() { ["Smp:ReadOnly"] = "true" };

    private static async Task<IServer> GetServerAsync(SmpTestHost host)
        => (await host.Get<SmpGarnetConnection>().GetAsync()).GetServers().Single();

    private static async Task<IDatabase> GetGarnetAsync(SmpTestHost host) => (await host.Get<SmpGarnetConnection>().GetAsync()).GetDatabase();

    private static async Task<RedisKey> GetSignedKeyAsync(SmpTestHost host) => (await GetServerAsync(host)).Keys(pattern: "*:s:*").Single();

    [TestMethod]
    public async Task TwoNodes_SignOnceAndDropTheSignedResponseWithTheData()
    {
        _garnet = new TestGarnet();
        var (a, _) = await StartNodeAsync(_garnet.Configuration);
        var (b, _) = await StartNodeAsync(_garnet.Configuration);
        await PublicApiTests.CreateParticipantAsync(a, url: OldUrl);

        // after the second invalidation of the changes
        await Task.Delay(TimeSpan.FromSeconds(1));
        using var signings = new SigningCounter();
        var first = await GetMetadataAsync(a);
        Assert.AreEqual(first, await GetMetadataAsync(b));
        await GetMetadataAsync(a);
        Assert.AreEqual(1, signings.Count);
        var garnet = await GetGarnetAsync(a);
        var key = await GetSignedKeyAsync(a);
        Assert.IsNotNull(await garnet.KeyTimeToLiveAsync(key), "the responses expire");

        await ChangeUrlAsync(a, NewUrl);
        await WaitForAsync(async () => (await GetMetadataAsync(b)).Contains(NewUrl, StringComparison.Ordinal));
        Assert.Contains(NewUrl, await GetMetadataAsync(a));

        // without a read in between the change leaves nothing of the participant in Garnet
        await ChangeUrlAsync(a, OldUrl);
        await Task.Delay(TimeSpan.FromSeconds(1));
        Assert.IsFalse((await GetServerAsync(a)).Keys(pattern: "*:s:*").Any());
    }

    [TestMethod]
    public async Task SignedResponseOfOldData_IsNeverGivenOut()
    {
        _garnet = new TestGarnet();
        var (a, _) = await StartNodeAsync(_garnet.Configuration);
        await PublicApiTests.CreateParticipantAsync(a, url: OldUrl);
        await Task.Delay(TimeSpan.FromSeconds(1));
        Assert.Contains(OldUrl, await GetMetadataAsync(a));
        var garnet = await GetGarnetAsync(a);
        var key = await GetSignedKeyAsync(a);
        var old = await garnet.HashGetAllAsync(key);

        // a slow node writes the response of the old data after both removals
        await ChangeUrlAsync(a, NewUrl);
        await Task.Delay(TimeSpan.FromSeconds(1));
        await garnet.HashSetAsync(key, old);
        Assert.Contains(NewUrl, await GetMetadataAsync(a));
        var (b, _) = await StartNodeAsync(_garnet.Configuration);
        using var signings = new SigningCounter();
        Assert.Contains(NewUrl, await GetMetadataAsync(b));
        Assert.AreEqual(0, signings.Count, "the new response took the place of the old one");
    }

    [TestMethod]
    public async Task NodeWithAnotherCertificate_NeverGetsTheResponseOfTheOther()
    {
        _garnet = new TestGarnet();
        const string password = "other-password";
        var keystore = TestKeys.WritePkcs12(TestKeys.Ec, password);
        var (a, _) = await StartNodeAsync(_garnet.Configuration);
        var (b, _) = await StartNodeAsync(_garnet.Configuration, more: new Dictionary<string, string?> { ["Smp:Keystore:Path"] = keystore, ["Smp:Keystore:Password"] = password });
        var own = a.Get<SmpSigningKey>().Signer!.Certificate;
        var other = b.Get<SmpSigningKey>().Signer!.Certificate;
        Assert.AreNotEqual(own.Thumbprint, other.Thumbprint);
        await PublicApiTests.CreateParticipantAsync(a, url: OldUrl);
        await Task.Delay(TimeSpan.FromSeconds(1));

        Assert.Contains(Convert.ToBase64String(own.RawData), await GetMetadataAsync(a));
        Assert.Contains(Convert.ToBase64String(other.RawData), await GetMetadataAsync(b));
        Assert.AreEqual(2, await (await GetGarnetAsync(a)).HashLengthAsync(await GetSignedKeyAsync(a)), "both are in the entry of the participant");
    }

    [TestMethod]
    public async Task SignedResponses_AreLimitedPerParticipant()
    {
        _garnet = new TestGarnet();
        var (a, _) = await StartNodeAsync(_garnet.Configuration);
        await PublicApiTests.CreateParticipantAsync(a, url: OldUrl);
        await Task.Delay(TimeSpan.FromSeconds(1));
        var cache = a.Get<SmpPublicDataCache>();
        var participant = (await cache.GetParticipantAsync(Participant))!;
        for (var i = 0; i <= SmpPublicDataCache.MaxSignedResponses; i++)
        {
            var value = (byte)i;
            CollectionAssert.AreEqual(new[] { value }, await cache.GetSignedAsync(participant, SmpXmlTests.Invoice, "v" + i, () => [value]));
        }

        Assert.AreEqual(SmpPublicDataCache.MaxSignedResponses, await (await GetGarnetAsync(a)).HashLengthAsync(await GetSignedKeyAsync(a)));
    }

    [TestMethod]
    public async Task ReadOnlyNode_WritesNothingToGarnetAndHearsOfChanges()
    {
        _garnet = new TestGarnet();
        var (a, _) = await StartNodeAsync(_garnet.Configuration);
        var (reader, source) = await StartNodeAsync(_garnet.Configuration, more: ReadOnly);
        await PublicApiTests.CreateParticipantAsync(a, url: OldUrl);
        await Task.Delay(TimeSpan.FromSeconds(1));
        var server = await GetServerAsync(a);
        foreach (var key in server.Keys(pattern: "*").ToList())
        {
            await (await GetGarnetAsync(a)).KeyDeleteAsync(key);
        }

        var subscriber = (await a.Get<SmpGarnetConnection>().GetAsync()).GetSubscriber();
        var messages = 0;
        await subscriber.SubscribeAsync(RedisChannel.Pattern("*"), (_, _) => Interlocked.Increment(ref messages));
        Assert.Contains(OldUrl, await GetMetadataAsync(reader));
        await GetMetadataAsync(reader);
        Assert.AreEqual(1, source.Loads, "kept in its memory");
        await Task.Delay(TimeSpan.FromMilliseconds(300));
        Assert.IsFalse(server.Keys(pattern: "*").Any());
        Assert.AreEqual(0, messages);

        await ChangeUrlAsync(a, NewUrl);
        await WaitForAsync(async () => (await GetMetadataAsync(reader)).Contains(NewUrl, StringComparison.Ordinal));
        Assert.AreNotEqual(0, messages, "those of the other node are counted");
        await a.Get<ServiceInformationManager>().UpdateAllEndpointUrlsAsync(null, NewUrl, OldUrl);
        await WaitForAsync(async () => (await GetMetadataAsync(reader)).Contains(OldUrl, StringComparison.Ordinal));
        Assert.AreEqual(a.Get<SmpCacheEpoch>().Current, reader.Get<SmpCacheEpoch>().Current);
    }

    [TestMethod]
    public async Task ReadOnlyNode_DoesNotGiveItsEpochToAnEmptyGarnet()
    {
        _garnet = new TestGarnet();
        var (a, _) = await StartNodeAsync(_garnet.Configuration);
        var (reader, _) = await StartNodeAsync(_garnet.Configuration, more: ReadOnly);
        await PublicApiTests.CreateParticipantAsync(a, url: OldUrl);
        await a.Get<ServiceInformationManager>().UpdateAllEndpointUrlsAsync(null, OldUrl, NewUrl);
        await WaitForAsync(async () => (await GetMetadataAsync(reader)).Contains(NewUrl, StringComparison.Ordinal));
        var epoch = reader.Get<SmpCacheEpoch>();
        Assert.AreNotEqual("0", epoch.Current);
        await a.DisposeAsync();
        _hosts.Remove(a);

        var garnet = await GetGarnetAsync(reader);
        await garnet.KeyDeleteAsync("xena-smp:epoch");
        await epoch.RefreshAsync();
        Assert.AreEqual("0", epoch.Current);
        Assert.IsFalse(await garnet.KeyExistsAsync("xena-smp:epoch"));

        // the epochs counted anew may be those of before: nothing that was read then is used again
        await garnet.StringSetAsync("xena-smp:epoch", 1);
        await _db.ExecuteAsync("UPDATE smp_endpoint SET endpointreference = 'https://third.example.org/as4'");
        await epoch.RefreshAsync();
        Assert.Contains("https://third.example.org/as4", await GetMetadataAsync(reader));
    }

    [TestMethod]
    public async Task ReadOnlyNode_ChangesNothingInTheDatabaseAtItsStart()
    {
        await using var database = await TestDatabase.CreateAsync(initialize: false);
        await using var reader = await SmpTestHost.StartAsync(database.ConnectionString, ReadOnly);
        var exception = await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => reader.Services.InitializeSmpAsync());
        Assert.Contains("read-only", exception.Message);

        // up to date: no predefined data, no roles, no keys
        await using (var db = await database.OpenAsync())
        {
            await db.Database.MigrateAsync();
        }

        await reader.Services.InitializeSmpAsync();
        await using var after = await database.OpenAsync();
        Assert.IsFalse(await after.TransportProfiles.AnyAsync());
        Assert.IsFalse(await after.Roles.AnyAsync());

        // nor when something asks for a key
        await using var another = await SmpTestHost.StartAsync(database.ConnectionString, ReadOnly);
        Assert.Throws<Exception>(() => another.Get<IDataProtectionProvider>().CreateProtector("test").Protect("x"));
        Assert.IsFalse(await after.DataProtectionKeys.AnyAsync());
    }

    [TestMethod]
    public async Task ReadOnlyNode_OnAReplicaBehind_DropsTheOldDataASecondTime()
    {
        _garnet = new TestGarnet();
        var (a, _) = await StartNodeAsync(_garnet.Configuration);
        var (reader, replica) = await StartNodeAsync(_garnet.Configuration, "00:00:03", ReadOnly);
        await PublicApiTests.CreateParticipantAsync(a, url: OldUrl);
        await Task.Delay(TimeSpan.FromSeconds(1));
        Assert.Contains(OldUrl, await GetMetadataAsync(reader));

        // a change of many participants reaches the replica after the node heard of it and read again
        replica.Behind = await replica.LoadParticipantAsync(Participant, CancellationToken.None);
        await a.Get<ServiceInformationManager>().UpdateAllEndpointUrlsAsync(null, OldUrl, NewUrl);
        await WaitForAsync(() => Task.FromResult(a.Get<SmpCacheEpoch>().Current == reader.Get<SmpCacheEpoch>().Current));
        Assert.Contains(OldUrl, await GetMetadataAsync(reader));
        replica.Behind = null;
        await WaitForAsync(async () => (await GetMetadataAsync(reader)).Contains(NewUrl, StringComparison.Ordinal));
    }

    [TestMethod]
    public async Task SignedResponses_InGarnetAlwaysExpire()
    {
        _garnet = new TestGarnet();
        var (a, _) = await StartNodeAsync(_garnet.Configuration);
        await PublicApiTests.CreateParticipantAsync(a, url: OldUrl);
        await Task.Delay(TimeSpan.FromSeconds(1));
        await GetMetadataAsync(a);
        var garnet = await GetGarnetAsync(a);
        var key = await GetSignedKeyAsync(a);
        await garnet.KeyExpireAsync(key, TimeSpan.FromMinutes(5));
        var participant = (await a.Get<SmpPublicDataCache>().GetParticipantAsync(Participant))!;
        await a.Get<SmpPublicDataCache>().GetSignedAsync(participant, SmpXmlTests.Invoice, "other", () => [1]);
        Assert.AreEqual(2, await garnet.HashLengthAsync(key));
        Assert.IsLessThanOrEqualTo(TimeSpan.FromMinutes(5), (await garnet.KeyTimeToLiveAsync(key))!.Value, "a later response does not prolong it");
    }

    [TestMethod]
    public async Task ReadOnlyNode_WorksOnADatabaseThatRefusesWrites()
    {
        var (a, _) = await StartNodeAsync();
        await PublicApiTests.CreateParticipantAsync(a, url: OldUrl);
        await a.DisposeAsync();
        _hosts.Remove(a);

        await _db.RefuseWritesAsync();
        var (reader, _) = await StartNodeAsync(more: new Dictionary<string, string?>(ReadOnly) { ["Smp:StatusEnabled"] = "true" });
        await reader.Services.InitializeSmpAsync();
        Assert.Contains(OldUrl, await GetMetadataAsync(reader));
        foreach (var path in new[] { "/" + SmpUrlCoder.EncodeIdentifier(Participant), "/smp-status/", "/smp-ready" })
        {
            using var response = await reader.Client.GetAsync(path);
            Assert.AreEqual(HttpStatusCode.OK, response.StatusCode, path);
        }

        using var card = await reader.Client.GetAsync("/businesscard/" + SmpUrlCoder.EncodeIdentifier(Participant));
        Assert.AreEqual(HttpStatusCode.NotFound, card.StatusCode);
    }

    /// <summary>Counts the signatures made in this process.</summary>
    private sealed class SigningCounter : IDisposable
    {
        private readonly ActivityListener _listener;
        private int _count;

        public SigningCounter()
        {
            _listener = new ActivityListener
            {
                ShouldListenTo = s => s.Name == SmpTelemetry.SourceName,
                Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllData,
                ActivityStarted = a => _count += a.OperationName == "smp.sign" ? 1 : 0,
            };
            ActivitySource.AddActivityListener(_listener);
        }

        public int Count => _count;

        public void Dispose() => _listener.Dispose();
    }

    [TestMethod]
    public async Task Settings_ChangeIsSeenOnAllNodes()
    {
        _garnet = new TestGarnet();
        var (a, _) = await StartNodeAsync(_garnet.Configuration);
        var (b, _) = await StartNodeAsync(_garnet.Configuration);
        Assert.IsTrue((await b.Get<SmpPublicDataCache>().GetSettingsAsync()).DirectoryIntegrationEnabled);
        var settings = a.Get<SettingsManager>();
        await settings.UpdateAsync(await settings.GetAsync() with { DirectoryIntegrationEnabled = false });
        await WaitForAsync(async () => !(await b.Get<SmpPublicDataCache>().GetSettingsAsync()).DirectoryIntegrationEnabled);
    }

    [TestMethod]
    public async Task DataProtectionKeys_AreSharedByAllNodes()
    {
        var (a, _) = await StartNodeAsync();
        var (b, _) = await StartNodeAsync();
        var protectedText = a.Get<IDataProtectionProvider>().CreateProtector("test").Protect("secret");
        Assert.AreEqual("secret", b.Get<IDataProtectionProvider>().CreateProtector("test").Unprotect(protectedText));
    }

    [TestMethod]
    public void CachedValue_SurvivesJson()
    {
        // what goes to Garnet is JSON of plain records
        var participant = SmpXmlTests.CreateParticipant();
        var json = JsonSerializer.Serialize(new SmpCacheEntry<SmpPublicParticipant>(participant));
        var back = JsonSerializer.Deserialize<SmpCacheEntry<SmpPublicParticipant>>(json)!.Value!;
        Assert.AreEqual(json, JsonSerializer.Serialize(new SmpCacheEntry<SmpPublicParticipant>(back)));
        Assert.AreEqual(
            SmpXmlWriter.ServiceMetadata(SmpRestType.Peppol, participant, SmpXmlTests.Invoice)!.ToString(),
            SmpXmlWriter.ServiceMetadata(SmpRestType.Peppol, back, SmpXmlTests.Invoice)!.ToString());
        var nothing = JsonSerializer.Deserialize<SmpCacheEntry<SmpPublicParticipant>>(JsonSerializer.Serialize(new SmpCacheEntry<SmpPublicParticipant>(null)));
        Assert.IsNotNull(nothing);
        Assert.IsNull(nothing.Value);
        var settings = new SmpSettings { DirectoryIntegrationEnabled = false, SmlInfoId = "x" };
        Assert.AreEqual(settings, JsonSerializer.Deserialize<SmpCacheEntry<SmpSettings>>(JsonSerializer.Serialize(new SmpCacheEntry<SmpSettings>(settings)))!.Value);
    }

    private static async Task WaitForAsync(Func<Task<bool>> condition)
    {
        var until = DateTime.UtcNow.AddSeconds(30);
        while (!await condition())
        {
            Assert.IsLessThan(until, DateTime.UtcNow, "The condition was not met in time");
            await Task.Delay(50);
        }
    }

    /// <summary>Counts the reads of the database and can hold one after it loaded.</summary>
    internal sealed class TestSource(ISmpPublicDataSource inner) : ISmpPublicDataSource
    {
        private Gate? _gate;
        private int _loads;

        public int Loads => _loads;

        /// <summary>What a replica that lags behind still has.</summary>
        public SmpPublicParticipant? Behind { get; set; }

        public Gate Arm() => _gate = new Gate();

        public async Task<SmpPublicParticipant?> LoadParticipantAsync(ParticipantIdentifier participantId, CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref _loads);
            var value = Behind ?? await inner.LoadParticipantAsync(participantId, cancellationToken);
            if (Interlocked.Exchange(ref _gate, null) is { } gate)
            {
                gate.Loaded.SetResult();
                await gate.Release.Task;
            }

            return value;
        }

        public Task<SmpSettings> LoadSettingsAsync(CancellationToken cancellationToken) => inner.LoadSettingsAsync(cancellationToken);
    }

    internal sealed class Gate
    {
        public TaskCompletionSource Loaded { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    }
}
