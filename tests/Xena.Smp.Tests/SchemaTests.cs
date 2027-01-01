using Microsoft.EntityFrameworkCore;
using Xena.Smp.Data;

namespace Xena.Smp.Tests;

[TestClass]
public sealed class SchemaTests
{
    internal const string Columns = """
        SELECT c.relname || '.' || a.attname || ' ' || format_type(a.atttypid, a.atttypmod)
            || CASE WHEN a.attnotnull THEN ' NOT NULL' ELSE '' END || coalesce(' DEFAULT ' || nullif(pg_get_expr(d.adbin, d.adrelid), 'NULL::' || format_type(a.atttypid, NULL)), '')
        FROM pg_attribute a JOIN pg_class c ON c.oid = a.attrelid LEFT JOIN pg_attrdef d ON d.adrelid = a.attrelid AND d.adnum = a.attnum
        WHERE c.relnamespace = current_schema()::regnamespace AND c.relkind = 'r' AND a.attnum > 0 AND NOT a.attisdropped
        """;

    internal const string KeysAndForeignKeys = """
        SELECT conrelid::regclass || ' ' || pg_get_constraintdef(oid) FROM pg_constraint WHERE connamespace = current_schema()::regnamespace AND contype IN ('p', 'f', 'u', 'c')
        """;

    // without the names: an index of a primary key is named after the constraint
    internal const string Indexes = """
        SELECT tablename || ' ' || regexp_replace(indexdef, 'INDEX \S+ ON \S+', 'INDEX ON') FROM pg_indexes WHERE schemaname = current_schema()
        """;

    private static readonly string[] OwnTables = ["smp_data_protection_key", "smp_admin_session", "smp_log_level"];

    /// <summary>
    /// The database is the one of phoss-SMP (its PostgreSQL scripts and the Access Points): columns, defaults, keys,
    /// foreign keys with their rules, indexes. It has three tables more: the keys of ASP.NET Core Data Protection, the logins and the log levels.
    /// </summary>
    [TestMethod]
    [DataRow(Columns)]
    [DataRow(KeysAndForeignKeys)]
    [DataRow(Indexes)]
    public async Task Database_IsThatOfPhossSmp(string query)
    {
        await using var database = await TestDatabase.CreateAsync();
        await using var phoss = await TestDatabase.CreateAsync(initialize: false);
        using var reader = new StreamReader(typeof(SchemaTests).Assembly.GetManifestResourceStream("phoss-smp-schema.sql")!);
        await phoss.ExecuteAsync(await reader.ReadToEndAsync());

        var expected = await phoss.QueryAsync(query);
        var actual = (await database.QueryAsync(query))
            .Where(x => !Array.Exists(OwnTables, t => x.StartsWith(t, StringComparison.Ordinal)) && !x.Contains("__EFMigrationsHistory", StringComparison.Ordinal)).ToList();
        Assert.IsTrue(expected.Count > 5);
        Assert.AreEqual(string.Empty, string.Join('\n', expected.Except(actual).Select(x => "missing: " + x).Concat(actual.Except(expected).Select(x => "not in phoss-SMP: " + x))));
        Assert.HasCount(expected.Count, actual);
    }

    [TestMethod]
    public async Task Model_HasNoPendingChanges()
    {
        await using var database = await TestDatabase.CreateAsync(initialize: false);
        await using var db = await database.OpenAsync();
        Assert.IsFalse(db.Database.HasPendingModelChanges(), "Add a migration");
    }

    [TestMethod]
    public async Task Initialize_MissingDatabase_IsCreatedByOneOfManyInstances()
    {
        await using var database = await TestDatabase.CreateAsync(initialize: false, create: false);
        var initializer = database.Get<SmpDatabaseInitializer>();
        await Task.WhenAll(Enumerable.Range(0, 3).Select(_ => initializer.InitializeAsync()));

        await using var db = await database.OpenAsync();
        Assert.AreEqual(SmpDatabaseInitializer.PredefinedTransportProfiles.Count, await db.TransportProfiles.CountAsync());
    }

    [TestMethod]
    public async Task Initialize_ManyInstancesAtOnce_CreatesPredefinedDataOnce()
    {
        await using var database = await TestDatabase.CreateAsync(initialize: false);
        var initializer = database.Get<SmpDatabaseInitializer>();
        await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => initializer.InitializeAsync()));

        await using var db = await database.OpenAsync();
        Assert.AreEqual(SmpDatabaseInitializer.PredefinedTransportProfiles.Count, await db.TransportProfiles.CountAsync());
        Assert.AreEqual(SmpDatabaseInitializer.PredefinedSmlInfos.Count, await db.SmlInfos.CountAsync());
        Assert.AreEqual(1, await db.SysMigrations.CountAsync());
    }

    [TestMethod]
    public async Task Initialize_Again_DoesNotBringBackWhatWasDeleted()
    {
        await using var database = await TestDatabase.CreateAsync();
        await using var db = await database.OpenAsync();
        await db.TransportProfiles.ExecuteDeleteAsync();
        await db.SmlInfos.ExecuteDeleteAsync();

        await database.Get<SmpDatabaseInitializer>().InitializeAsync();

        Assert.AreEqual(0, await db.TransportProfiles.CountAsync());
        Assert.AreEqual(0, await db.SmlInfos.CountAsync());
    }
}
