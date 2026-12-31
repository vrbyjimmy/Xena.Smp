using System.Net.Http.Headers;
using System.Text;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Xena.Smp.Data.Entities;
using Xena.Smp.Data.Managers;
using Xena.Smp.Data.Security;
using Xena.Smp.Domain;
using Xena.Smp.Identifiers;
using Xena.Smp.Publishing;
using Xena.Smp.Server;

namespace Xena.Smp.Tests;

/// <summary>A node on a database of its own with an administrator and a plain user.</summary>
public abstract class ManagementApiTestBase
{
    internal const string AdminName = "admin@example.org";
    internal const string UserName = "user@example.org";
    internal const string Password = "Secret-Pass1";

    internal static readonly ParticipantIdentifier Participant = new("iso6523-actorid-upis", "9915:api");
    internal static readonly DocumentTypeIdentifier Invoice = SmpXmlTests.Invoice;
    internal static readonly ProcessIdentifier Billing = new("cenbii-procid-ubl", "urn:fdc:peppol.eu:2017:poacc:billing:01:1.0");
    internal static readonly string Certificate = Convert.ToBase64String(TestKeys.Rsa.RawData);

    private readonly List<SmpTestHost> _hosts = [];

    internal TestDatabase Db { get; private set; } = null!;

    internal SmpTestHost Host { get; private set; } = null!;

    internal string AdminId { get; private set; } = null!;

    internal string UserId { get; private set; } = null!;

    /// <summary>The configuration of <see cref="Host"/>.</summary>
    internal virtual Dictionary<string, string?>? HostSettings => null;

    /// <summary>Registers services of <see cref="Host"/>.</summary>
    internal virtual void ConfigureHost(IServiceCollection services)
    {
    }

    [TestInitialize]
    public async Task CreateDatabaseAsync()
    {
        Db = await TestDatabase.CreateAsync();
        Host = await StartAsync(HostSettings, services: ConfigureHost);
        AdminId = await CreateUserAsync(Host, AdminName, admin: true);
        UserId = await CreateUserAsync(Host, UserName);
    }

    [TestCleanup]
    public async Task CleanupAsync()
    {
        foreach (var host in _hosts)
        {
            await host.DisposeAsync();
        }

        await Db.DisposeAsync();
    }

    internal async Task<SmpTestHost> StartAsync(Dictionary<string, string?>? settings = null, TestDatabase? database = null, Action<IServiceCollection>? services = null)
    {
        var host = await SmpTestHost.StartAsync((database ?? Db).ConnectionString, settings, services);
        _hosts.Add(host);
        await host.Services.InitializeSmpAsync();
        return host;
    }

    internal static async Task<string> CreateUserAsync(SmpTestHost host, string name, bool admin = false, Action<SmpUser>? change = null)
    {
        await using var scope = host.Services.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<SmpUser>>();
        var user = new SmpUser { UserName = name, Email = name, CreationDateTime = DateTimeOffset.UtcNow };
        change?.Invoke(user);
        var result = await users.CreateAsync(user, Password);
        Assert.IsTrue(result.Succeeded, string.Join("; ", result.Errors.Select(e => e.Description)));
        if (admin)
        {
            Assert.IsTrue((await users.AddToRoleAsync(user, SmpRoles.Administrator)).Succeeded);
        }

        return user.Id;
    }

