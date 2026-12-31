using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xena.Smp.Data;
using Xena.Smp.Data.Managers;
using Xena.Smp.Domain;
using Xena.Smp.Paging;

namespace Xena.Smp.Tests;

[TestClass]
public sealed class AccessPointManagerTests : DatabaseTestBase
{
    private const string Pem = "-----BEGIN CERTIFICATE-----\nMI\nIC\n-----END CERTIFICATE-----";

    [TestMethod]
    public async Task Endpoint_TakesTheDataOfItsAccessPoint_AndKeepsNoneItself()
    {
        var accessPoint = await AccessPoints.CreateAsync("Main", "http://ap", "MIIC");
        await ServiceGroups.CreateAsync(Owner, P1);
        await ServiceInformation.MergeAsync(Info(P1, Invoice, Using(accessPoint)));

        await using (var db = await Db.OpenAsync())
        {
            var row = await db.Endpoints.SingleAsync();
            Assert.AreEqual(accessPoint.Id, row.AccessPointId);
            Assert.IsNull(row.EndpointReference);
            Assert.IsNull(row.Certificate);
        }

        Db.Clock.Advance();
        Assert.IsTrue(await AccessPoints.UpdateAsync(accessPoint.Id, "Main", "http://new", "NEW"));
        var read = await GetEndpointAsync(P1, Invoice);
        Assert.AreEqual("http://new", read.EndpointReference);
        Assert.AreEqual("NEW", read.Certificate);
        Assert.AreEqual("Main", read.AccessPoint!.Name);
        Assert.AreEqual(Db.Clock.Now, await GetLastModifiedAsync(P1), "the metadata of the service group changed");
        Assert.Contains("endpoints-changed", Db.Listener.Calls);
    }

    [TestMethod]
    public async Task Update_OfTheNameOnly_DoesNotTouchServiceGroups()
    {
        var accessPoint = await AccessPoints.CreateAsync("Main", "http://ap", "MIIC");
        await ServiceGroups.CreateAsync(Owner, P1);
        await ServiceInformation.MergeAsync(Info(P1, Invoice, Using(accessPoint)));
        var saved = Db.Clock.Now;
        Db.Clock.Advance();
        Assert.IsTrue(await AccessPoints.UpdateAsync(accessPoint.Id, "MAIN", "http://ap", "MIIC"));
        Assert.IsFalse(await AccessPoints.UpdateAsync(accessPoint.Id, "MAIN", "http://ap", "MIIC"));
        Assert.AreEqual(saved, await GetLastModifiedAsync(P1));
        await Assert.ThrowsExactlyAsync<SmpNotFoundException>(() => AccessPoints.UpdateAsync("missing", "x", null, null));
    }

    [TestMethod]
    public async Task Name_IsUniqueIgnoringCase_AlsoAtOnce()
    {
        var first = await AccessPoints.CreateAsync("Main", null, null);
        await Assert.ThrowsExactlyAsync<SmpConflictException>(() => AccessPoints.CreateAsync("MAIN", null, null));
        var second = await AccessPoints.CreateAsync("Second", null, null);
        await Assert.ThrowsExactlyAsync<SmpConflictException>(() => AccessPoints.UpdateAsync(second.Id, "main", null, null));
        Assert.AreEqual(first.Id, (await AccessPoints.GetByNameAsync(" mAIN "))!.Id);

        var results = await Task.WhenAll(new[] { "same", "Same", "SAME", "sAME" }.Select(async name =>
        {
            try
            {
                await AccessPoints.CreateAsync(name, null, null);
                return true;
            }
            catch (SmpConflictException)
            {
                return false;
            }
        }));
        Assert.AreEqual(1, results.Count(x => x));
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("-main")]
    [DataRow("my ap")]
    [DataRow("a/b")]
    [DataRow("main\n")]
    public async Task Name_Invalid_IsRefused(string name)
        => await Assert.ThrowsExactlyAsync<SmpBadRequestException>(() => AccessPoints.CreateAsync(name, null, null));

