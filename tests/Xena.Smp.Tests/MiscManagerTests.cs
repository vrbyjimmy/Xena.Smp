using Microsoft.EntityFrameworkCore;
using Xena.Smp.Data;
using Xena.Smp.Data.Entities;
using Xena.Smp.Data.Managers;
using Xena.Smp.Domain;
using Xena.Smp.Identifiers;
using Xena.Smp.Paging;

namespace Xena.Smp.Tests;

[TestClass]
public sealed class MiscManagerTests : DatabaseTestBase
{
    private RedirectManager Redirects => Db.Get<RedirectManager>();

    private BusinessCardManager Cards => Db.Get<BusinessCardManager>();

    private ParticipantMigrationManager Migrations => Db.Get<ParticipantMigrationManager>();

    internal static SmpBusinessCard Card(ParticipantIdentifier participant, params string[] names)
        => new(participant, names.Select(name =>
        {
            var entity = new SmpBusinessCardEntity { CountryCode = "CZ" };
            entity.Names.Add(new SmpBusinessCardName(name, null));
            return entity;
        }));

    [TestMethod]
    public async Task Redirect_CreateChangeDelete()
    {
        await Assert.ThrowsExactlyAsync<SmpNotFoundException>(() => Redirects.CreateOrUpdateAsync(new SmpRedirect(P1, Invoice, "http://a", null, null, null)));
        await ServiceGroups.CreateAsync(Owner, P1);
        Assert.IsTrue(await Redirects.CreateOrUpdateAsync(new SmpRedirect(P1, Invoice, "http://a", "CN=a", "cert", "<x/>")));
        Db.Clock.Advance();
        Assert.IsFalse(await Redirects.CreateOrUpdateAsync(new SmpRedirect(P1, Invoice, "http://b", "CN=b", null, null)));
        Assert.AreEqual(Db.Clock.Now, await GetLastModifiedAsync(P1));

        var read = (await Redirects.GetAsync(P1, Invoice))!;
        Assert.AreEqual("http://b", read.TargetHref);
        Assert.AreEqual("CN=b", read.SubjectUniqueIdentifier);
        Assert.IsNull(read.Certificate);
        Assert.IsTrue(read.Extensions.IsEmpty);
        Assert.AreEqual(1, (await Redirects.GetPageAsync(new PagingSpec(0, 10), "http://B")).TotalCount);
        Assert.AreEqual(0, (await Redirects.GetPageAsync(new PagingSpec(0, 10), "http://a")).TotalCount);

        Assert.AreEqual(1, await Redirects.DeleteAllOfServiceGroupAsync(P1));
        Assert.IsFalse(await Redirects.DeleteAsync(P1, Invoice));
        Assert.AreEqual(0, await Redirects.GetCountAsync());
    }

    [TestMethod]
    public async Task BusinessCard_RoundTripsInTheFormOfPhossSmp()
    {
        await ServiceGroups.CreateAsync(Owner, P1);
        var card = Card(P1, "Firm");
        var entity = card.Entities[0];
        entity.GeographicalInformation = "Praha";
        entity.AdditionalInformation = "Info";
        entity.RegistrationDate = new DateOnly(2020, 2, 29);
        entity.Identifiers.Add(new SmpBusinessCardIdentifier("i1", "VAT", "CZ1"));
        entity.WebsiteUris.Add("https://example.org");
        entity.Contacts.Add(new SmpBusinessCardContact("c1", "support", "Žofie", null, "a@example.org"));
        var second = new SmpBusinessCardEntity { CountryCode = "SK" };
        second.Names.Add(new SmpBusinessCardName("Firma", "sk"));
        second.Names.Add(new SmpBusinessCardName("Company", "en"));
        card.Entities.Add(second);
        Assert.IsTrue(await Cards.CreateOrUpdateAsync(card));

        await using (var db = await Db.OpenAsync())
        {
            var row = await db.BusinessEntities.SingleAsync(x => x.CountryCode == "CZ");
            Assert.AreEqual("Firm", row.Name);
            Assert.IsNull(row.Names);
            Assert.AreEqual("""[{"id":"i1","scheme":"VAT","value":"CZ1"}]""", row.Identifiers);
            Assert.AreEqual("""["https://example.org"]""", row.WebsiteUris);
            Assert.AreEqual("""[{"id":"c1","type":"support","name":"Žofie","email":"a@example.org"}]""", row.Contacts);
        }

        var read = (await Cards.GetAsync(P1))!;
        Assert.HasCount(2, read.Entities);
        var e = read.Entities.Single(x => x.CountryCode == "CZ");
        Assert.AreEqual(entity.Id, e.Id);
        CollectionAssert.AreEqual(entity.Names, e.Names);
        CollectionAssert.AreEqual(entity.Identifiers, e.Identifiers);
        CollectionAssert.AreEqual(entity.WebsiteUris, e.WebsiteUris);
        CollectionAssert.AreEqual(entity.Contacts, e.Contacts);
        Assert.AreEqual(entity.RegistrationDate, e.RegistrationDate);
        Assert.AreEqual("Praha", e.GeographicalInformation);
        Assert.AreEqual("Info", e.AdditionalInformation);
        CollectionAssert.AreEqual(second.Names, read.Entities.Single(x => x.CountryCode == "SK").Names);
    }