    internal static AuthenticationHeaderValue Basic(string name, string password = Password)
        => new("Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes(name + ":" + password)));

    internal static AuthenticationHeaderValue Bearer(string token) => new("Bearer", token);

    internal Task<HttpResponseMessage> SendAsync(HttpMethod method, string path, AuthenticationHeaderValue? auth, string? body = null, string contentType = "application/xml", SmpTestHost? host = null)
    {
        var request = new HttpRequestMessage(method, path);
        if (auth is not null)
        {
            request.Headers.Authorization = auth;
        }

        if (body is not null)
        {
            request.Content = new StringContent(body, Encoding.UTF8, contentType);
        }

        return (host ?? Host).Client.SendAsync(request);
    }

    internal Task<HttpResponseMessage> AsAdminAsync(HttpMethod method, string path, string? body = null, string contentType = "application/xml")
        => SendAsync(method, path, Basic(AdminName), body, contentType);

    internal Task<HttpResponseMessage> AsUserAsync(HttpMethod method, string path, string? body = null, string contentType = "application/xml")
        => SendAsync(method, path, Basic(UserName), body, contentType);

    internal static string Path(ParticipantIdentifier participant, DocumentTypeIdentifier? documentType = null, ProcessIdentifier? process = null)
        => "/" + SmpUrlCoder.EncodeIdentifier(participant)
            + (documentType is null ? string.Empty : "/services/" + SmpUrlCoder.EncodeIdentifier(documentType))
            + (process is null ? string.Empty : "/" + SmpUrlCoder.EncodeIdentifier(process));

    internal static string ServiceGroupXml(ParticipantIdentifier participant) => $"""
        <ServiceGroup xmlns="http://busdox.org/serviceMetadata/publishing/1.0/" xmlns:id="http://busdox.org/transport/identifiers/1.0/">
          <id:ParticipantIdentifier scheme="{participant.Scheme}">{participant.Value}</id:ParticipantIdentifier>
          <ServiceMetadataReferenceCollection/>
        </ServiceGroup>
        """;

    internal static string EndpointXml(string url = "https://ap.example.org/as4", string? certificate = null, string? activation = null, string? expiration = null) => $"""
        <Endpoint xmlns="http://busdox.org/serviceMetadata/publishing/1.0/" xmlns:wsa="http://www.w3.org/2005/08/addressing" transportProfile="peppol-transport-as4-v2_0">
          <wsa:EndpointReference><wsa:Address>{url}</wsa:Address></wsa:EndpointReference>
          <RequireBusinessLevelSignature>false</RequireBusinessLevelSignature>
          {(activation is null ? string.Empty : "<ServiceActivationDate>" + activation + "</ServiceActivationDate>")}
          {(expiration is null ? string.Empty : "<ServiceExpirationDate>" + expiration + "</ServiceExpirationDate>")}
          <Certificate>{certificate ?? Certificate}</Certificate>
          <ServiceDescription>Test endpoint</ServiceDescription>
          <TechnicalContactUrl>https://example.org/contact</TechnicalContactUrl>
        </Endpoint>
        """;

    internal static string ServiceMetadataXml(ParticipantIdentifier participant, DocumentTypeIdentifier documentType, params string[] endpoints)
    {
        var list = endpoints.Length == 0 ? [EndpointXml()] : endpoints;
        return $"""
            <ServiceMetadata xmlns="http://busdox.org/serviceMetadata/publishing/1.0/" xmlns:id="http://busdox.org/transport/identifiers/1.0/">
              <ServiceInformation>
                <id:ParticipantIdentifier scheme="{participant.Scheme}">{participant.Value}</id:ParticipantIdentifier>
                <id:DocumentIdentifier scheme="{documentType.Scheme}">{System.Security.SecurityElement.Escape(documentType.Value)}</id:DocumentIdentifier>
                <ProcessList>
                  <Process>
                    <id:ProcessIdentifier scheme="{Billing.Scheme}">{Billing.Value}</id:ProcessIdentifier>
                    <ServiceEndpointList>{string.Concat(list)}</ServiceEndpointList>
                  </Process>
                </ProcessList>
              </ServiceInformation>
            </ServiceMetadata>
            """;
    }

    internal static string RedirectXml(string href) => $"""
        <ServiceMetadata xmlns="http://busdox.org/serviceMetadata/publishing/1.0/">
          <Redirect href="{href}">
            <CertificateUID>CN=Other SMP</CertificateUID>
          </Redirect>
        </ServiceMetadata>
        """;

    /// <summary>Creates a service group with one endpoint through the API, as the owner.</summary>
    internal async Task CreateByApiAsync(ParticipantIdentifier participant, string owner = UserName, string url = "https://ap.example.org/as4")
    {
        var auth = Basic(owner);
        await AssertStatusAsync(System.Net.HttpStatusCode.OK, await SendAsync(HttpMethod.Put, Path(participant), auth, ServiceGroupXml(participant)));
        await AssertStatusAsync(
            System.Net.HttpStatusCode.OK,
            await SendAsync(HttpMethod.Put, Path(participant, Invoice), auth, ServiceMetadataXml(participant, Invoice, EndpointXml(url))));
    }

    internal static async Task AssertStatusAsync(System.Net.HttpStatusCode expected, HttpResponseMessage response)
    {
        if (response.StatusCode != expected)
        {
            Assert.Fail($"Expected {(int)expected}, got {(int)response.StatusCode}: {await response.Content.ReadAsStringAsync()}");
        }
    }

    internal async Task SetSettingsAsync(Func<SmpSettings, SmpSettings> change)
    {
        var settings = Host.Get<SettingsManager>();
        await settings.UpdateAsync(change(await settings.GetAsync()));
    }
}
