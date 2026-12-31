using System.IO.Compression;
using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Xena.Smp.Server;

namespace Xena.Smp.Tests;

/// <summary>HTTPS, the trusted proxies and the compression of the responses.</summary>
[TestClass]
public sealed class TransportTests : ManagementApiTestBase
{
    private const string Http = "http://localhost";

    [TestMethod]
    public async Task Http_IsRefusedExceptTheProbes()
    {
        await CreateByApiAsync(Participant);
        foreach (var path in new[] { Path(Participant), "/smp-status/", "/list/" + UserName })
        {
            using var response = await Host.Client.GetAsync(Http + path);
            await AssertStatusAsync(HttpStatusCode.Forbidden, response);
            Assert.AreEqual("HTTPS is required", await response.Content.ReadAsStringAsync());
        }

        await AssertStatusAsync(HttpStatusCode.Forbidden, await SendAsync(HttpMethod.Delete, Http + Path(Participant), Basic(UserName)));
        await AssertStatusAsync(HttpStatusCode.OK, await Host.Client.GetAsync(Http + "/ping"));
        await AssertStatusAsync(HttpStatusCode.OK, await Host.Client.GetAsync(Http + "/smp-ready"));

        using var secure = await Host.Client.GetAsync(Path(Participant));
        await AssertStatusAsync(HttpStatusCode.OK, secure);
        Assert.IsTrue(secure.Headers.Contains("Strict-Transport-Security"));
        using var error = await Host.Client.GetAsync("/iso6523-actorid-upis%3A%3A9915%3Aunknown");
        await AssertStatusAsync(HttpStatusCode.NotFound, error);
        Assert.IsTrue(error.Headers.Contains("Strict-Transport-Security"));
    }

    [TestMethod]
    public async Task Https_MayEndAtATrustedProxyOnly()
    {
        await CreateByApiAsync(Participant);
        await using var node = await SmpTestHost.StartAsync(
            Db.ConnectionString,
            new Dictionary<string, string?> { ["Smp:TrustedProxies:0"] = "10.1.0.0/16", ["Smp:TrustedProxies:1"] = "192.0.2.7" },
            s => s.AddSingleton<IStartupFilter, RemoteAddressFilter>());
        async Task<HttpStatusCode> GetAsync(string address, string header, string value, string? forwarded = null, string server = Http)
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, server + Path(Participant));
            request.Headers.Add(RemoteAddressFilter.Header, address);
            request.Headers.Add(header, value);
            if (forwarded is not null)
            {
                request.Headers.Add("Forwarded", forwarded);
            }

            using var response = await node.Client.SendAsync(request);
            if (response.IsSuccessStatusCode)
            {
                StringAssert.Contains(await response.Content.ReadAsStringAsync(), "https://localhost/");
            }