    [TestMethod]
    public async Task Endpoint_OfAMissingAccessPoint_IsRefused()
    {
        await ServiceGroups.CreateAsync(Owner, P1);
        var accessPoint = new SmpAccessPoint("missing", "x", "https://ap.example.org", "cert");
        await Assert.ThrowsExactlyAsync<SmpNotFoundException>(() => ServiceInformation.MergeAsync(Info(P1, Invoice, Using(accessPoint))));
        Assert.IsNull(await ServiceInformation.GetAsync(P1, Invoice));
    }

    [TestMethod]
    public async Task Delete_WhileEndpointsStartUsingIt_LeavesNoneWithoutIt()
    {
        await ServiceGroups.CreateAsync(Owner, P1);
        for (var i = 0; i < 5; i++)
        {
            var accessPoint = await AccessPoints.CreateAsync("ap" + i, "https://ap.example.org", "cert");
            var save = Task.Run(() => ServiceInformation.MergeAsync(Info(P1, Invoice, Using(accessPoint))));
            var delete = Task.Run(() => AccessPoints.DeleteAsync(accessPoint.Id));
            await Task.WhenAll(save.ContinueWith(_ => { }, TaskScheduler.Default), delete.ContinueWith(_ => { }, TaskScheduler.Default));
            Assert.AreNotEqual(save.IsCompletedSuccessfully, delete.IsCompletedSuccessfully, "exactly one of them succeeds");
        }

        Assert.AreEqual("0", (await Db.QueryAsync("SELECT count(*) FROM smp_endpoint e WHERE accesspointid IS NOT NULL AND NOT EXISTS (SELECT FROM smp_access_point a WHERE a.id = e.accesspointid)")).Single());
    }

    [TestMethod]
    public async Task Delete_InUse_IsRefused()
    {
        var accessPoint = await AccessPoints.CreateAsync("Main", "http://ap", "MIIC");
        await ServiceGroups.CreateAsync(Owner, P1);
        await ServiceInformation.MergeAsync(Info(P1, Invoice, Using(accessPoint)));
        Assert.AreEqual(1, await ServiceInformation.GetEndpointCountUsingAccessPointAsync(accessPoint.Id));
        await Assert.ThrowsExactlyAsync<SmpConflictException>(() => AccessPoints.DeleteAsync(accessPoint.Id));

        await ServiceInformation.DeleteAsync(P1, Invoice);
        Assert.IsTrue(await AccessPoints.DeleteAsync(accessPoint.Id));
        Assert.IsFalse(await AccessPoints.DeleteAsync(accessPoint.Id));
    }

    [TestMethod]
    public async Task UpdateUrls_ChangesAccessPoints_OnlyForAllServiceGroups()
    {
        var used = await AccessPoints.CreateAsync("Used", "http://old", "MIIC");
        var unused = await AccessPoints.CreateAsync("Unused", "http://old", "MIIC");
        await ServiceGroups.CreateAsync(Owner, P1);
        await ServiceGroups.CreateAsync(Owner, P2);
        await ServiceInformation.MergeAsync(Info(P1, Invoice, Using(used)));
        await ServiceInformation.MergeAsync(Info(P1, CreditNote, Direct("http://old", "MIIC")));
        await ServiceInformation.MergeAsync(Info(P2, Invoice, Direct("http://old", "MIIC")));

        Assert.AreEqual(1, await ServiceInformation.UpdateAllEndpointUrlsAsync(P1, "http://old", "http://one"));
        Assert.AreEqual("http://old", (await AccessPoints.GetAsync(used.Id))!.EndpointReference);
        Assert.AreEqual("http://one", (await GetEndpointAsync(P1, CreditNote)).EndpointReference);
        Assert.AreEqual("http://old", (await GetEndpointAsync(P2, Invoice)).EndpointReference);

        Db.Clock.Advance();
        Assert.AreEqual(2, await ServiceInformation.UpdateAllEndpointUrlsAsync(null, "http://old", "http://all"));
        Assert.AreEqual("http://all", (await GetEndpointAsync(P1, Invoice)).EndpointReference);
        Assert.AreEqual("http://all", (await GetEndpointAsync(P2, Invoice)).EndpointReference);
        Assert.AreEqual("http://old", (await AccessPoints.GetAsync(unused.Id))!.EndpointReference);
        Assert.AreEqual(Db.Clock.Now, await GetLastModifiedAsync(P1));
        Assert.AreEqual(Db.Clock.Now, await GetLastModifiedAsync(P2));
        Assert.AreEqual(2, (await ServiceInformation.GetEndpointUrlUsageAsync())["http://all"].EndpointCount);
    }

