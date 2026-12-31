using System.Net;
using System.Net.Security;
using System.Security.Cryptography.X509Certificates;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Server.Kestrel.Https;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xena.Smp.Domain;
using Xena.Smp.Identifiers;
using Xena.Smp.Server;
using Xena.Smp.Server.Sml;
using Xena.Smp.Sml;

namespace Xena.Smp.Tests;

/// <summary>The calls to other servers over a real connection, and what needs none.</summary>
[TestClass]
public sealed class OutboundTests
{
    private static readonly ParticipantIdentifier Participant = new("iso6523-actorid-upis", "9915:test");

    /// <summary>The certificate of the keystore is the one of the TLS client, and the SOAP action is sent as the WSDL has it.</summary>
    [TestMethod]
    public async Task Sml_OverHttps_GetsTheCertificateOfTheSmp()
    {
        string? thumbprint = null, soapAction = null;
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Testing" });
        builder.Logging.ClearProviders();
        builder.WebHost.ConfigureKestrel(k => k.Listen(IPAddress.Loopback, 0, l => l.UseHttps(new HttpsConnectionAdapterOptions
        {
            ServerCertificate = TestKeys.Rsa,
            ClientCertificateMode = ClientCertificateMode.RequireCertificate,
            ClientCertificateValidation = (_, _, _) => true,
        })));
        await using var server = builder.Build();
        server.Run(async context =>
        {
            thumbprint = context.Connection.ClientCertificate!.Thumbprint;
            soapAction = context.Request.Headers["SOAPAction"];
            await context.Response.WriteAsync("""<s:Envelope xmlns:s="http://schemas.xmlsoap.org/soap/envelope/"><s:Body/></s:Envelope>""");
        });
        await server.StartAsync();

        var path = TestKeys.WriteRsaPkcs12("pw");
        try
        {
            using var key = new SmpSigningKey(Options.Create(new SmpServerOptions { Keystore = { Path = path, Password = "pw" } }), NullLogger<SmpSigningKey>.Instance);
            using var strict = new SmpOutboundHttp(key);
            await Assert.ThrowsExactlyAsync<SmlException>(() => ClientOf(strict, server.Urls.Single()).CreateParticipantAsync("ID", Participant, CancellationToken.None), "a server certificate nobody trusts");

            var handler = SmpOutboundHttp.CreateHandler(key);
            handler.SslOptions.RemoteCertificateValidationCallback = (_, _, _, errors) => (errors & SslPolicyErrors.RemoteCertificateNotAvailable) == 0;
            using var http = new SmpOutboundHttp(key, handler);
            await ClientOf(http, server.Urls.Single()).CreateParticipantAsync("ID", Participant, CancellationToken.None);
        }
        finally
        {
            File.Delete(path);
        }

        Assert.AreEqual(TestKeys.Rsa.Thumbprint, thumbprint);
        Assert.AreEqual("\"http://busdox.org/serviceMetadata/ManageBusinessIdentifierService/1.0/         :createIn\"", soapAction);
    }

    [TestMethod]
    public async Task Sml_WithoutKeyOrTooSlow_IsAnErrorOfTheCommunication()
    {
        using var noKey = new SmpSigningKey(Options.Create(new SmpServerOptions()), NullLogger<SmpSigningKey>.Instance);
        using var withoutKey = new SmpOutboundHttp(noKey, new FakePeppolNetwork());
        var ex = await Assert.ThrowsExactlyAsync<SmlException>(() => ClientOf(withoutKey, "https://sml.test").CreateParticipantAsync("ID", Participant, CancellationToken.None));
        Assert.AreEqual(SmlErrorKind.Communication, ex.Kind);
        StringAssert.Contains(ex.Message, "no certificate");

        using var key = new SmpSigningKey(TestKeys.Rsa);
        using var slow = new SmpOutboundHttp(key, new SlowHandler());
        ex = await Assert.ThrowsExactlyAsync<SmlException>(() => ClientOf(slow, "https://sml.test").CreateParticipantAsync("ID", Participant, CancellationToken.None));
        StringAssert.Contains(ex.Message, "No answer");
    }

    [TestMethod]
    public void DnsName_IsThatOfTheSpecification()
    {
        // the example of the Peppol policy for the use of identifiers
        Assert.AreEqual(
            "eh5bokax55nysdgeqe4mqkgrrfdy7skgqgbznh6bxzpmxksdvdxq.iso6523-actorid-upis.sml.example.org".Length,
            BdxlLookup.GetDnsName(Participant, "sml.example.org.").Length);
        var hash = System.Security.Cryptography.SHA256.HashData("9915:test"u8);
        var first = "abcdefghijklmnopqrstuvwxyz234567"[hash[0] >> 3];
        var last = "abcdefghijklmnopqrstuvwxyz234567"[(hash[31] & 1) << 4];
        var name = BdxlLookup.GetDnsName(new ParticipantIdentifier("ISO6523-actorid-upis", "9915:TEST"), "sml.example.org.");
        Assert.AreEqual((first, last), (name[0], name[51]));
        StringAssert.EndsWith(name, ".iso6523-actorid-upis.sml.example.org");
    }

    [TestMethod]
    [DataRow("!^.*$!https://smp.example.org!", "https://smp.example.org")]
    [DataRow("!^(.*)$!https://smp.example.org/\\1!", "https://smp.example.org/abc")]
    [DataRow("!ABC!https://smp.example.org!i", "https://smp.example.org")]
    [DataRow("!xyz!https://smp.example.org!", null)]
    [DataRow("!(!https://smp.example.org!", null)]
    [DataRow("!.*!javascript:1!", null)]
    [DataRow("nonsense", null)]
    [DataRow("", null)]
    public void NaptrSubstitution(string substitution, string? expected) => Assert.AreEqual(expected, BdxlLookup.Apply(substitution, "abc"));

    [TestMethod]
    public void Differ_IgnoresChangesWhileTheSmlWasRead()
    {
        var differ = new SmlSyncDiffer(["a", "deleted", "missing"]);
        foreach (var id in new[] { "a", "created", "orphan" })
        {
            differ.Add(id);
        }

        var (missing, orphans) = differ.GetDifferences(new HashSet<string> { "a", "created", "missing" });
        CollectionAssert.AreEqual(new[] { "missing" }, missing.ToArray());
        CollectionAssert.AreEqual(new[] { "orphan" }, orphans.ToArray());
    }

    private static SmlClient ClientOf(SmpOutboundHttp http, string url)
        => new(http, new SmlInfo("x", "x", "x.", url.Replace("127.0.0.1", "localhost", StringComparison.Ordinal), "/smp", "/participant", true), TimeSpan.FromSeconds(url.Contains("sml.test", StringComparison.Ordinal) ? 0.2 : 10));

    private sealed class SlowHandler : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            await Task.Delay(Timeout.Infinite, cancellationToken);
            throw new InvalidOperationException();
        }
    }
}
