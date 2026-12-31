using Xena.Smp.Data.Managers;
using Xena.Smp.Domain;
using Xena.Smp.Identifiers;

namespace Xena.Smp.Tests;

/// <summary>A test on an empty, initialized database.</summary>
public abstract class DatabaseTestBase
{
    protected static readonly ParticipantIdentifier P1 = new("iso6523-actorid-upis", "9915:test1");
    protected static readonly ParticipantIdentifier P2 = new("iso6523-actorid-upis", "9915:test2");
    protected static readonly DocumentTypeIdentifier Invoice = new("busdox-docid-qns", "urn:invoice::Invoice##billing::2.1");
    protected static readonly DocumentTypeIdentifier CreditNote = new("busdox-docid-qns", "urn:creditnote::CreditNote##billing::2.1");
    protected static readonly ProcessIdentifier Billing = new("cenbii-procid-ubl", "urn:billing:3.0");
    protected const string As4 = "peppol-transport-as4-v2_0";
    protected const string Owner = "admin";

    private protected TestDatabase Db { get; private set; } = null!;

    private protected ServiceGroupManager ServiceGroups => Db.Get<ServiceGroupManager>();

    private protected ServiceInformationManager ServiceInformation => Db.Get<ServiceInformationManager>();

    private protected AccessPointManager AccessPoints => Db.Get<AccessPointManager>();

    [TestInitialize]
    public async Task CreateDatabaseAsync() => Db = await TestDatabase.CreateAsync();

    [TestCleanup]
    public async Task DropDatabaseAsync() => await Db.DisposeAsync();

    private protected static SmpServiceInformation Info(ParticipantIdentifier participant, DocumentTypeIdentifier documentType, params SmpEndpoint[] endpoints)
        => new(participant, documentType, [new SmpProcess(Billing, endpoints)]);

    private protected static SmpEndpoint Direct(string? url, string? certificate) => new(SmpEndpoint.CreateUniqueId(), As4, url, certificate);

    private protected static SmpEndpoint Using(SmpAccessPoint accessPoint) => new(SmpEndpoint.CreateUniqueId(), As4, accessPoint);

    private protected async Task<SmpEndpoint> GetEndpointAsync(ParticipantIdentifier participant, DocumentTypeIdentifier documentType)
        => (await ServiceInformation.GetAsync(participant, documentType))!.AllEndpoints.Single();

    private protected async Task<DateTimeOffset?> GetLastModifiedAsync(ParticipantIdentifier participant)
        => (await ServiceGroups.GetAsync(participant))!.LastModified;
}
