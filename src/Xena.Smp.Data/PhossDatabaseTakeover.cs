// Xena.Smp - .NET port of phoss-SMP (https://github.com/phax/phoss-smp). Copyright 2026-2027 Jakub Vrbata.
// Licensed under the Apache License, Version 2.0 (see LICENSE).

using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Logging;
using Npgsql;
using Xena.Smp.Data.Entities;

namespace Xena.Smp.Data;

/// <summary>
/// Takes over a PostgreSQL database of phoss-SMP: adds what its version does not have yet, checks that the tables are then
/// the ones of the first migration, and records that migration as applied. All of it happens in one transaction, so a
/// database that can not be taken over stays as it is.
/// </summary>
internal static partial class PhossDatabaseTakeover
{
    /// <summary>The table in which phoss-SMP (Flyway) records its database versions.</summary>
    public const string FlywayTable = "flyway_schema_history";

    /// <summary>
    /// The oldest version of the database (<c>V38</c>, phoss-SMP 8.5). Of the later ones, V39 changes nothing in
    /// PostgreSQL (or adds the Access Points), and V40 to V42 are added here when they are missing.
    /// </summary>
    public const int OldestVersion = 38;

    // not current_schema()::regnamespace: the cast reads the name as SQL and folds its case
    private const string CurrentSchema = "(SELECT oid FROM pg_namespace WHERE nspname = current_schema())";

    private const string AccessPointTable = "smp_access_point";
    private const string UserSettingTable = "smp_secusersetting";
    private const string DataProtectionTable = "smp_data_protection_key";

    // what is looked up by a name without a schema is found first in the current schema
    private const string Columns = """
        SELECT c.relname || '.' || a.attname || ' ' || format_type(a.atttypid, a.atttypmod)
            || CASE WHEN a.attnotnull THEN ' NOT NULL' ELSE '' END
            || coalesce(' DEFAULT ' || regexp_replace(
                nullif(pg_get_expr(d.adbin, d.adrelid), 'NULL::' || format_type(a.atttypid, NULL)), '^nextval\(.*\)$', 'nextval'), '') AS "Value"
        FROM pg_attribute a JOIN pg_class c ON c.oid = a.attrelid LEFT JOIN pg_attrdef d ON d.adrelid = a.attrelid AND d.adnum = a.attnum
        WHERE c.relnamespace = {0} AND c.relkind IN ('r', 'p') AND c.relname = ANY ({1}) AND a.attnum > 0 AND NOT a.attisdropped
        """;

    private const string Constraints = """
        SELECT c.relname || ' ' || pg_get_constraintdef(k.oid) AS "Value" FROM pg_constraint k JOIN pg_class c ON c.oid = k.conrelid
        WHERE c.relnamespace = {0} AND c.relname = ANY ({1}) AND k.contype IN ('p', 'f', 'u', 'c', 'x')
        """;

    // without the names, which differ between versions
    private const string Indexes = """
        SELECT c.relname || ' ' || regexp_replace(pg_get_indexdef(i.indexrelid), '^CREATE (UNIQUE )?INDEX .* USING ', '\1INDEX ') AS "Value"
        FROM pg_index i JOIN pg_class c ON c.oid = i.indrelid WHERE c.relnamespace = {0} AND c.relname = ANY ({1}) AND i.indisvalid
        """;

    /// <summary>Takes the database over when it is one of phoss-SMP that was not taken over yet.</summary>
    /// <exception cref="SmpDatabaseTakeoverException">It can not be taken over.</exception>
    public static async Task TakeOverAsync(SmpDbContext db, TimeProvider timeProvider, ILogger logger, CancellationToken cancellationToken)
    {
        var assembly = db.GetService<IMigrationsAssembly>();
        var (firstId, firstType) = assembly.Migrations.First();
        if ((await db.Database.GetAppliedMigrationsAsync(cancellationToken)).Contains(firstId) || !await IsPhossDatabaseAsync(db, cancellationToken))
        {
            return;
        }

        var version = await CheckVersionAsync(db, cancellationToken);
        var first = assembly.CreateMigration(firstType, db.Database.ProviderName!);

        // the model as it was then, not that of today (as the migrator of EF Core does)
        var model = first.TargetModel is IMutableModel mutable ? mutable.FinalizeModel() : first.TargetModel;
        model = db.GetService<IModelRuntimeInitializer>().Initialize(model, designTime: true, validationLogger: null);
        var migration = new FirstMigration(first.UpOperations, model);
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        try
        {
            await AddMissingAsync(db, migration, cancellationToken);
            await CheckStructureAsync(db, transaction, migration, cancellationToken);
            await CreateTableAsync(db, migration, DataProtectionTable, cancellationToken);

            // the migration is not run: its tables are there. The predefined data is the matter of phoss-SMP, so what was
            // deleted there does not come back
            var history = db.GetService<IHistoryRepository>();
            await ExecuteAsync(db, history.GetCreateIfNotExistsScript(), cancellationToken);
            await ExecuteAsync(db, history.GetInsertScript(new HistoryRow(firstId, ProductInfo.GetVersion())), cancellationToken);
            db.SysMigrations.Add(new SysMigrationRow
            {
                MigrationId = SmpDatabaseInitializer.PredefinedDataMigrationId, ExecutionDateTime = timeProvider.GetUtcNow(), Success = true,
            });
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(CancellationToken.None);
        }
        catch (Exception ex) when ((ex as PostgresException ?? ex.InnerException as PostgresException) is { } error)
        {
            throw new SmpDatabaseTakeoverException($"The database of phoss-SMP can not be taken over, nothing was changed in it: {error.MessageText}", ex);
        }

        db.ChangeTracker.Clear();
        LogTakenOver(logger, version);
    }

