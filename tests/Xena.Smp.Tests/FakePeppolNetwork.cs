using System.Collections.Concurrent;
using System.Net;
using System.Text;
using System.Xml.Linq;
using Xena.Smp.Domain;
using Xena.Smp.Server.Sml;
using Xena.Smp.Sml;

namespace Xena.Smp.Tests;

/// <summary>
/// An SML and a Peppol Directory in memory, in place of the network. It takes the messages as the real ones do: by the
/// SOAP action and the element names of the WSDL.
/// </summary>
internal sealed class FakePeppolNetwork : HttpMessageHandler
{
    public const string SmpId = "TEST-SMP-1";
    public const string DirectoryUrl = "https://directory.test";

    public static readonly SmlInfo Sml = new("fakesml", "Fake SML", "participant.sml.test.", "https://sml.test/edelivery-sml", "/manageservicemetadata", "/manageparticipantidentifier", true);

    private static readonly XNamespace Soap = "http://schemas.xmlsoap.org/soap/envelope/";
    private static readonly XNamespace Lrs = "http://busdox.org/serviceMetadata/locator/1.0/";
    private static readonly XNamespace Ids = "http://busdox.org/transport/identifiers/1.0/";

    private readonly Lock _lock = new();

    /// <summary>False: every call fails, as without a network.</summary>
    public bool IsReachable { get; set; } = true;

    /// <summary>Participant (scheme::value) to the SMP that has it.</summary>
    public Dictionary<string, string> Participants { get; } = [];

    public Dictionary<string, (string? Logical, string? Physical)> Publishers { get; } = [];

    /// <summary>The prepared migrations: participant to key.</summary>
    public Dictionary<string, string> MigrationKeys { get; } = [];

    /// <summary>The SOAP operations and Directory calls, in their order.</summary>
    public List<string> Calls { get; } = [];

    /// <summary>The participants the Directory knows.</summary>
    public HashSet<string> Directory { get; } = [];

    public int PageSize { get; set; } = 2;

    /// <summary>Answers a call with a fault or another response instead.</summary>
    public Func<string, HttpResponseMessage?>? Intercept { get; set; }

    /// <summary>Runs before a call is answered.</summary>
    public Func<string, Task>? Before { get; set; }

    public IReadOnlyList<string> CallsSnapshot
    {
        get
        {
            lock (_lock)
            {
                return [.. Calls];
            }
        }
    }

    public static HttpResponseMessage Fault(string name, string message) => Respond(
        HttpStatusCode.InternalServerError,
        new XElement(
            Soap + "Fault",
            new XElement("faultcode", "soapenv:Server"),
            new XElement("faultstring", "fault string"),
            new XElement("detail", new XElement(Lrs + name, new XElement(Lrs + "FaultMessage", message)))));

    /// <summary>The next call is done, but its answer never arrives.</summary>
    public bool LoseNextAnswer { get; set; }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        if (!IsReachable)
        {
            throw new HttpRequestException("There is no network in the tests");
        }

        var body = request.Content is null ? string.Empty : await request.Content.ReadAsStringAsync(cancellationToken);
        var isSml = request.RequestUri!.Host == "sml.test";
        Assert.IsTrue(isSml || request.RequestUri.Host == "directory.test", "Unexpected host " + request.RequestUri);
        var call = isSml ? request.RequestUri.AbsolutePath["/edelivery-sml/".Length..] + " " + request.Headers.GetValues("SOAPAction").Single().Trim('"').Split(':')[^1] : request.Method + " " + request.RequestUri.AbsolutePath;
        if (Before is not null)
        {
            await Before(call);
        }