    [TestMethod]
    public async Task BusinessCard_ReplaceSearchDelete()
    {
        await Assert.ThrowsExactlyAsync<SmpNotFoundException>(() => Cards.CreateOrUpdateAsync(Card(P1, "Firm")));
        await ServiceGroups.CreateAsync(Owner, P1);
        await ServiceGroups.CreateAsync(Owner, P2);
        await Assert.ThrowsExactlyAsync<SmpBadRequestException>(() => Cards.CreateOrUpdateAsync(new SmpBusinessCard(P1, [])));
        await Cards.CreateOrUpdateAsync(Card(P1, "Old"));
        Assert.IsFalse(await Cards.CreateOrUpdateAsync(Card(P1, "Alpha", "Beta"), syncToDirectory: false));
        await Cards.CreateOrUpdateAsync(Card(P2, "Gamma"));

        Assert.AreEqual(2, await Cards.GetCountAsync());
        var found = await Cards.GetPageAsync(new PagingSpec(0, 10), "beta");
        Assert.AreEqual(1, found.TotalCount);
        Assert.HasCount(2, found.Items[0].Entities);
        CollectionAssert.AreEqual(new[] { P2.UriEncoded }, (await Cards.GetPageAsync(new PagingSpec(0, 1, null, true))).Items.Select(x => x.Id).ToArray());

        Assert.IsTrue(await Cards.DeleteAsync(P1));
        Assert.IsFalse(await Cards.DeleteAsync(P1));
        Assert.IsFalse(await Cards.ContainsAsync(P1));
        CollectionAssert.AreEqual(new[] { P2.UriEncoded }, (await Cards.GetAllIdsAsync()).ToArray());
        Assert.Contains($"card-saved {P1} False", Db.Listener.Calls);
    }

    [TestMethod]
    public async Task TransportProfile_CreateChangeDelete()
    {
        var profiles = Db.Get<TransportProfileManager>();
        await profiles.CreateAsync("own", "Own");
        await Assert.ThrowsExactlyAsync<SmpConflictException>(() => profiles.CreateAsync("own", "Again"));
        Assert.IsTrue(await profiles.UpdateAsync("own", "New", true));
        Assert.AreEqual(new SmpTransportProfile("own", "New", true), await profiles.GetAsync("own"));
        Assert.IsTrue(await profiles.DeleteAsync("own"));
        Assert.IsFalse(await profiles.UpdateAsync("own", "New", true));

        await ServiceGroups.CreateAsync(Owner, P1);
        await ServiceInformation.MergeAsync(Info(P1, Invoice, Direct("http://1", "a")));
        await Assert.ThrowsExactlyAsync<SmpConflictException>(() => profiles.DeleteAsync(As4));
        Assert.HasCount(SmpDatabaseInitializer.PredefinedTransportProfiles.Count, await profiles.GetAllAsync());
    }

