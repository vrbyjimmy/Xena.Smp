using Microsoft.EntityFrameworkCore;
using Npgsql;
using Xena.Smp.Data;

namespace Xena.Smp.Tests;

[TestClass]
public sealed class SchemaTests
{
    /// <summary>
    /// The tables have the columns of a phoss-SMP database (its PostgreSQL scripts V1 to V42 and the Access Points), so
    /// that such a database can be taken over.
    /// </summary>
    [TestMethod]
    public async Task Columns_AreThoseOfPhossSmp()
    {
        await using var database = await TestDatabase.CreateAsync();
        using var reader = new StreamReader(typeof(SchemaTests).Assembly.GetManifestResourceStream("phoss-smp-columns.txt")!);
        var expected = (await reader.ReadToEndAsync()).Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var tables = expected.Select(line => line.Split('|')[0]).Distinct().ToArray();

        await using var connection = new NpgsqlConnection(database.ConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(
            """
            SELECT table_name || '|' || column_name || '|' || data_type || '|' || coalesce(character_maximum_length::text, '') || '|' || is_nullable
            FROM information_schema.columns WHERE table_schema = 'public' AND table_name = ANY(@tables)
            """,
            connection);
        command.Parameters.AddWithValue("tables", tables);
        var actual = new List<string>();
        await using var rows = await command.ExecuteReaderAsync();
        while (await rows.ReadAsync())
        {
            actual.Add(rows.GetString(0));
        }

        CollectionAssert.AreEquivalent(expected, actual);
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
