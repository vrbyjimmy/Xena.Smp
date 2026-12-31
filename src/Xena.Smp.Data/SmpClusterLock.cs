// Xena.Smp - .NET port of phoss-SMP (https://github.com/phax/phoss-smp). Copyright 2026 Jakub Vrbata.
// Licensed under the Apache License, Version 2.0 (see LICENSE).

using Microsoft.EntityFrameworkCore;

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

    /// <summary>
    /// The key of the lock of the service metadata of one document type of a participant (an endpoint PUT and a
    /// redirect PUT replace each other in two steps). Different pairs may share a key; they then only wait for each other.
    /// </summary>
    public static long ServiceMetadata(string participantId, string documentTypeId)
    {
        ArgumentNullException.ThrowIfNull(participantId);
        ArgumentNullException.ThrowIfNull(documentTypeId);

        // FNV-1a: stable across processes and nodes, unlike string.GetHashCode
        var hash = 2166136261u;
        foreach (var b in System.Text.Encoding.UTF8.GetBytes(participantId + "\n" + documentTypeId))
        {
            hash = (hash ^ b) * 16777619u;
        }

        return (0x58534D51L << 32) | hash;
    }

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
        var db = await contextFactory.CreateDbContextAsync(cancellationToken);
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
        var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        try
        {
            await db.Database.OpenConnectionAsync(cancellationToken);
            await db.Database.ExecuteSqlAsync($"SELECT pg_advisory_lock({key})", cancellationToken);
            return new SmpClusterLock(db, key);
        }
        catch
        {
            await db.DisposeAsync();
            throw;
        }
    }

    /// <summary>Gives the lock back.</summary>
    public async ValueTask DisposeAsync()
    {
        try
        {
            await _db.Database.ExecuteSqlAsync($"SELECT pg_advisory_unlock({_key})");
        }
        finally
        {
            // closing the session gives the lock back too
            await _db.Database.CloseConnectionAsync();
            await _db.DisposeAsync();
        }
    }
}
