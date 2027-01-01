// Xena.Smp - .NET port of phoss-SMP (https://github.com/phax/phoss-smp). Copyright 2026-2027 Jakub Vrbata.
// Licensed under the Apache License, Version 2.0 (see LICENSE).

using System.Buffers.Binary;
using System.Data.Common;
using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Xena.Smp.Identifiers;

namespace Xena.Smp.Data;

/// <summary>
/// A lock held by one node of the cluster at a time: the counterpart of the in-process <c>SingleRunLock</c>s of
/// phoss-SMP, which only work with one node. It is an advisory lock of a transaction that stays open as long as the
/// lock is held: a lock of the session would not work through PgBouncer, which may give each transaction of a
/// connection another session.
/// </summary>
public sealed class SmpClusterLock : IAsyncDisposable
{
    /// <summary>The exports of service groups.</summary>
    public const long ServiceGroupExport = 0x58534D5002;

    /// <summary>The bulk change of the endpoint URLs.</summary>
    public const long EndpointUrlBulkChange = 0x58534D5003;

    /// <summary>The bulk change of the endpoint technical contact URLs.</summary>
    public const long EndpointTechnicalContactUrlBulkChange = 0x58534D5004;

    /// <summary>The bulk change of the endpoint service validity.</summary>
    public const long EndpointServiceValidityBulkChange = 0x58534D5005;

    /// <summary>The bulk change of the endpoint certificates.</summary>
    public const long EndpointCertificateBulkChange = 0x58534D5006;

    /// <summary>The import of service groups.</summary>
    public const long ServiceGroupImport = 0x58534D5007;

    /// <summary>The creation of the first administrator.</summary>
    public const long InitialAdministrator = 0x58534D5008;

    /// <summary>The comparison with the SML and its repair: each would falsify the other.</summary>
    public const long SmlReconciliation = 0x58534D5009;

    /// <summary>A change of the system message.</summary>
    internal const long SystemMessage = 0x58534D500A;

    /// <summary>A change of the settings.</summary>
    internal const long Settings = 0x58534D500B;

    /// <summary>Sending all business cards to the Peppol Directory.</summary>
    public const long DirectoryPush = 0x58534D500C;

    /// <summary>The bulk change of the owner of service groups.</summary>
    public const long ServiceGroupOwnerBulkChange = 0x58534D500D;

    private readonly SmpDbContext _db;

    private SmpClusterLock(SmpDbContext db)
    {
        _db = db;
    }

    /// <summary>
    /// The key of the calls that change where a participant is in the SML: its migration, and the creation and deletion
    /// of its service group. Two of them must not mix.
    /// </summary>
    public static long ParticipantMigration(ParticipantIdentifier participantId)
    {
        ArgumentNullException.ThrowIfNull(participantId);
        return BinaryPrimitives.ReadInt64BigEndian(SHA256.HashData(Encoding.UTF8.GetBytes("migration:" + participantId.UriEncoded)));
    }

    /// <summary>Takes the lock if no node holds it; <c>null</c> when another holds it.</summary>
    public static async Task<SmpClusterLock?> TryAcquireAsync(IDbContextFactory<SmpDbContext> contextFactory, long key, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(contextFactory);
        var db = await CreateContextAsync(contextFactory, cancellationToken);
        try
        {
            await db.Database.BeginTransactionAsync(cancellationToken);
            var taken = await db.Database.SqlQuery<bool>($"""SELECT pg_try_advisory_xact_lock({key}) AS "Value" """).SingleAsync(cancellationToken);
            if (taken)
            {
                return new SmpClusterLock(db);
            }
        }
        catch
        {
            await db.DisposeAsync();
            throw;
        }

        await db.DisposeAsync();
        return null;
    }

    /// <summary>
    /// Takes the lock for the open transaction of a context, which gives it back with its end. Returns whether it was free.
    /// </summary>
    public static async Task<bool> TryAcquireInTransactionAsync(SmpDbContext db, long key, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(db);
        return db.Database.CurrentTransaction is null
            ? throw new InvalidOperationException("There is no transaction")
            : await db.Database.SqlQuery<bool>($"""SELECT pg_try_advisory_xact_lock({key}) AS "Value" """).SingleAsync(cancellationToken);
    }

    /// <summary>Which of the locks a node of the cluster holds now.</summary>
    public static async Task<IReadOnlySet<long>> GetHeldAsync(IDbContextFactory<SmpDbContext> contextFactory, IReadOnlyCollection<long> keys, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(contextFactory);
        ArgumentNullException.ThrowIfNull(keys);
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);

        // the view shows a key of 64 bits in two halves
        var held = await db.Database.SqlQuery<long>(
            $"""
             SELECT (classid::bigint << 32) | objid::bigint AS "Value" FROM pg_locks
             WHERE locktype = 'advisory' AND objsubid = 1 AND granted AND database = (SELECT oid FROM pg_database WHERE datname = current_database())
             """).ToListAsync(cancellationToken);
        return held.Intersect(keys).ToHashSet();
    }

    /// <summary>Waits for the lock.</summary>
    public static async Task<SmpClusterLock> AcquireAsync(IDbContextFactory<SmpDbContext> contextFactory, long key, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(contextFactory);
        var db = await CreateContextAsync(contextFactory, cancellationToken);
        try
        {
            await db.Database.BeginTransactionAsync(cancellationToken);

            // waits as long as the other holder needs (an import can take minutes), not the default command timeout
            db.Database.SetCommandTimeout(0);
            await db.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock({key})", cancellationToken);
            return new SmpClusterLock(db);
        }
        catch
        {
            await db.DisposeAsync();
            throw;
        }
    }

    /// <summary>Gives the lock back. Never throws for a connection that was lost: the end of its transaction gave the lock back.</summary>
    public async ValueTask DisposeAsync()
    {
        try
        {
            await _db.Database.RollbackTransactionAsync();
        }
        catch (Exception ex) when (ex is DbException or InvalidOperationException or IOException)
        {
            // the result of the work under the lock must not be lost; the connection ends below
        }
        finally
        {
            await _db.DisposeAsync();
        }
    }

    /// <summary>
    /// A context with a connection of its own: not pooled, so that its end gives the lock back, and kept alive, so that
    /// nothing between the node and the database cuts it while the work runs elsewhere.
    /// </summary>
    private static async Task<SmpDbContext> CreateContextAsync(IDbContextFactory<SmpDbContext> contextFactory, CancellationToken cancellationToken)
    {
        var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        db.Database.SetConnectionString(new NpgsqlConnectionStringBuilder(db.Database.GetConnectionString()) { Pooling = false, KeepAlive = 30 }.ConnectionString);
        return db;
    }
}
