using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Xena.Smp.Data;
using Xena.Smp.Server;

namespace Xena.Smp.Tests;

/// <summary>Taking over databases that phoss-SMP made.</summary>
[TestClass]
public sealed class TakeoverTests
{
    // everything of the current schema, with the data of the tables that a takeover may touch
    private const string Structure = """
        SELECT c.relkind::text || ' ' || c.relname || '.' || coalesce(a.attname, '') || ' ' || coalesce(format_type(a.atttypid, a.atttypmod), '') || coalesce(a.attnotnull::text, '')
        FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace LEFT JOIN pg_attribute a ON a.attrelid = c.oid AND NOT a.attisdropped AND a.attnum > 0
        WHERE n.nspname IN ('smp', 'public') ORDER BY 1
        """;

    [TestMethod]
    [DataRow(PhossDatabase.Release, 39)]
    [DataRow(PhossDatabase.Release, 41)]
    [DataRow(PhossDatabase.Release, 42)]
    [DataRow(PhossDatabase.AccessPoints, 39)]
    [DataRow(PhossDatabase.AccessPoints, 42)]
    public async Task Database_OfPhossSmp_IsTakenOverOnce(string source, int version)
    {
        await using var database = await PhossDatabase.CreateAsync(source, version);
        await using var fresh = await TestDatabase.CreateAsync();
        var initializer = database.Get<SmpDatabaseInitializer>();
        await Task.WhenAll(Enumerable.Range(0, 3).Select(_ => initializer.InitializeAsync()));

        foreach (var query in new[] { SchemaTests.Columns, SchemaTests.KeysAndForeignKeys, SchemaTests.Indexes })
        {
            var expected = await fresh.QueryAsync(query);
            var actual = (await database.QueryAsync(query)).Where(x => !x.StartsWith("flyway_", StringComparison.Ordinal)).ToList();
            CollectionAssert.AreEquivalent(expected, actual);
        }

        await using var db = await database.OpenAsync();
        Assert.IsFalse((await db.Database.GetPendingMigrationsAsync()).Any());
        Assert.AreEqual(3, await db.ServiceGroups.CountAsync());
        Assert.AreEqual(source == PhossDatabase.AccessPoints ? 1 : 0, await db.AccessPoints.CountAsync());

        // it had none, so none was deleted: they do not come (back)
        Assert.AreEqual(0, await db.TransportProfiles.CountAsync());
        Assert.AreEqual(0, await db.SmlInfos.CountAsync());
        Assert.AreEqual(1, await db.SysMigrations.CountAsync(x => x.MigrationId == SmpDatabaseInitializer.PredefinedDataMigrationId));
    }

    [TestMethod]
    [DataRow("UPDATE flyway_schema_history SET version = '37.' || installed_rank WHERE version::int > 37", "V38 is the oldest")]
    [DataRow("UPDATE flyway_schema_history SET success = false WHERE version = '39'", "V39 of the database by phoss-SMP failed")]
    [DataRow("DROP TABLE flyway_schema_history", "no table 'flyway_schema_history'")]
    [DataRow("ALTER TABLE smp_endpoint DROP COLUMN extension", "missing: smp_endpoint.extension text")]
    [DataRow("ALTER TABLE smp_bce ADD COLUMN mine integer NOT NULL DEFAULT 1", "unknown: smp_bce.mine integer NOT NULL DEFAULT 1")]
    [DataRow("ALTER TABLE smp_settings ALTER COLUMN value TYPE varchar(400)", "missing: smp_settings.value character varying(500)")]
    [DataRow("DROP INDEX ix_smp_bce_pid", "missing: smp_bce INDEX btree (pid)")]
    [DataRow("ALTER TABLE smp_process DROP CONSTRAINT fk_smp_process_documentidentifierscheme", "missing: smp_process FOREIGN KEY")]
    [DataRow("ALTER TABLE smp_sys_message ADD COLUMN mykey serial PRIMARY KEY", "missing: smp_sys_message.id integer NOT NULL DEFAULT nextval")]
    [DataRow("DROP TABLE smp_pmigration", "missing: smp_pmigration.pid")]
    [DataRow("DROP TABLE smp_sectotp", "smp_sectotp")]
    public async Task Database_ThatDiffers_IsRefusedAndUnchanged(string change, string message)
    {
        await using var database = await PhossDatabase.CreateAsync(PhossDatabase.Release);
        await database.ExecuteOnServerAsync(change, here: true);
        var before = await database.QueryAsync(Structure);

        var ex = await Assert.ThrowsExactlyAsync<SmpDatabaseTakeoverException>(() => database.Get<SmpDatabaseInitializer>().InitializeAsync());

        StringAssert.Contains(ex.Message, message);
        CollectionAssert.AreEqual(before, await database.QueryAsync(Structure));
    }