        lock (_lock)
        {
            Calls.Add(call);
            var answer = Intercept?.Invoke(call) ?? (isSml ? AnswerSml(request, body) : AnswerDirectory(request, body));
            if (LoseNextAnswer)
            {
                LoseNextAnswer = false;
                throw new HttpRequestException("The connection was closed");
            }

            return answer;
        }
    }

    private HttpResponseMessage AnswerDirectory(HttpRequestMessage request, string body)
    {
        const string Path = "/indexer/1.0/";
        if (request.Method == HttpMethod.Put && request.RequestUri!.AbsolutePath == Path)
        {
            Directory.Add(body);
            return new HttpResponseMessage(HttpStatusCode.NoContent);
        }

        if (request.Method == HttpMethod.Delete)
        {
            return new HttpResponseMessage(Directory.Remove(Uri.UnescapeDataString(request.RequestUri!.AbsolutePath[Path.Length..])) ? HttpStatusCode.NoContent : HttpStatusCode.NotFound);
        }

        return new HttpResponseMessage(HttpStatusCode.MethodNotAllowed);
    }

    private HttpResponseMessage AnswerSml(HttpRequestMessage request, string body)
    {
        Assert.AreEqual(HttpMethod.Post, request.Method);
        Assert.AreEqual("text/xml", request.Content!.Headers.ContentType!.MediaType);
        var action = request.Headers.GetValues("SOAPAction").Single();
        var element = XDocument.Parse(body).Root!.Element(Soap + "Body")!.Elements().Single();
        var smpId = element.Name == Lrs + "ServiceMetadataPublisherID" ? element.Value : element.Element(Lrs + "ServiceMetadataPublisherID")?.Value;
        var ids = element.Elements(Ids + "ParticipantIdentifier").Select(e => e.Attribute("scheme")?.Value + "::" + e.Value).ToList();
        const string Participant = "\"http://busdox.org/serviceMetadata/ManageBusinessIdentifierService/1.0/         :";
        const string Publisher = "\"http://busdox.org/serviceMetadata/ManageServiceMetadataService/1.0/:";
        switch (request.RequestUri!.AbsolutePath, action, element.Name.LocalName)
        {
            case ("/edelivery-sml/manageparticipantidentifier", Participant + "createIn\"", "CreateParticipantIdentifier"):
            case ("/edelivery-sml/manageparticipantidentifier", Participant + "createListIn\"", "CreateList"):
                if (ids.Find(Participants.ContainsKey) is { } used)
                {
                    return Fault("BadRequestFault", $"The participant identifier '{used}' does already exist for the scheme");
                }

                ids.ForEach(id => Participants[id] = smpId!);
                return Respond(HttpStatusCode.OK, null);
            case ("/edelivery-sml/manageparticipantidentifier", Participant + "deleteIn\"", "DeleteParticipantIdentifier"):
            case ("/edelivery-sml/manageparticipantidentifier", Participant + "deleteListIn\"", "DeleteList"):
                if (ids.Find(id => Participants.GetValueOrDefault(id) != smpId) is { } unknown)
                {
                    return Fault("NotFoundFault", $"The participant identifier '{unknown}' does not exist");
                }

                ids.ForEach(id => Participants.Remove(id));
                return Respond(HttpStatusCode.OK, null);
            case ("/edelivery-sml/manageparticipantidentifier", Participant + "listIn\"", "PageRequest"):
                var page = int.Parse(element.Element(Lrs + "NextPageIdentifier")?.Value ?? "0", System.Globalization.CultureInfo.InvariantCulture);
                var mine = Participants.Where(p => p.Value == smpId).Select(p => p.Key).Order(StringComparer.Ordinal).ToList();
                return Respond(HttpStatusCode.OK, new XElement(
                    Lrs + "ParticipantIdentifierPage",
                    mine.Skip(page * PageSize).Take(PageSize).Select(id => new XElement(Ids + "ParticipantIdentifier", new XAttribute("scheme", id.Split("::")[0]), id.Split("::", 2)[1])),
                    new XElement(Lrs + "ServiceMetadataPublisherID", smpId),
                    mine.Count > (page + 1) * PageSize ? new XElement(Lrs + "NextPageIdentifier", page + 1) : null));
            case ("/edelivery-sml/manageparticipantidentifier", Participant + "prepareMigrateIn\"", "PrepareMigrationRecord"):
                if (Participants.GetValueOrDefault(ids.Single()) != smpId)
                {
                    return Fault("NotFoundFault", "The participant is not registered by this SMP");
                }

                var newKey = element.Element(Lrs + "MigrationKey")!.Value;
                if (newKey.Length == 0)
                {
                    MigrationKeys.Remove(ids.Single());
                }
                else
                {
                    MigrationKeys[ids.Single()] = newKey;
                }

                return Respond(HttpStatusCode.OK, null);
            case ("/edelivery-sml/manageparticipantidentifier", Participant + "migrateIn\"", "CompleteMigrationRecord"):
                if (MigrationKeys.GetValueOrDefault(ids.Single()) != element.Element(Lrs + "MigrationKey")!.Value)
                {
                    return Fault("NotFoundFault", "There is no such migration");
                }

                MigrationKeys.Remove(ids.Single());
                Participants[ids.Single()] = smpId!;
                return Respond(HttpStatusCode.OK, null);
            case ("/edelivery-sml/manageservicemetadata", Publisher + "createIn\"", "CreateServiceMetadataPublisherService"):
            case ("/edelivery-sml/manageservicemetadata", Publisher + "updateIn\"", "UpdateServiceMetadataPublisherService"):
                var endpoint = element.Element(Lrs + "PublisherEndpoint")!;
                Publishers[smpId!] = (endpoint.Element(Lrs + "LogicalAddress")?.Value, endpoint.Element(Lrs + "PhysicalAddress")?.Value);
                return Respond(HttpStatusCode.OK, null);
            case ("/edelivery-sml/manageservicemetadata", Publisher + "readIn\"", "ReadServiceMetadataPublisherService"):
                Assert.IsNotNull(element.Element(Lrs + "PublisherEndpoint")?.Element(Lrs + "LogicalAddress"));
                return Publishers.TryGetValue(smpId!, out var publisher)
                    ? Respond(HttpStatusCode.OK, new XElement(
                        Lrs + "ServiceMetadataPublisherService",
                        new XElement(Lrs + "PublisherEndpoint", new XElement(Lrs + "LogicalAddress", publisher.Logical), new XElement(Lrs + "PhysicalAddress", publisher.Physical)),
                        new XElement(Lrs + "ServiceMetadataPublisherID", smpId)))
                    : Fault("NotFoundFault", "Unknown SMP");
            case ("/edelivery-sml/manageservicemetadata", Publisher + "deleteIn\"", "ServiceMetadataPublisherID"):
                Publishers.Remove(smpId!);
                foreach (var id in Participants.Where(p => p.Value == smpId).Select(p => p.Key).ToList())
                {
                    Participants.Remove(id);
                }

                return Respond(HttpStatusCode.OK, null);
            case ("/edelivery-sml/bdmslservice", "\"ec:services:wsdl:BDMSL:1.0:prepareChangeCertificateIn\"", "PrepareChangeCertificate"):
                CertificateChange = element;
                return Respond(HttpStatusCode.OK, null);
            default:
                return Fault("BadRequestFault", $"Unknown call {request.RequestUri.AbsolutePath} {action} {element.Name}");
        }
    }

    /// <summary>The last announced certificate.</summary>
    public XElement? CertificateChange { get; private set; }

    private static HttpResponseMessage Respond(HttpStatusCode status, XElement? content) => new(status)
    {
        Content = new StringContent(new XElement(Soap + "Envelope", new XElement(Soap + "Body", content)).ToString(), Encoding.UTF8, "text/xml"),
    };
}

/// <summary>A DNS in memory.</summary>
internal sealed class FakeNaptrResolver : INaptrResolver
{
    public ConcurrentDictionary<string, NaptrRecord[]> Records { get; } = new();

    public HashSet<string> Failing { get; } = [];

    public Task<IReadOnlyList<NaptrRecord>> ResolveAsync(string name, CancellationToken cancellationToken)
        => Failing.Contains(name) ? throw new IOException("SERVFAIL") : Task.FromResult<IReadOnlyList<NaptrRecord>>(Records.GetValueOrDefault(name) ?? []);
}
