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

    /// <summary>The truststore is trusted instead of the system, the Directory can have a key of its own, and new files need no restart.</summary>
    [TestMethod]
    public async Task Truststore_DirectoryKey_AndReload()
    {
        using var rsa = System.Security.Cryptography.RSA.Create(2048);
        var request = new CertificateRequest("CN=127.0.0.1", rsa, System.Security.Cryptography.HashAlgorithmName.SHA256, System.Security.Cryptography.RSASignaturePadding.Pkcs1);
        var names = new SubjectAlternativeNameBuilder();
        names.AddIpAddress(IPAddress.Loopback);
        request.CertificateExtensions.Add(names.Build());
        using var created = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(30));
        using var serverCertificate = X509CertificateLoader.LoadPkcs12(created.Export(X509ContentType.Pkcs12), null);

        string? thumbprint = null;
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Testing" });
        builder.Logging.ClearProviders();
        builder.WebHost.ConfigureKestrel(k => k.Listen(IPAddress.Loopback, 0, l => l.UseHttps(new HttpsConnectionAdapterOptions
        {
            ServerCertificate = serverCertificate,
            ClientCertificateMode = ClientCertificateMode.RequireCertificate,
            ClientCertificateValidation = (_, _, _) => true,
        })));
        await using var server = builder.Build();
        server.Run(context =>
        {
            thumbprint = context.Connection.ClientCertificate!.Thumbprint;
            return Task.CompletedTask;
        });
        await server.StartAsync();

        var (keystore, directoryKeystore, truststore) = (TestKeys.WriteRsaPkcs12("pw"), TestKeys.WritePkcs12(TestKeys.Ec, "pw"), Path.GetTempFileName());
        try
        {
            // first another authority
            await File.WriteAllTextAsync(truststore, TestKeys.Ec.ExportCertificatePem());
            var options = Options.Create(new SmpServerOptions
            {
                Keystore = { Path = keystore, Password = "pw" },
                Truststore = { Path = truststore },
                Directory = { Keystore = { Path = directoryKeystore, Password = "pw" } },
            });
            using var key = new SmpSigningKey(options, NullLogger<SmpSigningKey>.Instance);
            var stores = new SmpCertificateStores(key, options, NullLogger<SmpCertificateStores>.Instance);
            using var http = new SmpOutboundHttp(key, stores, options);
            await Assert.ThrowsExactlyAsync<HttpRequestException>(() => SendAsync(false));

            await File.WriteAllTextAsync(truststore, serverCertificate.ExportCertificatePem());
            stores.ReloadIfChanged();
            await SendAsync(false);
            Assert.AreEqual(TestKeys.Rsa.Thumbprint, thumbprint);
            await SendAsync(true);
            Assert.AreEqual(TestKeys.Ec.Thumbprint, thumbprint);

            // a new key of the SMP; a broken one leaves it
            File.Copy(directoryKeystore, keystore, overwrite: true);
            stores.Reload();
            Assert.AreEqual(TestKeys.Ec.Thumbprint, key.Signer!.Certificate.Thumbprint);
            await File.WriteAllTextAsync(keystore, "x");
            await File.WriteAllTextAsync(truststore, "x");
            stores.Reload();
            Assert.AreEqual(TestKeys.Ec.Thumbprint, key.Signer!.Certificate.Thumbprint);
            Assert.IsNotNull(stores.Keystore.Error);

            Assert.AreEqual(TestKeys.Ec.Thumbprint, stores.Keystore.Certificates[0].Thumbprint);

            // the authorities of before stay, and at the start never those of the system instead
            Assert.Contains("the one before is still used", stores.Truststore.Error!);
            await SendAsync(false);
            var atStart = new SmpCertificateStores(key, options, NullLogger<SmpCertificateStores>.Instance);
            using var refusing = new SmpOutboundHttp(key, atStart, options);
            var ex = await Assert.ThrowsExactlyAsync<HttpRequestException>(() => SendByAsync(refusing, false));
            StringAssert.Contains(ex.Message, "can not be loaded");

            Task SendAsync(bool isDirectory) => SendByAsync(http, isDirectory);

            Task SendByAsync(SmpOutboundHttp by, bool isDirectory)
            {
                var message = new HttpRequestMessage(HttpMethod.Get, server.Urls.Single());
                return by.SendAsync(message, TimeSpan.FromSeconds(10), CancellationToken.None, isDirectory);
            }
        }
        finally
        {
            Array.ForEach(new[] { keystore, directoryKeystore, truststore }, File.Delete);
        }
    }

    /// <summary>A mounted secret of Kubernetes: the file is a link to one in a folder that is a link too, and only that one is changed.</summary>
    [TestMethod]
    public void Truststore_OfAReplacedFolder_IsLoadedAgain()
    {
        if (OperatingSystem.IsWindows())
        {
            // links need a right there, and Kubernetes mounts them on Linux
            return;
        }

        var folder = Directory.CreateTempSubdirectory().FullName;
        try
        {
            string InFolder(string name) => Path.Combine(folder, name);
            foreach (var (name, certificate) in new[] { ("1", TestKeys.Rsa), ("2", TestKeys.Ec) })
            {
                Directory.CreateDirectory(InFolder(name));
                File.WriteAllText(Path.Combine(folder, name, "ca.pem"), certificate.ExportCertificatePem());
            }

            Directory.CreateSymbolicLink(InFolder("data"), InFolder("1"));
            File.CreateSymbolicLink(InFolder("ca.pem"), Path.Combine("data", "ca.pem"));
            using var key = new SmpSigningKey(TestKeys.Rsa);
            var stores = new SmpCertificateStores(key, Options.Create(new SmpServerOptions { Truststore = { Path = InFolder("ca.pem") } }), NullLogger<SmpCertificateStores>.Instance);
            Assert.AreEqual(TestKeys.Rsa.Thumbprint, stores.Truststore.Certificates.Single().Thumbprint);

            Directory.Delete(InFolder("data"));
            Directory.CreateSymbolicLink(InFolder("data"), InFolder("2"));
            stores.ReloadIfChanged();
            Assert.AreEqual(TestKeys.Ec.Thumbprint, stores.Truststore.Certificates.Single().Thumbprint);
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    /// <summary>A proxy may be in the private network, but must not be asked for what is there.</summary>
    [TestMethod]
    public async Task OtherSmp_ThroughAProxy_MustBePublic()
    {
        using var listener = new System.Net.Sockets.TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var options = Options.Create(new SmpServerOptions { HttpProxy = { Address = "http://" + listener.LocalEndpoint } });
        using var key = new SmpSigningKey(TestKeys.Rsa);
        using var http = new SmpOutboundHttp(key, new SmpCertificateStores(key, options, NullLogger<SmpCertificateStores>.Instance), options);
        foreach (var url in new[] { "http://169.254.169.254/latest", "https://10.0.0.5/", "http://localhost/" })
        {
            var ex = await Assert.ThrowsExactlyAsync<HttpRequestException>(() => http.GetRemoteAsync(new Uri(url), CancellationToken.None), url);
            Assert.Contains("no public address", ex.Message);
        }

        Assert.IsFalse(listener.Pending());
        foreach (var (url, request) in new[] { ("http://93.184.215.14/x", "GET http://93.184.215.14/x"), ("https://93.184.215.14/x", "CONNECT 93.184.215.14:443") })
        {
            using var enough = new CancellationTokenSource();
            var call = http.GetRemoteAsync(new Uri(url), enough.Token);
            using (var connection = await listener.AcceptTcpClientAsync().WaitAsync(TimeSpan.FromSeconds(10)))
            {
                using var reader = new StreamReader(connection.GetStream());
                Assert.StartsWith(request, (await reader.ReadLineAsync())!);
                await enough.CancelAsync();
                await Assert.ThrowsAsync<OperationCanceledException>(() => call);
            }
        }
    }

    [TestMethod]
    public void Proxy_IsNotUsedForItsExceptions()
    {
        var options = new SmpHttpProxyOptions { Address = "http://proxy.example.org:8080", UserName = "u", Password = "p", Bypass = { "*.local", "10.0.0.1" } };
        var proxy = SmpOutboundHttp.CreateProxy(options)!;
        Assert.AreEqual("u", proxy.Credentials!.GetCredential(new Uri(options.Address), "Basic")!.UserName);
        foreach (var (url, isBypassed) in new[] { ("https://sml.example.org/", false), ("https://a.local:8443/x", true), ("http://10.0.0.1/", true), ("https://10.0.0.11/", false), ("https://a.local.example.org/", false) })
        {
            Assert.AreEqual(isBypassed, proxy.IsBypassed(new Uri(url)), url);
        }

        Assert.IsNull(SmpOutboundHttp.CreateProxy(new SmpHttpProxyOptions()));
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
        // base32(sha256("9915:test")), computed by another program
        const string expected = "eh5boavaktmbgzyh2a63dz4qov33fvp5nsdvqklucfraayoodw6a.iso6523-actorid-upis.sml.example.org";
        Assert.AreEqual(expected, BdxlLookup.GetDnsName(Participant, "sml.example.org."));
        Assert.AreEqual(expected, BdxlLookup.GetDnsName(new ParticipantIdentifier("ISO6523-actorid-upis", "9915:TEST"), "sml.example.org."));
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
