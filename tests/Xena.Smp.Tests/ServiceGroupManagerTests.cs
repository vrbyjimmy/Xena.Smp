using Microsoft.EntityFrameworkCore;
using Xena.Smp.Data.Entities;
using Xena.Smp.Data.Managers;
using Xena.Smp.Domain;
using Xena.Smp.Paging;

namespace Xena.Smp.Tests;

[TestClass]
public sealed class ServiceGroupManagerTests : DatabaseTestBase
{
    [TestMethod]
    public async Task Create_ThenGet_ReturnsAll()
    {
        var properties = new SgCustomPropertyList([SgCustomProperty.CreatePublic("a", "1"), SgCustomProperty.CreatePrivate("b", "ž \"2\"")]);
        await ServiceGroups.CreateAsync(Owner, P1, "<a xmlns=\"urn:x\">text</a>", properties);

        var read = (await ServiceGroups.GetAsync(P1))!;
        Assert.AreEqual(P1, read.ParticipantId);
        Assert.AreEqual(Owner, read.OwnerId);
        Assert.AreEqual("<a xmlns=\"urn:x\">text</a>", read.Extensions.FirstExtensionXml);
        Assert.AreEqual(properties, read.CustomProperties);
        Assert.AreEqual(Db.Clock.Now, read.LastModified);
        Assert.IsNull(await ServiceGroups.GetAsync(P2));
        CollectionAssert.AreEqual(new[] { $"sg-created {P1} False" }, Db.Listener.Calls);
        Assert.IsEmpty(Db.Hook.Calls);
    }

    [TestMethod]
    public async Task Create_Existing_IsRefusedWithoutCallingTheSml()
    {
        await ServiceGroups.CreateAsync(Owner, P1);
        await Assert.ThrowsExactlyAsync<SmpConflictException>(() => ServiceGroups.CreateAsync("other", P1, createInSml: true));
        Assert.IsEmpty(Db.Hook.Calls);
        Assert.AreEqual(Owner, (await ServiceGroups.GetAsync(P1))!.OwnerId);
    }

    [TestMethod]
    public async Task Create_SmlRefuses_CreatesNothing()
    {
        Db.Hook.Fail = true;
        await Assert.ThrowsExactlyAsync<SmpSmlException>(() => ServiceGroups.CreateAsync(Owner, P1, createInSml: true));
        Assert.IsFalse(await ServiceGroups.ContainsAsync(P1));
        CollectionAssert.AreEqual(new[] { $"create {P1}" }, Db.Hook.Calls);
        Assert.IsEmpty(Db.Listener.Calls);
    }

    [TestMethod]
    public async Task Create_DatabaseFailsAfterTheSml_UndoesTheRegistration()
    {
        // another instance creates the service group while the SML answers
        Db.Hook.DuringCall = async () =>
        {
            await using var db = await Db.OpenAsync();
            db.ServiceGroups.Add(new ServiceGroupRow { ParticipantScheme = P1.Scheme, ParticipantValue = P1.Value });
            await db.SaveChangesAsync();
        };
        await Assert.ThrowsExactlyAsync<SmpConflictException>(() => ServiceGroups.CreateAsync(Owner, P1, createInSml: true));
        CollectionAssert.AreEqual(new[] { $"create {P1}", $"undo-create {P1}" }, Db.Hook.Calls);
    }

    [TestMethod]
    public async Task Update_ChangesOwnerAndTouches_OnlyWhenSomethingChanged()
    {
        await ServiceGroups.CreateAsync(Owner, P1);
        var created = Db.Clock.Now;
        Db.Clock.Advance();
        Assert.IsFalse(await ServiceGroups.UpdateAsync(P1, Owner, null, null));
        Assert.AreEqual(created, await GetLastModifiedAsync(P1));

        Assert.IsTrue(await ServiceGroups.UpdateAsync(P1, "other", "<a/>", new SgCustomPropertyList([SgCustomProperty.CreatePublic("a", "1")])));
        var read = (await ServiceGroups.GetAsync(P1))!;
        Assert.AreEqual("other", read.OwnerId);
        Assert.AreEqual("1", read.CustomProperties!.GetValue("a"));
        Assert.AreEqual(Db.Clock.Now, read.LastModified);
        Assert.AreEqual(0, await ServiceGroups.GetCountOfOwnerAsync(Owner));
        Assert.AreEqual(1, await ServiceGroups.GetCountOfOwnerAsync("other"));
        await Assert.ThrowsExactlyAsync<SmpNotFoundException>(() => ServiceGroups.UpdateAsync(P2, Owner, null, null));
    }

