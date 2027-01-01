using Microsoft.EntityFrameworkCore;
using Xena.Smp.Domain;
using Xena.Smp.Paging;

namespace Xena.Smp.Tests;

[TestClass]
public sealed class ServiceInformationManagerTests : DatabaseTestBase
{
    [TestMethod]
    public async Task Merge_ThenGet_ReturnsAll()
    {
        await ServiceGroups.CreateAsync(Owner, P1);
        var endpoint = Direct("https://ap.example.org/as4", "MIIC");
        endpoint.RequireBusinessLevelSignature = true;
        endpoint.MinimumAuthenticationLevel = "2";
        endpoint.ServiceActivation = new DateTimeOffset(2026, 1, 1, 1, 0, 0, TimeSpan.FromHours(2));
        endpoint.ServiceExpiration = new DateTimeOffset(2030, 1, 1, 0, 0, 0, TimeSpan.Zero);
        endpoint.ServiceDescription = "Description";
        endpoint.TechnicalContactUrl = "mailto:ap@example.org";
        endpoint.TechnicalInformationUrl = "https://example.org";
        endpoint.Extensions.SetExtensionAsString("<e/>");
        Db.Clock.Advance();

        Assert.IsTrue(await ServiceInformation.MergeAsync(new SmpServiceInformation(P1, Invoice, [new SmpProcess(Billing, [endpoint], "<p/>")], "<s/>")));

        var read = (await ServiceInformation.GetAsync(P1, Invoice))!;
        Assert.AreEqual("<s />", read.Extensions.FirstExtensionXml);
        var process = read.Processes.Single();
        Assert.AreEqual(Billing, process.ProcessId);
        Assert.AreEqual("<p />", process.Extensions.FirstExtensionXml);
        var e = process.Endpoints.Single();
        Assert.AreEqual(endpoint.Id, e.Id);
        Assert.AreEqual(As4, e.TransportProfile);
        Assert.AreEqual("https://ap.example.org/as4", e.EndpointReference);
        Assert.AreEqual("MIIC", e.Certificate);
        Assert.IsTrue(e.RequireBusinessLevelSignature);
        Assert.AreEqual("2", e.MinimumAuthenticationLevel);
        Assert.AreEqual(endpoint.ServiceActivation, e.ServiceActivation);
        Assert.AreEqual(endpoint.ServiceExpiration, e.ServiceExpiration);
        Assert.AreEqual("Description", e.ServiceDescription);
        Assert.AreEqual("mailto:ap@example.org", e.TechnicalContactUrl);
        Assert.AreEqual("https://example.org", e.TechnicalInformationUrl);
        Assert.AreEqual("<e />", e.Extensions.FirstExtensionXml);
        Assert.AreEqual(Db.Clock.Now, await GetLastModifiedAsync(P1));
    }

    [TestMethod]
    public async Task Merge_Existing_ReplacesItCompletely()
    {
        await ServiceGroups.CreateAsync(Owner, P1);
        await ServiceInformation.MergeAsync(Info(P1, Invoice, Direct("http://1", "a"), Direct("http://2", "b")));
        await ServiceInformation.MergeAsync(Info(P1, CreditNote, Direct("http://1", "a")));
        Assert.IsFalse(await ServiceInformation.MergeAsync(Info(P1, Invoice, Direct("http://3", "c"))));

        Assert.AreEqual("http://3", (await GetEndpointAsync(P1, Invoice)).EndpointReference);
        Assert.AreEqual(2, await ServiceInformation.GetEndpointCountAsync());
        CollectionAssert.AreEqual(new[] { CreditNote, Invoice }, (await ServiceInformation.GetDocumentTypesOfServiceGroupAsync(P1)).ToArray());
    }

    [TestMethod]
    public async Task Merge_WithoutServiceGroupOrAccessPoint_IsRefusedAndKeepsTheOldOne()
    {
        await Assert.ThrowsExactlyAsync<SmpNotFoundException>(() => ServiceInformation.MergeAsync(Info(P1, Invoice, Direct("http://1", "a"))));

        await ServiceGroups.CreateAsync(Owner, P1);
        await ServiceInformation.MergeAsync(Info(P1, Invoice, Direct("http://1", "a")));
        await Assert.ThrowsExactlyAsync<SmpNotFoundException>(
            () => ServiceInformation.MergeAsync(Info(P1, Invoice, Using(new SmpAccessPoint("missing", "x", "http://x", "x")))));
        Assert.AreEqual("http://1", (await GetEndpointAsync(P1, Invoice)).EndpointReference);
    }