    private static async Task<bool> IsPhossDatabaseAsync(SmpDbContext db, CancellationToken cancellationToken)
    {
        // the schemas with tables of an SMP: "smp.flyway_schema_history"
        var schemas = (await db.Database.SqlQueryRaw<string>(
            """
            SELECT n.nspname || '.' || c.relname AS "Value" FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace
            WHERE c.relkind IN ('r', 'p') AND c.relname IN ('flyway_schema_history', 'smp_service_group')
            """).ToListAsync(cancellationToken)).ToHashSet(StringComparer.Ordinal);
        var current = (await db.Database.SqlQueryRaw<string?>("""SELECT current_schema()::text AS "Value" """).ToListAsync(cancellationToken)).Single();
        if (current is not null && schemas.Contains($"{current}.smp_service_group"))
        {
            return schemas.Contains($"{current}.{FlywayTable}") ? true : throw new SmpDatabaseTakeoverException(
                $"The schema '{current}' has the tables of an SMP but no table '{FlywayTable}', so the version of the database is unknown. "
                + "If phoss-SMP was configured with another name of that table, rename it");
        }

        // phoss-SMP uses the schema "smp" unless it is configured otherwise: not to make an empty SMP beside it
        var other = schemas.FirstOrDefault(s => s.EndsWith(".smp_service_group", StringComparison.Ordinal)
            && schemas.Contains(s[..^"smp_service_group".Length] + FlywayTable));
        if (other is null)
        {
            return false;
        }

        var schema = other[..^".smp_service_group".Length];
        throw new SmpDatabaseTakeoverException(
            $"The database has the tables of phoss-SMP in the schema '{schema}', but the SMP uses the schema '{current ?? "(none)"}'. "
            + $"Make it the default: ALTER DATABASE \"{db.Database.GetDbConnection().Database}\" SET search_path = \"{schema}\"; then restart PgBouncer (or RECONNECT it) and the SMP");
    }

    private static async Task<string> CheckVersionAsync(SmpDbContext db, CancellationToken cancellationToken)
    {
        // in the order they were applied; rows without a version are repeatable scripts
        var rows = await db.Database.SqlQueryRaw<string>(
            """SELECT CASE WHEN success THEN '' ELSE '!' END || version AS "Value" FROM flyway_schema_history WHERE version IS NOT NULL ORDER BY installed_rank""").ToListAsync(cancellationToken);
        if (rows.Find(r => r.StartsWith('!')) is { } failed)
        {
            throw new SmpDatabaseTakeoverException($"The change V{failed[1..]} of the database by phoss-SMP failed. Repair it with phoss-SMP first");
        }

        var newest = rows.Select(r => int.TryParse(r.Split('.', '_')[0], NumberStyles.None, CultureInfo.InvariantCulture, out var v) ? v : 0).DefaultIfEmpty().Max();
        return newest >= OldestVersion ? "V" + newest.ToString(CultureInfo.InvariantCulture) : throw new SmpDatabaseTakeoverException(
            $"The database of phoss-SMP has the version V{newest}, but V{OldestVersion} is the oldest that can be taken over. Start a current phoss-SMP 8 on it once, which brings it up to date");
    }

    /// <summary>Adds what came after V38: V40 to V42, and the Access Points.</summary>
    private static async Task AddMissingAsync(SmpDbContext db, FirstMigration migration, CancellationToken cancellationToken)
    {
        await ExecuteAsync(
            db,
            """
            ALTER TABLE smp_service_group ADD COLUMN IF NOT EXISTS lastmoddt timestamp;
            ALTER TABLE smp_sectotp ADD COLUMN IF NOT EXISTS confdt timestamp;
            ALTER TABLE smp_endpoint ADD COLUMN IF NOT EXISTS accesspointid varchar(45),
                ALTER COLUMN endpointreference DROP NOT NULL, ALTER COLUMN certificate DROP NOT NULL;
            CREATE INDEX IF NOT EXISTS ix_smp_endpoint_accesspointid ON smp_endpoint (accesspointid);
            """,
            cancellationToken);
        await CreateTableAsync(db, migration, UserSettingTable, cancellationToken);
        await CreateTableAsync(db, migration, AccessPointTable, cancellationToken);
        foreach (var table in new[] { "smp_sys_migration", "smp_sys_message" })
        {
            if (!await AnyAsync(db, $"""SELECT 1 AS "Value" FROM pg_attribute WHERE attrelid = '{table}'::regclass AND attname = 'id' AND NOT attisdropped""", cancellationToken)
                && !await AnyAsync(db, $"""SELECT 1 AS "Value" FROM pg_constraint WHERE conrelid = '{table}'::regclass AND contype = 'p'""", cancellationToken))
            {
                await ExecuteAsync(db, $"ALTER TABLE {table} ADD COLUMN id serial, ADD PRIMARY KEY (id)", cancellationToken);
            }
        }
    }

