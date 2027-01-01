using System.Net;
using System.Net.Sockets;
using Garnet;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Xena.Smp.Server;
using Xena.Smp.Server.Sml;

namespace Xena.Smp.Tests;

/// <summary>A node of the SMP server on a test server.</summary>
internal sealed class SmpTestHost : IAsyncDisposable
{
    private readonly WebApplication _app;

    private SmpTestHost(WebApplication app)
    {
        _app = app;
        Client = app.GetTestClient();
        Client.BaseAddress = new Uri("https://localhost/");
    }

    public HttpClient Client { get; }

    public IServiceProvider Services => _app.Services;

    public T Get<T>()
        where T : notnull
        => _app.Services.GetRequiredService<T>();

    /// <summary>Starts a node on the database; <paramref name="settings"/> are configuration keys like <c>Smp:RestType</c>.</summary>
    public static async Task<SmpTestHost> StartAsync(
        string connectionString,
        IDictionary<string, string?>? settings = null,
        Action<IServiceCollection>? services = null,
        string pathBase = "",
        string? webRoot = null)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Testing", WebRootPath = webRoot });
        builder.WebHost.UseTestServer();
        builder.Logging.ClearProviders();
        var values = new Dictionary<string, string?>
        {
            ["ConnectionStrings:Smp"] = connectionString,
            ["Smp:Keystore:Path"] = KeystorePath,
            ["Smp:Keystore:Password"] = KeystorePassword,

            // the certificates of the tests are not of Peppol
            ["Smp:Truststore:Path"] = "",
            ["Smp:Cache:SecondInvalidationDelay"] = "00:00:00.300",
        };
        foreach (var (key, value) in settings ?? new Dictionary<string, string?>())
        {
            values[key] = value;
        }

        builder.Configuration.AddInMemoryCollection(values);
        services?.Invoke(builder.Services);

        // no test may reach a real SML or Peppol Directory: every call goes to the fake of the test, else it fails
        builder.Services.TryAddSingleton(p => new SmpOutboundHttp(p.GetRequiredService<SmpSigningKey>(), new FakePeppolNetwork { IsReachable = false }));
        builder.Services.TryAddSingleton<INaptrResolver, FakeNaptrResolver>();
        builder.Services.AddSmpServer(builder.Configuration);
        var app = builder.Build();
        if (pathBase.Length > 0)
        {
            app.UsePathBase(pathBase);
        }

        app.UseSmpServer();
        await app.StartAsync();
        return new SmpTestHost(app);
    }

    public async ValueTask DisposeAsync()
    {
        Client.Dispose();
        await _app.StopAsync();
        await _app.DisposeAsync();
    }

    private const string KeystorePassword = "test-password";

    private static readonly Lazy<string> Keystore = new(() => TestKeys.WriteRsaPkcs12(KeystorePassword));

    private static string KeystorePath => Keystore.Value;
}

/// <summary>A Garnet server in the test process.</summary>
internal sealed class TestGarnet : IDisposable
{
    private GarnetServer? _server;

    public TestGarnet()
    {
        Port = GetFreePort();
        Start();
    }

    public int Port { get; }

    public string Configuration => "127.0.0.1:" + Port;

    public void Start()
    {
        _server = new GarnetServer(["--bind", "127.0.0.1", "--port", Port.ToString(System.Globalization.CultureInfo.InvariantCulture), "--memory", "64m"]);
        _server.Start();
    }

    public void Stop()
    {
        _server?.Dispose();
        _server = null;
    }

    public void Dispose() => Stop();

    public static int GetFreePort()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        return ((IPEndPoint)listener.LocalEndpoint).Port;
    }
}
