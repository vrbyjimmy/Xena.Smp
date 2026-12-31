// Xena.Smp - .NET port of phoss-SMP (https://github.com/phax/phoss-smp). Copyright 2026 Jakub Vrbata.
// Licensed under the Apache License, Version 2.0 (see LICENSE).

using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Xena.Smp.Data;

/// <summary>
/// A lock held by one node of the cluster at a time (a PostgreSQL session advisory lock): the counterpart of the
/// in-process <c>SingleRunLock</c>s of phoss-SMP, which only work with one node.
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

    private readonly SmpDbContext _db;
    private readonly long _key;

    private SmpClusterLock(SmpDbContext db, long key)
    {
        _db = db;
        _key = key;
    }

    /// <summary>Takes the lock if no node holds it; <c>null</c> when another holds it.</summary>
    public static async Task<SmpClusterLock?> TryAcquireAsync(IDbContextFactory<SmpDbContext> contextFactory, long key, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(contextFactory);
        var db = await CreateContextAsync(contextFactory, cancellationToken);
        try
        {
            // the connection stays open as long as the lock is held
            await db.Database.OpenConnectionAsync(cancellationToken);
            var taken = await db.Database.SqlQuery<bool>($"""SELECT pg_try_advisory_lock({key}) AS "Value" """).SingleAsync(cancellationToken);
            if (taken)
            {
                return new SmpClusterLock(db, key);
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

    /// <summary>Waits for the lock.</summary>
    public static async Task<SmpClusterLock> AcquireAsync(IDbContextFactory<SmpDbContext> contextFactory, long key, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(contextFactory);
        var db = await CreateContextAsync(contextFactory, cancellationToken);
        try
        {
            await db.Database.OpenConnectionAsync(cancellationToken);

            // waits as long as the other holder needs (an import can take minutes), not the default command timeout
            db.Database.SetCommandTimeout(0);
            await db.Database.ExecuteSqlAsync($"SELECT pg_advisory_lock({key})", cancellationToken);
            return new SmpClusterLock(db, key);
        }
        catch
        {
            await db.DisposeAsync();
            throw;
        }
    }

    /// <summary>Gives the lock back. Never throws for a connection that was lost: the end of its session gave the lock back.</summary>
    public async ValueTask DisposeAsync()
    {
        try
        {
            await _db.Database.ExecuteSqlAsync($"SELECT pg_advisory_unlock({_key})");
        }
        catch (Exception ex) when (ex is DbException or InvalidOperationException or IOException)
        {
            // the result of the work under the lock must not be lost; the session ends below
        }
        finally
        {
            await _db.DisposeAsync();
        }
    }

    /// <summary>
    /// A context with a session of its own: not pooled, so that its end gives the lock back, and kept alive, so that
    /// nothing between the node and the database cuts it while the work runs elsewhere.
    /// </summary>
    private static async Task<SmpDbContext> CreateContextAsync(IDbContextFactory<SmpDbContext> contextFactory, CancellationToken cancellationToken)
    {
        var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        db.Database.SetConnectionString(new NpgsqlConnectionStringBuilder(db.Database.GetConnectionString()) { Pooling = false, KeepAlive = 30 }.ConnectionString);
        return db;
    }
}