            return response.StatusCode;
        }

        Assert.AreEqual(HttpStatusCode.OK, await GetAsync("10.1.2.3", "X-Forwarded-Proto", "https"));
        Assert.AreEqual(HttpStatusCode.OK, await GetAsync("::ffff:10.1.2.3", "X-Forwarded-Proto", "https"));
        Assert.AreEqual(HttpStatusCode.OK, await GetAsync("192.0.2.7", "Forwarded", "for=1.2.3.4;proto=https"));
        Assert.AreEqual(HttpStatusCode.OK, await GetAsync("127.0.0.1", "X-Forwarded-Proto", "https"));
        Assert.AreEqual(HttpStatusCode.Forbidden, await GetAsync("10.1.2.3", "X-Forwarded-Proto", "http"));

        // the client used HTTP, though the proxy connects by HTTPS; anyone else may send what they like
        Assert.AreEqual(HttpStatusCode.Forbidden, await GetAsync("10.1.2.3", "X-Forwarded-Proto", "http", server: "https://localhost"));
        Assert.AreEqual(HttpStatusCode.OK, await GetAsync("10.2.0.1", "X-Forwarded-Proto", "http", server: "https://localhost"));

        // a proxy of the one header may pass the other one on from the client
        Assert.AreEqual(HttpStatusCode.Forbidden, await GetAsync("10.1.2.3", "X-Forwarded-Proto", "https", "proto=http"));
        Assert.AreEqual(HttpStatusCode.OK, await GetAsync("10.1.2.3", "X-Forwarded-Proto", "https", "proto=https"));

        // only the last value is of the proxy, the first one can be of the client
        Assert.AreEqual(HttpStatusCode.Forbidden, await GetAsync("10.1.2.3", "X-Forwarded-Proto", "https, http"));
        Assert.AreEqual(HttpStatusCode.Forbidden, await GetAsync("10.2.0.1", "X-Forwarded-Proto", "https"));
    }

    [TestMethod]
    public async Task WrongSettings_StopTheStart()
    {
        foreach (var settings in new[] { ("Smp:PublicUrl", "http://smp.example.org"), ("Smp:TrustedProxies:0", "proxy"), ("Smp:Sml:LogicalAddress", "smp"), ("Smp:Sml:RepairChunkSize", "0"), ("Smp:Sml:Parallelism", "0"), ("Smp:DnsCheck:Servers:0", "dns.example.org") })
        {
            await Assert.ThrowsExactlyAsync<OptionsValidationException>(
                () => SmpTestHost.StartAsync(Db.ConnectionString, new Dictionary<string, string?> { [settings.Item1] = settings.Item2 }));
        }
    }

    [TestMethod]
    public async Task Responses_AreCompressedByZstdElseGzip()
    {
        await CreateByApiAsync(Participant);
        var plain = await Host.Client.GetStringAsync(Path(Participant));
        foreach (var (accepted, expected) in new[]
        {
            ("gzip, deflate, br, zstd", "zstd"), ("zstd", "zstd"), ("gzip, deflate", "gzip"), ("br", null), ("zstd;q=0, gzip", "gzip"),
        })
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, Path(Participant));
            request.Headers.TryAddWithoutValidation("Accept-Encoding", accepted);
            using var response = await Host.Client.SendAsync(request);
            await AssertStatusAsync(HttpStatusCode.OK, response);
            Assert.AreEqual(expected, response.Content.Headers.ContentEncoding.SingleOrDefault(), accepted);
            await using var body = await response.Content.ReadAsStreamAsync();
            await using Stream decoded = expected switch
            {
                "zstd" => new ZstandardStream(body, CompressionMode.Decompress),
                "gzip" => new GZipStream(body, CompressionMode.Decompress),
                _ => body,
            };
            Assert.AreEqual(plain, await new StreamReader(decoded).ReadToEndAsync());
        }
    }

    [TestMethod]
    public async Task BackgroundWork_IsAwaitedWhenTheNodeStops()
    {
        using var work = new SmpBackgroundWork();
        var done = false;
        work.Run(async ct =>
        {
            await Task.Delay(300, ct);
            done = true;
        });
        await work.StopAsync(CancellationToken.None);
        Assert.IsTrue(done);

        // the shutdown timeout is over
        var cancelled = false;
        work.Run(async ct =>
        {
            try
            {
                await Task.Delay(Timeout.Infinite, ct);
            }
            catch (OperationCanceledException)
            {
                cancelled = true;
            }
        });
        using var timeout = new CancellationTokenSource(100);
        await work.StopAsync(timeout.Token);
        Assert.IsTrue(cancelled);
    }

    /// <summary>The test server has no addresses: takes that of a header.</summary>
    private sealed class RemoteAddressFilter : IStartupFilter
    {
        public const string Header = "X-Test-Address";

        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            app.Use((context, rest) =>
            {
                context.Connection.RemoteIpAddress = IPAddress.Parse(context.Request.Headers[Header].ToString());
                return rest(context);
            });
            next(app);
        };
    }
}