    [TestMethod]
    public async Task Database_WithMoreIndexesAndTables_IsTakenOver()
    {
        await using var database = await PhossDatabase.CreateAsync(PhossDatabase.Release);
        await database.ExecuteOnServerAsync("CREATE INDEX mine ON smp_bce (country); CREATE TABLE other (id int)", here: true);
        await database.Get<SmpDatabaseInitializer>().InitializeAsync();
        await using var db = await database.OpenAsync();
        Assert.AreEqual(3, await db.ServiceGroups.CountAsync());
    }

    [TestMethod]
    public async Task Database_InASchemaWithAnyName_IsTakenOver()
    {
        await using var database = await PhossDatabase.CreateAsync(PhossDatabase.Release, useSchema: false);
        await database.ExecuteOnServerAsync("ALTER SCHEMA smp RENAME TO \"My SMP\"", here: true);
        await database.ExecuteOnServerAsync($"ALTER DATABASE {database.Name} SET search_path = \"My SMP\"");
        await database.Get<SmpDatabaseInitializer>().InitializeAsync();
        await using var db = await database.OpenAsync();
        Assert.AreEqual(3, await db.ServiceGroups.CountAsync());
        Assert.AreEqual(0, await db.AccessPoints.CountAsync());
    }

    [TestMethod]
    public async Task Database_InAnotherSchema_IsNotLeftAsideForAnEmptyOne()
    {
        await using var database = await PhossDatabase.CreateAsync(PhossDatabase.Release, useSchema: false);
        var before = await database.QueryAsync(Structure);
        var ex = await Assert.ThrowsExactlyAsync<SmpDatabaseTakeoverException>(() => database.Get<SmpDatabaseInitializer>().InitializeAsync());
        StringAssert.Contains(ex.Message, $"ALTER DATABASE \"{database.Name}\" SET search_path = \"smp\"");
        CollectionAssert.AreEqual(before, await database.QueryAsync(Structure));
    }

