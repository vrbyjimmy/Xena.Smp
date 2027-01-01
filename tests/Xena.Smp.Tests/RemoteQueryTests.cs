// Xena.Smp - .NET port of phoss-SMP (https://github.com/phax/phoss-smp). Copyright 2026-2027 Jakub Vrbata.
// Licensed under the Apache License, Version 2.0 (see LICENSE).

using System.Net;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using Xena.Smp.Data.Managers;
using Xena.Smp.Domain;
using Xena.Smp.Identifiers;
using Xena.Smp.Publishing;
using Xena.Smp.Server;
using Xena.Smp.Server.Sml;
using Xena.Smp.Sml;

namespace Xena.Smp.Tests;

/// <summary>The lookup of participants at other SMPs: here the SMP asks itself under another name.</summary>
[TestClass]
public class RemoteQueryTests : DatabaseTestBase
{
    private static readonly ParticipantIdentifier Participant = SmpXmlTests.Participant;
    private static readonly string Id = Uri.EscapeDataString(Participant.UriEncoded);
    private static readonly string DocumentType = Uri.EscapeDataString(SmpXmlTests.Invoice.UriEncoded);
    private static readonly string Redirected = Uri.EscapeDataString(SmpXmlTests.Redirected.UriEncoded);

    private readonly FakeNaptrResolver _dns = new();
    private readonly OtherSmp _other = new();

    private async Task<SmpTestHost> StartAsync(string restType = "peppol", bool enabled = true, params (string Key, string Value)[] settings)
    {
        var values = new Dictionary<string, string?>
        {
            ["Smp:RestType"] = restType,
            ["Smp:Rest:RemoteQueryEnabled"] = enabled.ToString(),
            ["Smp:Settings:SmlInfoId"] = "peppoltest",
            ["Smp:Settings:DirectoryIntegrationEnabled"] = "true",
        };
        foreach (var (key, value) in settings)
        {
            values[key] = value;
        }

        var host = await SmpTestHost.StartAsync(Db.ConnectionString, values, services => services
            .AddSingleton<INaptrResolver>(_dns)
            .AddSingleton(p => new SmpOutboundHttp(p.GetRequiredService<SmpSigningKey>(), _other)));
        _other.Client = host.Client;
        var sml = (await host.Get<SmlInfoManager>().GetAsync("peppoltest"))!;
        _dns.Records[BdxlLookup.GetDnsName(Participant, sml.DnsZone)] = [new NaptrRecord(100, 10, "U", "Meta:SMP", "!.*!https://other.test/!")];
        return host;
    }