    [TestMethod]
    public async Task UpdateCertificates_ComparesWithoutPemAndChangesAccessPoints()
    {
        var accessPoint = await AccessPoints.CreateAsync("Main", "http://ap", Pem);
        await ServiceGroups.CreateAsync(Owner, P1);
        await ServiceInformation.MergeAsync(Info(P1, Invoice, Using(accessPoint)));
        await ServiceInformation.MergeAsync(Info(P1, CreditNote, Direct("http://1", "MIIC")));
        Assert.AreEqual(2, (await ServiceInformation.GetEndpointCertificateUsageAsync())["MIIC"].EndpointCount);

        Assert.AreEqual(2, await ServiceInformation.UpdateAllEndpointCertificatesAsync("MI IC", "NEW"));
        Assert.AreEqual("NEW", (await GetEndpointAsync(P1, Invoice)).Certificate);
        Assert.AreEqual("NEW", (await GetEndpointAsync(P1, CreditNote)).Certificate);
    }

    [TestMethod]
    public async Task UseAccessPoint_TakesMatchingEndpoints()
    {
        var accessPoint = await AccessPoints.CreateAsync("Main", "http://ap", Pem);
        await ServiceGroups.CreateAsync(Owner, P1);
        await ServiceGroups.CreateAsync(Owner, P2);
        await ServiceInformation.MergeAsync(Info(P1, Invoice, Direct("http://ap", "MIIC")));
        await ServiceInformation.MergeAsync(Info(P1, CreditNote, Direct("http://ap", "OTHER")));
        await ServiceInformation.MergeAsync(Info(P2, Invoice, Direct("http://other", "MIIC")));

        Assert.AreEqual(1, await ServiceInformation.UseAccessPointForMatchingEndpointsAsync(accessPoint.Id));
        Assert.AreEqual(accessPoint.Id, (await GetEndpointAsync(P1, Invoice)).AccessPointId);
        Assert.IsNull((await GetEndpointAsync(P1, CreditNote)).AccessPointId);
        Assert.IsNull((await GetEndpointAsync(P2, Invoice)).AccessPointId);

        Assert.AreEqual(1, await ServiceInformation.UseAccessPointForMatchingEndpointsAsync(accessPoint.Id, requireSameUrl: false));
        Assert.AreEqual("http://ap", (await GetEndpointAsync(P2, Invoice)).EndpointReference);
    }

    [TestMethod]
    public async Task GetPage_SearchesNameAndUrl()
    {
        await AccessPoints.CreateAsync("beta", "http://one", null);
        await AccessPoints.CreateAsync("Alpha", "http://two", null);
        CollectionAssert.AreEqual(new[] { "Alpha", "beta" }, (await AccessPoints.GetAllAsync()).Select(x => x.Name).ToArray());
        Assert.AreEqual("beta", (await AccessPoints.GetPageAsync(new PagingSpec(0, 10), "ONE")).Items.Single().Name);
    }

    [TestMethod]
    public async Task Create_Refused_WritesItsAuditWithoutHoldingItsConnection()
    {
        // one connection only: a second one while the first is held would wait until the timeout
        await using var services = new ServiceCollection().AddSmpData(Db.ConnectionString + ";Maximum Pool Size=1;Timeout=2").BuildServiceProvider();
        var accessPoints = services.GetRequiredService<AccessPointManager>();
        var other = await accessPoints.CreateAsync("Other", null, null);
        await accessPoints.CreateAsync("Main", null, null);
        await Assert.ThrowsExactlyAsync<SmpConflictException>(() => accessPoints.CreateAsync("MAIN", null, null));
        await Assert.ThrowsExactlyAsync<SmpConflictException>(() => accessPoints.UpdateAsync(other.Id, "main", null, null));
        await Assert.ThrowsExactlyAsync<SmpNotFoundException>(() => accessPoints.UpdateAsync("missing", "x", null, null));
        Assert.AreEqual(3, (await Db.GetAuditAsync()).Count(a => a.StartsWith('!')));
    }
}