    /// <summary>Creates a table of the migration with its indexes, unless it is there.</summary>
    private static async Task CreateTableAsync(SmpDbContext db, FirstMigration migration, string table, CancellationToken cancellationToken)
    {
        if (!await AnyAsync(db, $"""SELECT 1 AS "Value" FROM pg_class WHERE relnamespace = {CurrentSchema} AND relname = '{table}'""", cancellationToken))
        {
            await RunAsync(db, migration, [.. migration.Operations.Where(o => o is CreateTableOperation t ? t.Name == table : o is CreateIndexOperation i && i.Table == table)], cancellationToken);
        }
    }

    /// <summary>Compares the tables with those the migration makes: it makes them as temporary tables, which are then taken back.</summary>
    private static async Task CheckStructureAsync(SmpDbContext db, IDbContextTransaction transaction, FirstMigration migration, CancellationToken cancellationToken)
    {
        var tables = migration.Operations.OfType<CreateTableOperation>().Select(t => t.Name).Where(t => t != DataProtectionTable).ToArray();
        var actual = await ReadStructureAsync(db, CurrentSchema, tables, cancellationToken);

        const string Savepoint = "expected_structure";
        await transaction.CreateSavepointAsync(Savepoint, cancellationToken);
        await ExecuteAsync(db, "SET LOCAL search_path TO pg_temp", cancellationToken);
        await RunAsync(db, migration, migration.Operations, cancellationToken);
        var expected = await ReadStructureAsync(db, "pg_my_temp_schema()", tables, cancellationToken);
        await transaction.RollbackToSavepointAsync(Savepoint, cancellationToken);

        // more indexes do no harm: an administrator may have added them
        var differences = expected.Columns.Except(actual.Columns).Select(x => "missing: " + x)
            .Concat(expected.Constraints.Except(actual.Constraints).Select(x => "missing: " + x))
            .Concat(expected.Indexes.Except(actual.Indexes).Select(x => "missing: " + x))
            .Concat(actual.Columns.Except(expected.Columns).Select(x => "unknown: " + x))
            .Concat(actual.Constraints.Except(expected.Constraints).Select(x => "unknown: " + x)).ToList();
        if (differences.Count > 0)
        {
            throw new SmpDatabaseTakeoverException(
                "The database of phoss-SMP can not be taken over, as its tables differ from what they should be. Nothing was changed in it. "
                + $"The differences:{Environment.NewLine}{string.Join(Environment.NewLine, differences.Order(StringComparer.Ordinal))}");
        }
    }

    private static async Task<(List<string> Columns, List<string> Constraints, List<string> Indexes)> ReadStructureAsync(
        SmpDbContext db, string schema, string[] tables, CancellationToken cancellationToken)
    {
        Task<List<string>> Read(string query)
            => db.Database.SqlQueryRaw<string>(query.Replace("{0}", schema, StringComparison.Ordinal).Replace("{1}", "{0}", StringComparison.Ordinal), [tables]).ToListAsync(cancellationToken);
        return (await Read(Columns), await Read(Constraints), await Read(Indexes));
    }

    private static async Task RunAsync(SmpDbContext db, FirstMigration migration, IReadOnlyList<MigrationOperation> operations, CancellationToken cancellationToken)
    {
        var connection = db.GetService<IRelationalConnection>();
        foreach (var command in db.GetService<IMigrationsSqlGenerator>().Generate(operations, migration.Model))
        {
            await command.ExecuteNonQueryAsync(connection, cancellationToken: cancellationToken);
        }
    }

    private static async Task<bool> AnyAsync(SmpDbContext db, string query, CancellationToken cancellationToken)
        => (await db.Database.SqlQueryRaw<int>(query).ToListAsync(cancellationToken)).Count > 0;

    // only constant texts: none has a value of the outside
    private static Task ExecuteAsync(SmpDbContext db, string sql, CancellationToken cancellationToken) => db.Database.ExecuteSqlRawAsync(sql, cancellationToken);

    private sealed record FirstMigration(IReadOnlyList<MigrationOperation> Operations, IModel Model);

    [LoggerMessage(Level = LogLevel.Information, Message = "Took over the database of phoss-SMP (version {Version})")]
    private static partial void LogTakenOver(ILogger logger, string version);
}