    private static async Task<JsonObject> GetAsync(SmpTestHost host, string path)
    {
        using var response = await host.Client.GetAsync(path);
        var text = await response.Content.ReadAsStringAsync();
        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode, text);
        Assert.AreEqual("public, max-age=3600", response.Headers.CacheControl!.ToString());
        return (JsonObject)JsonNode.Parse(text)!;
    }

    private static async Task RefusedAsync(SmpTestHost host, string path, HttpStatusCode status, string message)
    {
        using var response = await host.Client.GetAsync(path);
        Assert.Contains(message, await response.Content.ReadAsStringAsync());
        Assert.AreEqual(status, response.StatusCode);
    }

    [TestMethod]
    [DataRow("peppol", "peppol")]
    [DataRow("bdxr", "bdxr1")]
    [DataRow("bdxr2", "bdxr2")]
    public async Task DocumentTypesAndEndpoints_AreAnswered(string restType, string smpType)
    {
        await using var host = await StartAsync(restType);
        await PublicApiTests.CreateParticipantAsync(host);

        var types = await GetAsync(host, "/smpquery/" + Id);
        Assert.AreEqual(smpType, (string?)types["smptype"]);
        Assert.AreEqual(Participant.UriEncoded, (string?)types["participantID"]);
        var url = types["urls"]!.AsArray().Single()!;
        Assert.AreEqual(SmpXmlTests.Invoice.UriEncoded, (string?)url["documentTypeID"]);
        Assert.IsNull(url["error"]);
        Assert.IsNotNull(types["queryDateTime"]);
        Assert.IsNotNull(types["queryDurationMillis"]);

        var metadata = await GetAsync(host, $"/smpquery/{Id}/{DocumentType}");
        Assert.AreEqual(SmpXmlTests.Invoice.UriEncoded, (string?)metadata["documentTypeID"]);
        Assert.Contains("CN=", (string)metadata["signatureCertificateDetails"]!["subject"]!["name"]!);
        var process = restType == "bdxr2" ? metadata["processMetadata"]![0]! : metadata["serviceinfo"]!["processes"]![0]!;
        var endpoint = process["endpoints"]![0]!;
        Assert.AreEqual("https://ap.example.org/as4", (string?)endpoint["endpointReference"]);
        Assert.AreEqual("peppol-transport-as4-v2_0", (string?)endpoint["transportProfile"]);
        var details = (restType == "bdxr2" ? endpoint["certificates"]![0]! : endpoint)["certificateDetails"]!;
        Assert.IsTrue((bool)details["parsable"]!);
        Assert.AreEqual(TestKeys.Rsa.SerialNumber.TrimStart('0').ToLowerInvariant(), (string?)details["serial16"]);
        Assert.AreEqual("SHA256withRSA", (string?)details["sigAlgName"]);

        await RefusedAsync(host, $"/smpquery/{Id}/{Redirected}", HttpStatusCode.NotFound, "has nothing of this kind");
    }

    [TestMethod]
    public async Task BusinessCard_IsAnsweredAloneAndWithTheDocumentTypes()
    {
        await using var host = await StartAsync();
        await PublicApiTests.CreateParticipantAsync(host);
        await RefusedAsync(host, "/businesscardquery/" + Id, HttpStatusCode.NotFound, "has nothing of this kind");
        var entity = new SmpBusinessCardEntity { CountryCode = "CZ", RegistrationDate = new DateOnly(2020, 2, 3) };
        entity.Names.Add(new SmpBusinessCardName("Company", "cs"));
        entity.Contacts.Add(new SmpBusinessCardContact("office", null, null, "office@example.org"));
        await host.Get<BusinessCardManager>().CreateOrUpdateAsync(new SmpBusinessCard(Participant, [entity]));

        var card = await GetAsync(host, "/businesscardquery/" + Id);
        Assert.AreEqual(Participant.Value, (string?)card["participant"]!["value"]);
        Assert.AreEqual("""{"name":[{"name":"Company","language":"cs"}],"countrycode":"CZ","contact":[{"type":"office","email":"office@example.org"}],"regdate":"2020-02-03"}""", card["entity"]![0]!.ToJsonString());

        Assert.IsNull((await GetAsync(host, "/smpquery/" + Id))["businessCard"]);
        var both = await GetAsync(host, "/smpquery/" + Id + "?businessCard=true");
        Assert.AreEqual("CZ", (string?)both["businessCard"]!["entity"]![0]!["countrycode"]);
        Assert.HasCount(1, both["urls"]!.AsArray());
    }

    [TestMethod]
    public async Task Redirect_IsFollowedOnceAndItsSignerChecked()
    {
        await using var host = await StartAsync();
        await PublicApiTests.CreateParticipantAsync(host);
        var target = $"https://third.test/{Id}/services/{DocumentType}";
        async Task RedirectAsync(string uid) => await host.Get<RedirectManager>().CreateOrUpdateAsync(new SmpRedirect(Participant, SmpXmlTests.Redirected, target, uid, null, null));

        await RedirectAsync(TestKeys.Rsa.Subject);
        var metadata = await GetAsync(host, $"/smpquery/{Id}/{Redirected}");
        Assert.AreEqual("https://ap.example.org/as4", (string?)metadata["serviceinfo"]!["processes"]![0]!["endpoints"]![0]!["endpointReference"]);
        Assert.Contains(target, _other.Calls);

        // as Java writes a name with a type that it does not know
        var hex = Convert.ToHexString(System.Text.Encoding.UTF8.GetBytes(TestKeys.Rsa.GetNameInfo(System.Security.Cryptography.X509Certificates.X509NameType.SimpleName, false)));
        await RedirectAsync(TestKeys.Rsa.Subject.Replace("CN=" + TestKeys.Rsa.GetNameInfo(System.Security.Cryptography.X509Certificates.X509NameType.SimpleName, false), $"2.5.4.3=#0c{hex.Length / 2:x2}{hex}", StringComparison.Ordinal));
        await GetAsync(host, $"/smpquery/{Id}/{Redirected}");

        await RedirectAsync("CN=Somebody else");
        await RefusedAsync(host, $"/smpquery/{Id}/{Redirected}", HttpStatusCode.InternalServerError, "not the one that the redirect names");
        await GetAsync(host, $"/smpquery/{Id}/{Redirected}?verifySignature=false");
    }

    [TestMethod]
    [DataRow("peppol")]
    [DataRow("bdxr")]
    [DataRow("bdxr2")]
    public async Task AnswerAboutSomethingElse_IsRefused(string restType)
    {
        await using var host = await StartAsync(restType);
        await PublicApiTests.CreateParticipantAsync(host);
        var other = new ParticipantIdentifier(Participant.Scheme, "9915:someone-else");
        var sml = (await host.Get<SmlInfoManager>().GetAsync("peppoltest"))!;
        _dns.Records[BdxlLookup.GetDnsName(other, sml.DnsZone)] = [new NaptrRecord(100, 10, "U", "Meta:SMP", "!.*!https://other.test/!")];
        _other.Redirect = url => url.Replace("someone-else", "xml", StringComparison.Ordinal);
        await RefusedAsync(host, $"/smpquery/{Uri.EscapeDataString(other.UriEncoded)}/{DocumentType}", HttpStatusCode.InternalServerError, "the answer is about the participant");

        _other.Redirect = url => url.Replace(Redirected, DocumentType, StringComparison.Ordinal);
        await RefusedAsync(host, $"/smpquery/{Id}/{Redirected}", HttpStatusCode.InternalServerError, "the answer is about the document type");
    }

    [TestMethod]
    public async Task DocumentTypeOfACaseInsensitiveScheme_IsFound()
    {
        await using var host = await StartAsync("bdxr", settings: ("Smp:IdentifierType", "bdxr1"));
        await PublicApiTests.CreateParticipantAsync(host);

        // the other SMP writes it as it was registered
        _other.Redirect = url => url[..(url.LastIndexOf('/') + 1)] + DocumentType;
        _other.Change = s => s.Replace(SmpXmlTests.Invoice.Value, "urn:Foo:Invoice-2::Invoice", StringComparison.Ordinal).Replace(SmpXmlTests.Invoice.Scheme, "bdx-docid-qns", StringComparison.Ordinal);
        var id = Uri.EscapeDataString("bdx-docid-qns::urn:Foo:Invoice-2::Invoice");
        await GetAsync(host, $"/smpquery/{Id}/{id}?verifySignature=false");
    }

    [TestMethod]
    public async Task ChangedOrInvalidAnswer_IsRefused()
    {
        await using var host = await StartAsync();
        await PublicApiTests.CreateParticipantAsync(host);
        var path = $"/smpquery/{Id}/{DocumentType}";
        _other.Change = s => s.Replace("ap.example.org", "evil.example.org", StringComparison.Ordinal);
        await RefusedAsync(host, path, HttpStatusCode.InternalServerError, "its signature is not valid");
        Assert.IsNull((await GetAsync(host, path + "?verifySignature=false"))["signatureCertificateDetails"]);

        _other.Change = s => s.Replace("ServiceEndpointList", "Endpoints", StringComparison.Ordinal);
        await RefusedAsync(host, path + "?verifySignature=false", HttpStatusCode.InternalServerError, "the answer is not valid");
        await GetAsync(host, path + "?verifySignature=false&xmlSchemaValidation=false");

        _other.Change = _ => "no XML";
        await RefusedAsync(host, "/smpquery/" + Id, HttpStatusCode.InternalServerError, "The query of");
        _other.Change = _ => "<other/>";
        await RefusedAsync(host, path + "?verifySignature=false&xmlSchemaValidation=false", HttpStatusCode.InternalServerError, "no service metadata");
    }

    [TestMethod]
    public async Task Signer_MustComeFromTheTruststoreWhenThereIsOne()
    {
        var file = Path.GetTempFileName();
        try
        {
            await File.WriteAllTextAsync(file, TestKeys.Ec.ExportCertificatePem());
            await using (var host = await StartAsync(settings: ("Smp:Truststore:Path", file)))
            {
                await PublicApiTests.CreateParticipantAsync(host);
                await RefusedAsync(host, $"/smpquery/{Id}/{DocumentType}", HttpStatusCode.InternalServerError, "is not trusted");
            }

            await File.WriteAllTextAsync(file, TestKeys.Rsa.ExportCertificatePem());
            await using var trusting = await StartAsync(settings: ("Smp:Truststore:Path", file));
            await GetAsync(trusting, $"/smpquery/{Id}/{DocumentType}");
        }
        finally
        {
            File.Delete(file);
        }
    }

    [TestMethod]
    public async Task Refusals_HaveTheStatusOfPhoss()
    {
        await using (var off = await StartAsync(enabled: false))
        {
            await RefusedAsync(off, "/smpquery/" + Id, HttpStatusCode.PreconditionFailed, "The remote query API is disabled. getRemoteDocTypes will not be executed");
            await RefusedAsync(off, $"/smpquery/{Id}/{DocumentType}", HttpStatusCode.PreconditionFailed, "getRemoteServiceInformation");
            await RefusedAsync(off, "/businesscardquery/" + Id, HttpStatusCode.PreconditionFailed, "getRemoteBusinessCard");
        }

        await using var host = await StartAsync();
        await RefusedAsync(host, "/smpquery/unknown-scheme%3A%3Ax", HttpStatusCode.BadRequest, "Failed to parse Service Group ID");
        await RefusedAsync(host, $"/smpquery/{Id}/x", HttpStatusCode.BadRequest, "Failed to parse Document Type ID");
        await RefusedAsync(host, "/smpquery/iso6523-actorid-upis%3A%3A9915%3Anobody", HttpStatusCode.NotFound, "is not registered in the DNS zone");
        await RefusedAsync(host, "/smpquery/" + Id, HttpStatusCode.NotFound, "has nothing of this kind");
        _other.Client = null;
        await RefusedAsync(host, "/smpquery/" + Id, HttpStatusCode.InternalServerError, "The query of");
        var settings = host.Get<SettingsManager>();
        await settings.UpdateAsync((await settings.GetAsync()) with { SmlInfoId = null });
        await RefusedAsync(host, "/smpquery/" + Id, HttpStatusCode.PreconditionFailed, "Currently no SML is available");
    }

    [TestMethod]
    [DataRow("93.184.215.14", true)]
    [DataRow("2606:2800:21f::1", true)]
    [DataRow("10.1.2.3", false)]
    [DataRow("127.0.0.1", false)]
    [DataRow("169.254.169.254", false)]
    [DataRow("172.31.0.1", false)]
    [DataRow("255.255.255.255", false)]
    [DataRow("::1", false)]
    [DataRow("::", false)]
    [DataRow("::ffff:192.168.1.1", false)]
    [DataRow("64:ff9b::a00:1", false)]
    [DataRow("fd00::1", false)]
    [DataRow("fe80::1", false)]
    public void PrivateAddresses_AreNotPublic(string address, bool isPublic) => Assert.AreEqual(isPublic, SmpOutboundHttp.IsPublic(IPAddress.Parse(address)));

    [TestMethod]
    public async Task PrivateNetwork_IsCalledOnlyWithTheOption()
    {
        using var listener = new System.Net.Sockets.TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var url = new Uri($"http://localhost:{((IPEndPoint)listener.LocalEndpoint).Port}/");
        async Task<string> CallAsync(bool isAllowed)
        {
            var options = Microsoft.Extensions.Options.Options.Create(new SmpServerOptions { Rest = new SmpRestOptions { RemoteQueryPrivateNetworks = isAllowed, RemoteQueryTimeout = TimeSpan.FromMilliseconds(500) } });
            var key = new SmpSigningKey(options, Microsoft.Extensions.Logging.Abstractions.NullLogger<SmpSigningKey>.Instance);
            using var http = new SmpOutboundHttp(key, new SmpCertificateStores(key, options, Microsoft.Extensions.Logging.Abstractions.NullLogger<SmpCertificateStores>.Instance), options);
            try
            {
                await http.GetRemoteAsync(url, CancellationToken.None);
                return "answered";
            }
            catch (Exception ex) when (ex is HttpRequestException or TimeoutException)
            {
                return ex.GetType().Name + " " + ex.Message;
            }
        }

        Assert.Contains("has no public address", await CallAsync(false));
        Assert.IsFalse(listener.Pending());

        // connected, but nobody answers
        Assert.Contains(nameof(TimeoutException), await CallAsync(true));
        Assert.IsTrue(listener.Pending());
    }

    private sealed class OtherSmp : HttpMessageHandler
    {
        public HttpClient? Client { get; set; }

        public Func<string, string>? Change { get; set; }

        public Func<string, string>? Redirect { get; set; }

        public List<string> Calls { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Calls.Add(request.RequestUri!.AbsoluteUri);
            Assert.IsTrue(request.RequestUri.Host is "other.test" or "third.test", "Unexpected host " + request.RequestUri);
            if (Client is null)
            {
                throw new HttpRequestException("There is no network in the tests");
            }

            using var answer = await Client.GetAsync(Redirect is null ? request.RequestUri.PathAndQuery : Redirect(request.RequestUri.PathAndQuery), cancellationToken);
            var bytes = await answer.Content.ReadAsByteArrayAsync(cancellationToken);
            return new HttpResponseMessage(answer.StatusCode) { Content = new ByteArrayContent(Change is null ? bytes : System.Text.Encoding.UTF8.GetBytes(Change(System.Text.Encoding.UTF8.GetString(bytes)))) };
        }
    }
}