    [TestMethod]
    public async Task Delete_TakesEverythingOfTheServiceGroup_AndOnlyThat()
    {
        foreach (var participant in new[] { P1, P2 })
        {
            await ServiceGroups.CreateAsync(Owner, participant);
            await ServiceInformation.MergeAsync(Info(participant, Invoice, Direct("http://ap", "cert")));
            await Db.Get<RedirectManager>().CreateOrUpdateAsync(new SmpRedirect(participant, CreditNote, "http://other", null, null, null));
            await Db.Get<BusinessCardManager>().CreateOrUpdateAsync(MiscManagerTests.Card(participant, "Firm"));
            await Db.Get<ParticipantMigrationManager>().CreateOutboundAsync(participant, "key");
        }

        Db.Listener.Calls.Clear();
        await ServiceGroups.DeleteAsync(P1, deleteInSml: true);

        await using var db = await Db.OpenAsync();
        Assert.AreEqual(1, await db.ServiceGroups.CountAsync());
        Assert.AreEqual(1, await db.Ownerships.CountAsync());
        Assert.AreEqual(1, await db.ServiceMetadata.CountAsync());
        Assert.AreEqual(1, await db.Processes.CountAsync());
        Assert.AreEqual(1, await db.Endpoints.CountAsync());
        Assert.AreEqual(1, await db.Redirects.CountAsync());
        Assert.AreEqual(1, await db.BusinessEntities.CountAsync());
        Assert.AreEqual(1, await db.ParticipantMigrations.CountAsync());
        CollectionAssert.AreEqual(new[] { $"delete {P1}" }, Db.Hook.Calls);
        CollectionAssert.AreEqual(new[] { $"card-deleted {P1} True", $"sg-deleted {P1} True" }, Db.Listener.Calls);
        await Assert.ThrowsExactlyAsync<SmpNotFoundException>(() => ServiceGroups.DeleteAsync(P1));
    }

    [TestMethod]
    public async Task Delete_SmlRefuses_KeepsTheServiceGroup()
    {
        await ServiceGroups.CreateAsync(Owner, P1);
        Db.Hook.Fail = true;
        await Assert.ThrowsExactlyAsync<SmpSmlException>(() => ServiceGroups.DeleteAsync(P1, deleteInSml: true));
        Assert.IsTrue(await ServiceGroups.ContainsAsync(P1));
    }

    [TestMethod]
    public async Task GetPage_SortsPagesAndSearchesLiterally()
    {
        foreach (var value in new[] { "9915:c", "9915:a_1", "9915:ab1", "9915:B" })
        {
            await ServiceGroups.CreateAsync(Owner, P1 with { Value = value });
        }

        var page = await ServiceGroups.GetPageAsync(new PagingSpec(1, 2, ServiceGroupManager.ColumnParticipantId, Descending: true));
        Assert.AreEqual(4, page.TotalCount);
        Assert.HasCount(2, page.Items);

        var found = await ServiceGroups.GetPageAsync(new PagingSpec(0, 10), "A_1");
        Assert.AreEqual("9915:a_1", found.Items.Single().ParticipantId.Value);
        Assert.AreEqual(1, found.TotalCount);
    }

    [TestMethod]
    public async Task Audit_HasTheFormatOfPhossSmp()
    {
        await ServiceGroups.CreateAsync(Owner, P1);
        await Assert.ThrowsExactlyAsync<SmpNotFoundException>(() => ServiceGroups.DeleteAsync(P2));
        CollectionAssert.AreEqual(
            new[]
            {
                $$"""create {"smpservicegroup":["{{P1}}","admin",null,false]}""",
                $$"""!delete {"smpservicegroup":["{{P2}}","no-such-id"]}""",
            },
            await Db.GetAuditAsync());
    }

    [TestMethod]
    public async Task CallToTheSml_IsNotCancelledHalfway()
    {
        using var cancellation = new CancellationTokenSource();
        Db.Hook.DuringCall = cancellation.CancelAsync;
        await ServiceGroups.CreateAsync(Owner, P1, createInSml: true, cancellationToken: cancellation.Token);
        Assert.IsTrue(await ServiceGroups.ContainsAsync(P1));

        using var second = new CancellationTokenSource();
        Db.Hook.DuringCall = second.CancelAsync;
        await ServiceGroups.DeleteAsync(P1, deleteInSml: true, second.Token);
        Assert.IsFalse(await ServiceGroups.ContainsAsync(P1));
        CollectionAssert.AreEqual(new[] { $"create {P1}", $"delete {P1}" }, Db.Hook.Calls);
    }

    [TestMethod]
    public async Task Create_UndoFailsToo_KeepsTheFirstErrorAndTheAudit()
    {
        Db.Hook.DuringCall = () => ServiceGroups.CreateAsync("other", P1);
        Db.Hook.UndoFailure = new HttpRequestException("no connection");
        await Assert.ThrowsExactlyAsync<SmpConflictException>(() => ServiceGroups.CreateAsync(Owner, P1, createInSml: true));
        Assert.StartsWith("!create", (await Db.GetAuditAsync())[^1]);
    }
}