    [TestMethod]
    public async Task Merge_ManyAtOnce_KeepsOne()
    {
        await ServiceGroups.CreateAsync(Owner, P1);
        await Task.WhenAll(Enumerable.Range(0, 8).Select(i => ServiceInformation.MergeAsync(Info(P1, Invoice, Direct("http://" + i, "a")))));
        Assert.AreEqual(1, await ServiceInformation.GetCountAsync());
        Assert.AreEqual(1, await ServiceInformation.GetEndpointCountAsync());
    }

    [TestMethod]
    public async Task Delete_TouchesOnlyWhenSomethingWasDeleted()
    {
        await ServiceGroups.CreateAsync(Owner, P1);
        await ServiceInformation.MergeAsync(Info(P1, Invoice, Direct("http://1", "a")));
        await ServiceInformation.MergeAsync(Info(P1, CreditNote, Direct("http://1", "a")));
        var saved = Db.Clock.Now;
        Db.Clock.Advance();
        Assert.IsFalse(await ServiceInformation.DeleteAsync(P1, Invoice with { Value = "other" }));
        Assert.IsFalse(await ServiceInformation.DeleteProcessAsync(P1, Invoice, Billing with { Value = "other" }));
        Assert.AreEqual(saved, await GetLastModifiedAsync(P1));

        Assert.IsTrue(await ServiceInformation.DeleteProcessAsync(P1, Invoice, Billing));
        Assert.IsNull(await ServiceInformation.GetAsync(P1, Invoice), "without endpoints it is as good as none");
        CollectionAssert.AreEqual(new[] { CreditNote }, (await ServiceInformation.GetDocumentTypesOfServiceGroupAsync(P1)).ToArray());
        Assert.AreEqual(Db.Clock.Now, await GetLastModifiedAsync(P1));

        Assert.IsTrue(await ServiceInformation.DeleteAsync(P1, Invoice));
        Assert.AreEqual(1, await ServiceInformation.DeleteAllOfServiceGroupAsync(P1));
        var deleted = Db.Clock.Now;
        Db.Clock.Advance();
        Assert.AreEqual(0, await ServiceInformation.DeleteAllOfServiceGroupAsync(P1));
        Assert.AreEqual(deleted, await GetLastModifiedAsync(P1));
    }

    [TestMethod]
    public async Task GetPage_FindsByDocumentTypeAndParticipant()
    {
        foreach (var participant in new[] { P1, P2 })
        {
            await ServiceGroups.CreateAsync(Owner, participant);
            await ServiceInformation.MergeAsync(Info(participant, Invoice, Direct("http://1", "a")));
            await ServiceInformation.MergeAsync(Info(participant, CreditNote, Direct("http://1", "a")));
        }

        Assert.AreEqual(2, (await ServiceInformation.GetPageAsync(new PagingSpec(0, 10), "CREDITNOTE")).TotalCount);
        var page = await ServiceInformation.GetPageAsync(new PagingSpec(1, 2));
        Assert.AreEqual(4, page.TotalCount);
        CollectionAssert.AreEqual(new[] { P1, P2 }, page.Items.Select(x => x.ParticipantId).ToArray());
        Assert.AreEqual(1, page.Items[0].TotalEndpointCount);
    }

    [TestMethod]
    public async Task UpdateValidity_ChangesOnlyTheChosenDates()
    {
        await ServiceGroups.CreateAsync(Owner, P1);
        var endpoint = Direct("http://1", "a");
        endpoint.ServiceActivation = Db.Clock.Now;
        endpoint.ServiceExpiration = Db.Clock.Now.AddYears(1);
        await ServiceInformation.MergeAsync(Info(P1, Invoice, endpoint));
        await ServiceInformation.MergeAsync(Info(P1, CreditNote, Direct("http://1", "a")));

        Assert.AreEqual(1, await ServiceInformation.UpdateAllEndpointValidityAsync(Invoice, null, false, null, true, null));
        var read = await GetEndpointAsync(P1, Invoice);
        Assert.AreEqual(Db.Clock.Now, read.ServiceActivation);
        Assert.IsNull(read.ServiceExpiration);
        Assert.IsNull((await GetEndpointAsync(P1, CreditNote)).ServiceActivation);
        await Assert.ThrowsExactlyAsync<ArgumentException>(() => ServiceInformation.UpdateAllEndpointValidityAsync(Invoice, null, false, null, false, null));
    }

