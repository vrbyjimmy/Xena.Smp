using System.Net;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xena.Smp.Data;
using Xena.Smp.Data.Managers;
using Xena.Smp.Exchange;
using Xena.Smp.Publishing;
using Xena.Smp.Server.Sml;

namespace Xena.Smp.Tests;

/// <summary><c>Smp:TimeZone</c>: the local times of the database and of requests.</summary>
[TestClass]
public sealed class TimeZoneTests : ManagementApiTestBase
{
    private static readonly SmpTimeZone Vienna = SmpTimeZone.Of("Europe/Vienna");

    [TestMethod]
    [DataRow("2026-01-15T08:30:00", "2026-01-15T08:30+01:00")]
    [DataRow("2026-07-15T08:30:00", "2026-07-15T08:30+02:00")]
    [DataRow("2026-10-25T02:30:00", "2026-10-25T02:30+01:00", DisplayName = "comes twice")]
    [DataRow("2026-03-29T02:30:00", "2026-03-29T03:30+02:00", DisplayName = "does not exist")]
    [DataRow("2026-07-15T08:30:00Z", "2026-07-15T10:30+02:00")]
    [DataRow("2026-07-15", "2026-07-15T00:00+02:00")]
    [DataRow("2026-07-15T08:30:00.123456789+05:00", "2026-07-15T05:30:00.123456800+02:00")]
    [DataRow("0001-01-01T00:00:00", "0001-01-01T01:00+01:00")]
    public void Texts_WithoutZone_AreLocalTimes(string text, string expected)
    {
        var time = SmpXmlReader.ParseDateTime(text, Vienna)!.Value;
        if (!text.StartsWith("0001", StringComparison.Ordinal))
        {
            Assert.AreEqual(expected, SmpExchangeXml.FormatDateTime(time));
        }

        Assert.AreEqual(time, SmpExchangeXml.ParseDateTime(SmpExchangeXml.FormatDateTime(time), SmpTimeZone.Utc));
    }

    [TestMethod]
    public void TimeZone_Unknown_IsRefused()
    {
        Assert.ThrowsExactly<InvalidOperationException>(() => SmpTimeZone.Of("Europe/Nowhere"));
        Assert.IsTrue(SmpTimeZone.Of(" ").IsUtc);
        Assert.IsTrue(SmpTimeZone.Of("Etc/UTC").IsUtc);
    }

    /// <summary>One process may hold SMPs of different zones: each has a model of its own.</summary>
    [TestMethod]
    public async Task Database_HasLocalTimes_ExceptForTheLastModification()
    {
        var vienna = await StartAsync(new() { ["Smp:TimeZone"] = "Europe/Vienna" });
        var time = new DateTimeOffset(2026, 7, 1, 10, 20, 30, TimeSpan.Zero);
        foreach (var (host, local) in new[] { (Host, "2026-07-01 10:20:30"), (vienna, "2026-07-01 12:20:30") })
        {
            await using var db = await host.Get<IDbContextFactory<SmpDbContext>>().CreateDbContextAsync();
            await db.SysMessages.ExecuteDeleteAsync();
            await db.ServiceGroups.ExecuteDeleteAsync();
            db.SysMessages.Add(new() { Message = "x", MessageType = "i", LastUpdate = time });
            db.ServiceGroups.Add(new() { ParticipantScheme = "a", ParticipantValue = "b", LastModified = time });
            await db.SaveChangesAsync();
            Assert.AreEqual(local, (await Db.QueryAsync("SELECT lastupdate::text FROM smp_sys_message")).Single());
            Assert.AreEqual("2026-07-01 10:20:30", (await Db.QueryAsync("SELECT lastmoddt::text FROM smp_service_group")).Single());
            Assert.AreEqual(1, await db.SysMessages.CountAsync(x => x.LastUpdate == time && x.LastUpdate > time.AddSeconds(-1)));
            Assert.AreEqual(time, (await db.SysMessages.AsNoTracking().SingleAsync()).LastUpdate);
        }
    }