    [TestMethod]
    public async Task SmlInfo_SelectedInTheSettings_CanNotBeDeleted()
    {
        var smls = Db.Get<SmlInfoManager>();
        var settings = Db.Get<SettingsManager>();
        var sml = await smls.CreateAsync(new SmlInfo(string.Empty, "Own", "zone.", "http://sml", "/smp", "/participant", false));
        Assert.IsTrue(await smls.UpdateAsync(sml with { DisplayName = "Own SML" }));
        Assert.AreEqual(sml with { DisplayName = "Own SML" }, await smls.GetAsync(sml.Id));
        await settings.UpdateAsync(await settings.GetAsync() with { SmlInfoId = sml.Id });
        await Assert.ThrowsExactlyAsync<SmpConflictException>(() => smls.DeleteAsync(sml.Id));
        await settings.UpdateAsync(await settings.GetAsync() with { SmlInfoId = null });
        Assert.IsTrue(await smls.DeleteAsync(sml.Id));
    }

    [TestMethod]
    public async Task Settings_DefaultsUntilSaved()
    {
        var settings = Db.Get<SettingsManager>();
        Assert.AreEqual(new SmpSettings(), await settings.GetAsync());
        var changed = new SmpSettings { SmlEnabled = true, DirectoryIntegrationEnabled = false, DirectoryHostName = SmpSettings.DirectoryHostNameTest, SmlInfoId = "peppoltest" };
        Assert.IsTrue(await settings.UpdateAsync(changed));
        Assert.IsFalse(await settings.UpdateAsync(changed));
        Assert.AreEqual(changed, await settings.GetAsync());
    }

    [TestMethod]
    public async Task ParticipantMigration_StatesAndPages()
    {
        await ServiceGroups.CreateAsync(Owner, P1);
        var outbound = await Migrations.CreateOutboundAsync(P1, "key1");
        Assert.AreEqual(ParticipantMigrationState.InProgress, outbound.State);
        Assert.AreEqual(outbound, await Migrations.GetAsync(outbound.Id));
        Assert.IsTrue(await Migrations.ContainsOutboundInProgressAsync(P1));
        Assert.IsFalse(await Migrations.ContainsInboundAsync(P1));
        Assert.AreEqual(0, (await ServiceGroups.GetPageAsync(new PagingSpec(0, 10), null, SmpServiceGroupFilter.NoBlockingMigration)).TotalCount);

        Assert.IsTrue(await Migrations.SetStateAsync(outbound.Id, ParticipantMigrationState.Cancelled));
        Assert.IsFalse(await Migrations.ContainsOutboundInProgressAsync(P1));
        Assert.AreEqual(1, (await ServiceGroups.GetPageAsync(new PagingSpec(0, 10), null, SmpServiceGroupFilter.NoBlockingMigration)).TotalCount);

        Assert.AreEqual(ParticipantMigrationState.Migrated, (await Migrations.CreateInboundAsync(P2, "key2")).State);
        var page = await Migrations.GetPageAsync(ParticipantMigrationDirection.Inbound, null, new PagingSpec(0, 10), "KEY");
        Assert.AreEqual(P2, page.Items.Single().ParticipantId);
        Assert.IsTrue(await Migrations.DeleteAsync(outbound.Id));
        Assert.IsFalse(await Migrations.SetStateAsync(outbound.Id, ParticipantMigrationState.Migrated));
    }

    [TestMethod]
    public async Task ApiToken_GoesWithItsUser()
    {
        await using var db = await Db.OpenAsync();
        var user = new SmpUser { UserName = "a", CreationDateTime = Db.Clock.Now };
        user.ApiTokens.Add(new ApiTokenRow { Id = "t", TokenHash = "h", CreationDateTime = Db.Clock.Now });
        db.Users.Add(user);
        await db.SaveChangesAsync();
        await db.Users.ExecuteDeleteAsync();
        Assert.AreEqual(0, await db.ApiTokens.CountAsync());
    }

    [TestMethod]
    public async Task BusinessCard_KeepsTheOrderOfItsEntities_AndTheLastModificationOfTheMetadata()
    {
        await ServiceGroups.CreateAsync(Owner, P1);
        var created = Db.Clock.Now;
        Db.Clock.Advance();
        var names = Enumerable.Range(0, 20).Select(i => "n" + i).ToArray();
        await Cards.CreateOrUpdateAsync(Card(P1, names));
        CollectionAssert.AreEqual(names, (await Cards.GetAsync(P1))!.Entities.Select(e => e.Names[0].Name).ToArray());
        await Cards.DeleteAsync(P1);
        Assert.AreEqual(created, await GetLastModifiedAsync(P1));
    }
}
