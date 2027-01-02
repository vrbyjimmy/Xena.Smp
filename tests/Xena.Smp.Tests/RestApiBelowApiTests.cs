using System.Net;
using System.Collections.Concurrent;
using System.Xml.Linq;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Xena.Smp.Data.Managers;
using Xena.Smp.Domain;
using Xena.Smp.Publishing;
using Xena.Smp.Server.Rest;

namespace Xena.Smp.Tests;

/// <summary>The REST API below <c>/api</c>, beside the API of the administration.</summary>
[TestClass]
public sealed class RestApiBelowApiTests : ManagementApiTestBase
{
    private const string Prefix = "/api";

    [TestMethod]
    public async Task Participant_IsWrittenReadAndDeleted()
    {
        var (_, secret) = await Host.Get<ApiTokenManager>().CreateAsync(UserId);
        var path = Prefix + Path(Participant);
        await AssertStatusAsync(HttpStatusCode.NotFound, await SendAsync(HttpMethod.Get, path, Bearer(secret)));
        await AssertStatusAsync(HttpStatusCode.OK, await SendAsync(HttpMethod.Put, path, Bearer(secret), ServiceGroupXml(Participant)));
        await AssertStatusAsync(HttpStatusCode.OK, await SendAsync(HttpMethod.Put, Prefix + Path(Participant, Invoice), Bearer(secret), ServiceMetadataXml(Participant, Invoice)));
        Assert.AreEqual(UserId, (await Host.Get<ServiceGroupManager>().GetAsync(Participant))!.OwnerId);

        // encoded or not, and the URLs of the answer work
        var body = await Host.Client.GetStringAsync(path);
        StringAssert.Contains(await Host.Client.GetStringAsync(Prefix + "/" + Participant.UriEncoded), Participant.Value);
        var href = XDocument.Parse(body).Descendants(SmpNamespaces.PeppolSmp + "ServiceMetadataReference").Single().Attribute("href")!.Value;
        StringAssert.StartsWith(href, "https://localhost/api/");
        await AssertStatusAsync(HttpStatusCode.OK, await Host.Client.GetAsync(href));

        await AssertStatusAsync(HttpStatusCode.OK, await SendAsync(HttpMethod.Delete, path, Bearer(secret)));
        Assert.IsNull(await Host.Get<ServiceGroupManager>().GetAsync(Participant));
    }

    [TestMethod]
    public async Task Participant_NeedsALoginToWrite()
    {
        await AssertStatusAsync(HttpStatusCode.Forbidden, await SendAsync(HttpMethod.Put, Prefix + Path(Participant), null, ServiceGroupXml(Participant)));
        Assert.IsNull(await Host.Get<ServiceGroupManager>().GetAsync(Participant));
    }

    [TestMethod]
    public async Task OtherCalls_AreAnsweredAsAtTheRoot()
    {
        foreach (var path in new[] { "/servicegroupids/all", "/migration/outbound", "/list/" + Uri.EscapeDataString(UserName) })
        {
            using var root = await AsUserAsync(HttpMethod.Get, path);
            using var below = await AsUserAsync(HttpMethod.Get, Prefix + path);
            Assert.AreEqual(HttpStatusCode.OK, root.StatusCode, path);
            Assert.AreEqual(root.StatusCode, below.StatusCode, path);
        }
    }

    [TestMethod]
    public async Task Administration_KeepsItsCalls()
    {
        using (var application = await Host.Client.GetAsync(Prefix + "/application"))
        {
            Assert.AreEqual(HttpStatusCode.OK, application.StatusCode);
        }

        // the REST API would take this login, the administration has its own
        await AssertStatusAsync(HttpStatusCode.Unauthorized, await AsAdminAsync(HttpMethod.Get, Prefix + "/endpoints"));
        await AssertStatusAsync(HttpStatusCode.Unauthorized, await AsAdminAsync(HttpMethod.Get, Prefix + "/migrations"));
    }

    [TestMethod]
    [DataRow("/api/migration/inbound/")]
    [DataRow("/api//migration/inbound/")]
    public async Task MigrationKey_IsNotInTheLog(string start)
    {
        const string key = "Secret#Key1$";
        var log = new Capture();
        var host = await StartAsync(new() { ["Logging:LogLevel:Xena.Smp"] = "Information" }, services: s => s.AddSingleton<ILoggerProvider>(log));
        using var response = await SendAsync(HttpMethod.Put, start + Uri.EscapeDataString(Participant.UriEncoded) + "/" + Uri.EscapeDataString(key), null, host: host);
        Assert.IsFalse(response.IsSuccessStatusCode);
        Assert.Contains(m => m.Contains("migration/inbound/", StringComparison.Ordinal), log.Messages);
        Assert.DoesNotContain(m => m.Contains("Secret", StringComparison.Ordinal), log.Messages);
    }

    [TestMethod]
    public async Task ReadOnlyNode_OnlyReads()
    {
        await Host.Get<ServiceGroupManager>().CreateAsync(UserId, Participant);
        var reader = await StartAsync(new() { ["Smp:ReadOnly"] = "true" });
        await AssertStatusAsync(HttpStatusCode.OK, await SendAsync(HttpMethod.Get, Prefix + Path(Participant), null, host: reader));
        await AssertStatusAsync(HttpStatusCode.NotFound, await SendAsync(HttpMethod.Delete, Prefix + Path(Participant), Basic(UserName), host: reader));
        await AssertStatusAsync(HttpStatusCode.NotFound, await SendAsync(HttpMethod.Get, Prefix + "/application", null, host: reader));
        Assert.IsNotNull(await Host.Get<ServiceGroupManager>().GetAsync(Participant));
    }

    [TestMethod]
    [DataRow("/iso6523-actorid-upis::9915:api", true)]
    [DataRow("/iso6523-actorid-upis::9915:api/services/busdox-docid-qns::x", true)]
    [DataRow("/businesscard/iso6523-actorid-upis::9915:api", true)]
    [DataRow("/bdxr-smp-2/iso6523-actorid-upis::9915:api", true)]
    [DataRow("/endpoints/url/bulk-change", true)]
    [DataRow("/endpoints", false)]
    [DataRow("/business-card", false)]
    [DataRow("/service-groups", false)]
    [DataRow("/access-points/iso6523-actorid-upis::9915:api", false)]
    [DataRow("/", false)]
    [DataRow("", false)]
    public void IsRestApi_TellsThemApart(string path, bool expected) => Assert.AreEqual(expected, SmpRestApiBelowApi.IsRestApi(path));

    private sealed class Capture : ILoggerProvider, ILogger
    {
        public ConcurrentQueue<string> Messages { get; } = [];

        public ILogger CreateLogger(string categoryName) => this;

        public void Dispose()
        {
            // nothing to free
        }

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull
            => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
            => Messages.Enqueue(formatter(state, exception));
    }
}
