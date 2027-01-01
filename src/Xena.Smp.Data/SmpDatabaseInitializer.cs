// Xena.Smp - .NET port of phoss-SMP (https://github.com/phax/phoss-smp). Copyright 2026-2027 Jakub Vrbata.
// Ports the JDBC managers of phoss-smp-backend-sql, Copyright Philip Helger and contributors.
// Licensed under the Apache License, Version 2.0 (see LICENSE).

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Logging;
using Npgsql;
using Xena.Smp.Data.Entities;
using Xena.Smp.Data.Managers;
using Xena.Smp.Domain;

namespace Xena.Smp.Data;

/// <summary>Brings the database up to date when the application starts.</summary>
public sealed class SmpDatabaseInitializer(IDbContextFactory<SmpDbContext> contextFactory, TimeProvider timeProvider, ILogger<SmpDatabaseInitializer> logger)
{
    /// <summary>The ID under which the creation of the predefined data is recorded in <c>smp_sys_migration</c>.</summary>
    public const string PredefinedDataMigrationId = "xena-smp-predefined-data";

    /// <summary>The transport profiles a new database starts with.</summary>
    public static IReadOnlyList<SmpTransportProfile> PredefinedTransportProfiles { get; } =
    [
        new("bdxr-transport-ebms3-as4-v1p0", "CEF AS4", false),
        new("peppol-transport-as4-v2_0", "Peppol AS4 v2", false),
    ];

    /// <summary>The SMLs a new database starts with.</summary>
    public static IReadOnlyList<SmlInfo> PredefinedSmlInfos { get; } =
    [
        new("peppolprod", "Peppol SML", "participant.sml.prod.tech.peppol.org.", "https://api.sml.prod.tech.peppol.org/edelivery-sml", "/manageservicemetadata", "/manageparticipantidentifier", true),
        new("peppoltest", "Peppol T-SML", "participant.sml.test.tech.peppol.org.", "https://api.sml.test.tech.peppol.org/edelivery-sml", "/manageservicemetadata", "/manageparticipantidentifier", true),
    ];

    /// <summary>The key of the PostgreSQL advisory lock held while the migrations are applied.</summary>
    public const long MigrationLockKey = 0x58534D50_4D494752; // "XSMPMIGR"

    /// <summary>Checks that the database is up to date, without changing anything: for a read-only node.</summary>
    /// <exception cref="InvalidOperationException">A migration is pending.</exception>
    public async Task CheckAsync(CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        var pending = (await db.Database.GetPendingMigrationsAsync(cancellationToken)).ToList();
        if (pending.Count > 0)
        {
            throw new InvalidOperationException(
                $"The database is not up to date, and a read-only node does not change it. Start a node without Smp:ReadOnly first. Pending: {string.Join(", ", pending)}");
        }
    }

    /// <summary>
    /// Applies the pending migrations and creates the predefined transport profiles and SMLs once. What an administrator
    /// deletes later does not come back. A database of phoss-SMP is taken over
    /// (<see cref="PhossDatabaseTakeover"/>). Any number of instances may start at the same time.
    /// </summary>
    /// <exception cref="SmpDatabaseTakeoverException">A database of phoss-SMP can not be taken over; it is unchanged.</exception>
    public async Task InitializeAsync(CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);

        // the database itself, as MigrateAsync would make it; another instance may make it at the same time
        var creator = db.GetService<IRelationalDatabaseCreator>();
        if (!await creator.ExistsAsync(cancellationToken))
        {
            try
            {
                await creator.CreateAsync(cancellationToken);
            }
            catch (PostgresException ex) when (ex.SqlState is PostgresErrorCodes.DuplicateDatabase or PostgresErrorCodes.UniqueViolation)
            {
                // made by another instance at the same time (PostgreSQL may report the duplicate name of pg_database)
            }
        }

        // the lock of the migrations of EF Core ends with the transaction of each migration: this one keeps other
        // instances out until all migrations are applied
        await using (await SmpClusterLock.AcquireAsync(contextFactory, MigrationLockKey, cancellationToken))
        {
            await PhossDatabaseTakeover.TakeOverAsync(db, timeProvider, logger, cancellationToken);
            await db.Database.MigrateAsync(cancellationToken);
        }

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await db.Database.ExecuteSqlRawAsync("LOCK TABLE smp_sys_migration IN SHARE ROW EXCLUSIVE MODE", cancellationToken);
        if (await db.SysMigrations.AnyAsync(x => x.MigrationId == PredefinedDataMigrationId && x.Success, cancellationToken))
        {
            return;
        }

        var profiles = await db.TransportProfiles.Select(x => x.Id).ToListAsync(cancellationToken);
        db.TransportProfiles.AddRange(PredefinedTransportProfiles.Where(p => !profiles.Contains(p.Id))
            .Select(p => new TransportProfileRow { Id = p.Id, Name = p.Name, IsDeprecated = p.IsDeprecated }));
        if (!await db.SmlInfos.AnyAsync(cancellationToken))
        {
            db.SmlInfos.AddRange(PredefinedSmlInfos.Select(SmlInfoManager.ToRow));
        }

        db.SysMigrations.Add(new SysMigrationRow { MigrationId = PredefinedDataMigrationId, ExecutionDateTime = timeProvider.GetUtcNow(), Success = true });
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }
}