    [TestMethod]
    public async Task JobsAndTokens_HaveLocalTimesInTheirTexts()
    {
        var vienna = await StartAsync(new() { ["Smp:TimeZone"] = "Europe/Vienna" });
        var jobs = vienna.Get<LongRunningJobManager>();
        var (start, end) = (new DateTimeOffset(2026, 7, 1, 10, 0, 0, TimeSpan.Zero), new DateTimeOffset(2026, 7, 1, 10, 5, 0, TimeSpan.Zero));
        await jobs.AddAsync(new SmpJobResult("j1", "test", "A test", start, end, true, "admin", LongRunningJobManager.ResultText, "done"));
        StringAssert.Contains((await Db.QueryAsync("SELECT job_data FROM smp_long_running_job")).Single(), "startdt=\"2026-07-01T12:00:00.000\"");
        Assert.AreEqual(end, (await jobs.GetAsync("j1"))!.End);
        Assert.AreEqual(end, (await jobs.GetPageAsync(new Paging.PagingSpec(0, 10))).Items.Single().End);

        var (token, secret) = await vienna.Get<ApiTokenManager>().CreateAsync(UserId, "x", new DateTimeOffset(2036, 7, 1, 10, 0, 0, TimeSpan.Zero));
        StringAssert.Contains((await Db.QueryAsync("SELECT accesstokens FROM smp_secusertoken")).Single(), "\"notafter\":\"2036-07-01T12:00:00\"");
        Assert.AreEqual(new DateTimeOffset(2036, 7, 1, 10, 0, 0, TimeSpan.Zero), token.ExpirationDateTime);
        Assert.AreEqual(HttpStatusCode.OK, (await SendAsync(HttpMethod.Get, "/servicegroupids/all", Bearer(secret), host: vienna)).StatusCode);
    }

    [TestMethod]
    public async Task MigrationDate_OfACertificate_IsADayOfTheZone()
    {
        // half past midnight in Vienna (or later): the day after that in UTC is today there
        var now = new DateTimeOffset(DateTime.UtcNow.Date, TimeSpan.Zero).AddHours(23.5);
        var vienna = await StartAsync(new() { ["Smp:TimeZone"] = "Europe/Vienna" }, services: s => s.AddSingleton<TimeProvider>(new TestClock { Now = now }));
        var day = DateOnly.FromDateTime(now.UtcDateTime).AddDays(1);
        var registration = vienna.Get<SmlPublisherRegistration>();
        StringAssert.Contains(registration.ReadNewCertificate(TestKeys.Rsa.ExportCertificatePem(), day, out _)?.Message, "must be in the future");
        Assert.IsNull(registration.ReadNewCertificate(TestKeys.Rsa.ExportCertificatePem(), day.AddDays(1), out var certificate));
        certificate!.Dispose();
    }

    [TestMethod]
    public async Task Days_OfRequests_AreDaysOfTheZone()
    {
        var vienna = await StartAsync(new() { ["Smp:TimeZone"] = "Europe/Vienna" });
        await AssertStatusAsync(HttpStatusCode.OK, await SendAsync(HttpMethod.Put, Path(Participant), Basic(UserName), ServiceGroupXml(Participant), host: vienna));
        var xml = ServiceMetadataXml(Participant, Invoice, EndpointXml(activation: "2026-07-01T00:30:00"));
        await AssertStatusAsync(HttpStatusCode.OK, await SendAsync(HttpMethod.Put, Path(Participant, Invoice), Basic(UserName), xml, host: vienna));
        StringAssert.Contains(await vienna.Client.GetStringAsync(Path(Participant, Invoice)), ">2026-07-01T00:30:00+02:00<");
        Assert.AreEqual("2026-07-01 00:30:00", (await Db.QueryAsync("SELECT serviceactivationdate::text FROM smp_endpoint")).Single());
    }
}