    [TestMethod]
    [DataRow(PhossDatabase.Release)]
    [DataRow(PhossDatabase.AccessPoints)]
    public async Task Users_OfPhossSmp_LogInAsBefore(string source)
    {
        await using var database = await PhossDatabase.CreateAsync(source);
        await using var host = await StartAsync(database, source);

        var admin = new AdminApiClient(host.Client);
        Assert.IsFalse((bool)(await admin.LoginAsync(PhossDatabase.AdminName, PhossDatabase.AdminPassword))["twoFactorRequired"]!);
        var users = (await admin.GetAsync("/api/users"))["items"]!.AsArray().Select(u => (string)u!["userName"]!).ToList();
        CollectionAssert.AreEquivalent(new[] { PhossDatabase.AdminName, PhossDatabase.TwoFactorName, PhossDatabase.TokenUserName }, users);

        // the two-factor login: a code of the app, and a recovery code, which works once
        foreach (var code in new[] { AdminApiClient.Code(PhossDatabase.TwoFactorSecret(source)), PhossDatabase.RecoveryCode(source) })
        {
            var browser = new AdminApiClient(host.Client);
            Assert.IsTrue((bool)(await browser.LoginAsync(PhossDatabase.TwoFactorName, PhossDatabase.TwoFactorPassword))["twoFactorRequired"]!);
            await browser.CallAsync(HttpMethod.Post, "/api/session/two-factor", new { code });
        }

        var again = new AdminApiClient(host.Client);
        await again.LoginAsync(PhossDatabase.TwoFactorName, PhossDatabase.TwoFactorPassword);
        await again.RefusedAsync(HttpStatusCode.Unauthorized, "InvalidCode", HttpMethod.Post, "/api/session/two-factor", new { code = PhossDatabase.RecoveryCode(source) });

        // the REST API: Basic authentication and the API token, each only for the own service groups
        var basic = new AuthenticationHeaderValue("Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes($"{PhossDatabase.TokenUserName}:{PhossDatabase.TokenUserPassword}")));
        foreach (var login in new[] { basic, new AuthenticationHeaderValue("Bearer", PhossDatabase.Token) })
        {
            Assert.AreEqual(HttpStatusCode.NoContent, await ChangeRegionAsync(host, login, "takeover-c", put: true));
            Assert.AreEqual(HttpStatusCode.NoContent, await ChangeRegionAsync(host, login, "takeover-c", put: false));
            Assert.AreEqual(HttpStatusCode.Forbidden, await ChangeRegionAsync(host, login, "takeover-a", put: false));
        }
    }

    /// <summary>The administration reads what phoss-SMP wrote: audit trail, settings, tokens, system message…</summary>
    [TestMethod]
    [DataRow(PhossDatabase.Release)]
    [DataRow(PhossDatabase.AccessPoints)]
    public async Task Administration_ShowsTheDataOfPhossSmp(string source)
    {
        await using var database = await PhossDatabase.CreateAsync(source);
        await using var host = await StartAsync(database, source);
        var admin = new AdminApiClient(host.Client);
        await admin.LoginAsync(PhossDatabase.AdminName, PhossDatabase.AdminPassword);
        foreach (var path in new[] { "access-points", "api-tokens", "business-cards", "endpoints", "jobs", "migrations?direction=inbound", "overview", "owners", "redirects", "roles", "settings", "smls", "transport-profiles", "user-groups" })
        {
            await admin.GetAsync("/api/" + path);
        }

        Assert.AreEqual("Údržba v sobotu", (string)(await admin.GetAsync("/api/system-message"))["message"]!);
        Assert.AreEqual(3, (int)(await admin.GetAsync("/api/service-groups"))["totalCount"]!);

        // the audit trail has both, and the first times are the same moment in both databases, which were made at once
        Assert.IsTrue((int)(await admin.GetAsync("/api/audit"))["items"]![0]!["id"]! > 100);
        var first = (await admin.GetAsync("/api/audit?before=3"))["items"]!.AsArray();
        Assert.AreEqual(2, first.Count);
        StringAssert.StartsWith(DateTimeOffset.Parse((string)first[0]!["dateTime"]!, CultureInfo.InvariantCulture).UtcDateTime.ToString("O", CultureInfo.InvariantCulture), "2027-01-01T02:15:35");
    }

    internal static async Task<SmpTestHost> StartAsync(TestDatabase database, string source, string restType = "peppol")
    {
        var host = await SmpTestHost.StartAsync(database.ConnectionString, new Dictionary<string, string?>
        {
            ["Smp:TimeZone"] = PhossDatabase.TimeZone(source),
            ["Smp:RestType"] = restType,
            ["Smp:PublicUrl"] = "https://smp.example.org",
        });
        await host.Services.InitializeSmpAsync();
        return host;
    }

    private static async Task<HttpStatusCode> ChangeRegionAsync(SmpTestHost host, AuthenticationHeaderValue login, string participant, bool put)
    {
        using var request = new HttpRequestMessage(put ? HttpMethod.Put : HttpMethod.Delete, $"/iso6523-actorid-upis::9915:{participant}/customproperties/{(put ? "public/region" : "region")}");
        request.Headers.Authorization = login;
        if (put)
        {
            request.Content = new StringContent("Morava", Encoding.UTF8, "text/plain");
        }

        using var response = await host.Client.SendAsync(request);
        return response.StatusCode;
    }
}