    [TestMethod]
    public async Task UpdateTechnicalContact_InOneServiceGroup()
    {
        foreach (var participant in new[] { P1, P2 })
        {
            await ServiceGroups.CreateAsync(Owner, participant);
            var endpoint = Direct("http://1", "a");
            endpoint.TechnicalContactUrl = "mailto:old";
            await ServiceInformation.MergeAsync(Info(participant, Invoice, endpoint));
        }

        Assert.AreEqual(1, await ServiceInformation.UpdateAllEndpointTechnicalContactUrlsAsync(P2, "mailto:old", "mailto:new"));
        var usage = await ServiceInformation.GetEndpointTechnicalContactUrlUsageAsync();
        CollectionAssert.AreEqual(new[] { P1.UriEncoded }, usage["mailto:old"].ServiceGroupIds.ToArray());
        CollectionAssert.AreEqual(new[] { P2.UriEncoded }, usage["mailto:new"].ServiceGroupIds.ToArray());
    }

    [TestMethod]
    public async Task ChangesAtOnce_NeitherDeadlockNorTearReads()
    {
        await ServiceGroups.CreateAsync(Owner, P1);
        var accessPoint = await AccessPoints.CreateAsync("Main", "http://a", "MIIC");
        var redirects = Db.Get<Data.Managers.RedirectManager>();
        const int rounds = 40;
        await Task.WhenAll(
            RepeatAsync(_ => ServiceInformation.MergeAsync(Info(P1, Invoice, Using(accessPoint)))),
            RepeatAsync(_ => ServiceInformation.DeleteAsync(P1, Invoice)),
            RepeatAsync(_ => ServiceInformation.DeleteProcessAsync(P1, Invoice, Billing)),
            RepeatAsync(_ => redirects.CreateOrUpdateAsync(new SmpRedirect(P1, CreditNote, "http://r", null, null, null))),
            RepeatAsync(_ => redirects.DeleteAsync(P1, CreditNote)),
            RepeatAsync(i => AccessPoints.UpdateAsync(accessPoint.Id, "Main", i % 2 == 0 ? "http://a" : "http://b", "MIIC")),
            RepeatAsync(_ => ServiceInformation.UpdateAllEndpointUrlsAsync(null, "http://b", "http://a")),
            RepeatAsync(i => ServiceGroups.UpdateAsync(P1, "owner" + (i % 3), null, null)),
            RepeatAsync(i => ServiceGroups.UpdateAsync(P1, "owner" + (i % 2), null, null)),
            RepeatAsync(async _ =>
            {
                if (await ServiceInformation.GetAsync(P1, Invoice) is { } read)
                {
                    Assert.AreEqual(1, read.TotalEndpointCount);
                }
            }));

        async Task RepeatAsync(Func<int, Task> action)
        {
            for (var i = 0; i < rounds; i++)
            {
                await action(i);
            }
        }
    }

    [TestMethod]
    public async Task BulkChange_WaitsForAnEndpointBeingSaved_AndTouchesItsServiceGroup()
    {
        await ServiceGroups.CreateAsync(Owner, P1);
        var services = Db.Get<Data.Managers.SmpManagerServices>();
        await using var db = await Db.OpenAsync();
        await using var transaction = await db.Database.BeginTransactionAsync();
        await services.LockForSavingEndpointsAsync(db, default);
        await services.TouchServiceGroupAsync(db, P1, default);
        db.ServiceMetadata.Add(new Data.Entities.ServiceMetadataRow
        {
            ParticipantScheme = P1.Scheme,
            ParticipantValue = P1.Value,
            DocumentTypeScheme = Invoice.Scheme,
            DocumentTypeValue = Invoice.Value,
            Processes = [new() { ProcessScheme = Billing.Scheme, ProcessValue = Billing.Value, Endpoints = [new() { Id = "e", EndpointReference = "http://old", TransportProfile = As4 }] }],
        });
        await db.SaveChangesAsync();
        Db.Clock.Advance();

        // one of owners too: it locks the same rows
        var ownerChange = ServiceGroups.ChangeOwnerAsync("nobody", "other", null);
        var change = ServiceInformation.UpdateAllEndpointUrlsAsync(null, "http://old", "http://new");
        await Task.Delay(300);
        Assert.IsFalse(change.IsCompleted);
        Assert.IsFalse(ownerChange.IsCompleted);
        await transaction.CommitAsync();
        Assert.AreEqual(0, await ownerChange);

        Assert.AreEqual(1, await change);
        Assert.AreEqual(Db.Clock.Now, await GetLastModifiedAsync(P1));
    }

    [TestMethod]
    public async Task Merge_TooLongUrl_IsABadRequest()
    {
        await ServiceGroups.CreateAsync(Owner, P1);
        await Assert.ThrowsExactlyAsync<SmpBadRequestException>(() => ServiceInformation.MergeAsync(Info(P1, Invoice, Direct("http://" + new string('a', 250), "a"))));
    }
}
