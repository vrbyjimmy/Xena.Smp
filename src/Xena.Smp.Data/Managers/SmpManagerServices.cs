// Xena.Smp - .NET port of phoss-SMP (https://github.com/phax/phoss-smp). Copyright 2026-2027 Jakub Vrbata.
// Ports the JDBC managers of phoss-smp-backend-sql, Copyright Philip Helger and contributors.
// Licensed under the Apache License, Version 2.0 (see LICENSE).

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Npgsql;
using Xena.Smp.Audit;
using Xena.Smp.Data.Entities;
using Xena.Smp.Hooks;
using Xena.Smp.Identifiers;

namespace Xena.Smp.Data.Managers;

/// <summary>What every manager needs. The managers are thread-safe: each call uses a context of its own.</summary>
public sealed partial class SmpManagerServices(
    IDbContextFactory<SmpDbContext> contextFactory,
    ISmpAuditor auditor,
    TimeProvider timeProvider,
    SmpTimeZone timeZone,
    IRegistrationHook registrationHook,
    IEnumerable<ISmpChangeListener> listeners,
    ILogger<SmpManagerServices> logger)
{
    /// <summary>The key of the advisory lock of the endpoint data ("XenaSmp1").</summary>
    private const long EndpointDataLock = 0x58656E61536D7031;

    private readonly ISmpChangeListener[] _listeners = [.. listeners];

    /// <summary>The audit trail.</summary>
    public ISmpAuditor Auditor => auditor;

    /// <summary>The registration in the SML.</summary>
    public IRegistrationHook RegistrationHook => registrationHook;

    /// <summary>The current time (UTC).</summary>
    public DateTimeOffset UtcNow => timeProvider.GetUtcNow();

    /// <summary>The time zone of the texts and the times of phoss-SMP in the database.</summary>
    public SmpTimeZone TimeZone => timeZone;

    /// <summary>The logger of the managers.</summary>
    public ILogger Logger => logger;

    /// <summary>A new context.</summary>
    public Task<SmpDbContext> CreateContextAsync(CancellationToken cancellationToken) => contextFactory.CreateDbContextAsync(cancellationToken);

    // Every transaction is committed with CancellationToken.None: a commit cancelled half way may have happened, and then
    // the change would be stored but neither told to the listeners (caches) nor audited.

    /// <summary>Calls all listeners; the exception of one is logged.</summary>
    public async Task NotifyAsync(Func<ISmpChangeListener, Task> call)
    {
        foreach (var listener in _listeners)
        {
            try
            {
                await call(listener);
            }
            catch (Exception ex)
            {
                LogListenerFailed(ex, listener.GetType().Name);
            }
        }
    }

    /// <summary>
    /// Locks a service group until the end of the transaction. Every change of a service group or of anything below it
    /// does this before it changes a row, so that such changes wait for each other and never deadlock. Returns whether
    /// the service group exists.
    /// </summary>
    /// <exception cref="SmpUnauthorizedException">It is not of the owner of <see cref="SmpOwnerGuard"/>.</exception>
    public async Task<bool> LockServiceGroupAsync(SmpDbContext db, ParticipantIdentifier participantId, CancellationToken cancellationToken)
    {
        var exists = false;
        await WaitForLockAsync(async () => exists = (await db.Database.SqlQuery<int>(
            $"""
            SELECT 1 AS "Value" FROM smp_service_group
            WHERE businessidentifierscheme = {participantId.Scheme} AND businessidentifier = {participantId.Value} FOR UPDATE
            """).ToListAsync(cancellationToken)).Count > 0);
        if (exists && SmpOwnerGuard.RequiredOwnerId is { } owner
            && !await db.Ownerships.AnyAsync(
                x => x.ParticipantScheme == participantId.Scheme && x.ParticipantValue == participantId.Value && x.UserName == owner, cancellationToken))
        {
            throw new SmpUnauthorizedException($"The service group '{participantId.UriEncoded}' is owned by another user");
        }

        return exists;
    }

    /// <summary>
    /// Locks out <see cref="LockSharedEndpointDataAsync"/> until the end of the transaction. For what saves endpoints;
    /// taken before the lock of the service group.
    /// </summary>
    public Task LockForSavingEndpointsAsync(SmpDbContext db, CancellationToken cancellationToken)
        => WaitForLockAsync(() => db.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock_shared({EndpointDataLock})", cancellationToken));

    /// <summary>
    /// Makes this the only transaction that changes data shared by endpoints of many service groups (Access Points, bulk
    /// changes, transport profiles), with no endpoint being saved meanwhile. Taken before any other lock.
    /// </summary>
    public Task LockSharedEndpointDataAsync(SmpDbContext db, CancellationToken cancellationToken)
        => WaitForLockAsync(() => db.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock({EndpointDataLock})", cancellationToken));

    // a change of all endpoints can take longer than a caller waits: ask to come back later, it is no error of the server
    private static async Task WaitForLockAsync(Func<Task> takeLock)
    {
        try
        {
            await takeLock();
        }
        catch (Exception ex) when ((ex as NpgsqlException ?? ex.InnerException as NpgsqlException)?.InnerException is TimeoutException)
        {
            throw new SmpServiceUnavailableException("Another change of the endpoints is running. Please try again later");
        }
    }

    /// <summary>
    /// Locks a service group and sets its last modification. The time is taken after the lock, so that it never goes
    /// back. Returns whether the service group exists.
    /// </summary>
    public async Task<bool> TouchServiceGroupAsync(SmpDbContext db, ParticipantIdentifier participantId, CancellationToken cancellationToken)
    {
        if (!await LockServiceGroupAsync(db, participantId, cancellationToken))
        {
            return false;
        }

        var now = UtcNow;
        await db.ServiceGroups.Of(participantId).ExecuteUpdateAsync(s => s.SetProperty(x => x.LastModified, now), cancellationToken);
        return true;
    }

    /// <summary>As <see cref="TouchServiceGroupAsync"/>, throwing when the service group does not exist.</summary>
    public async Task TouchExistingServiceGroupAsync(SmpDbContext db, ParticipantIdentifier participantId, CancellationToken cancellationToken)
    {
        if (!await TouchServiceGroupAsync(db, participantId, cancellationToken))
        {
            throw new SmpNotFoundException($"The service group with ID {participantId.UriEncoded} does not exist!");
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "The change listener {Listener} failed")]
    private partial void LogListenerFailed(Exception exception, string listener);
}

/// <summary>Query helpers shared by the managers.</summary>
internal static class QueryHelper
{
    /// <summary>The escape character of the patterns. It must be given to ILike: without it Npgsql turns escaping off.</summary>
    public const string Escape = "\\";

    /// <summary>The LIKE pattern finding the text anywhere, or <c>null</c> for no search.</summary>
    public static string? ContainsPattern(string? searchText)
    {
        if (string.IsNullOrWhiteSpace(searchText))
        {
            return null;
        }

        var escaped = searchText.Trim()
            .Replace("\\", "\\\\", StringComparison.Ordinal)
            .Replace("%", "\\%", StringComparison.Ordinal)
            .Replace("_", "\\_", StringComparison.Ordinal);
        return "%" + escaped + "%";
    }

    public static bool IsUniqueViolation(this DbUpdateException ex)
        => ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation };

    /// <summary>Whether a value is too long for its column or has a character PostgreSQL can not hold (NUL).</summary>
    public static bool IsInvalidValue(this Exception ex)
        => (ex as PostgresException ?? ex.InnerException as PostgresException) is { SqlState: PostgresErrorCodes.StringDataRightTruncation or PostgresErrorCodes.CharacterNotInRepertoire };

    public static bool IsForeignKeyViolation(this Exception ex)
        => (ex as PostgresException ?? ex.InnerException as PostgresException) is { SqlState: PostgresErrorCodes.ForeignKeyViolation or PostgresErrorCodes.RestrictViolation };

    public static IQueryable<ServiceGroupRow> Of(this IQueryable<ServiceGroupRow> query, ParticipantIdentifier id)
        => query.Where(x => x.ParticipantScheme == id.Scheme && x.ParticipantValue == id.Value);

    public static IQueryable<ServiceMetadataRow> Of(this IQueryable<ServiceMetadataRow> query, ParticipantIdentifier id)
        => query.Where(x => x.ParticipantScheme == id.Scheme && x.ParticipantValue == id.Value);

    public static IQueryable<ServiceMetadataRow> Of(this IQueryable<ServiceMetadataRow> query, DocumentTypeIdentifier id)
        => query.Where(x => x.DocumentTypeScheme == id.Scheme && x.DocumentTypeValue == id.Value);

    public static IQueryable<RedirectRow> Of(this IQueryable<RedirectRow> query, ParticipantIdentifier id)
        => query.Where(x => x.ParticipantScheme == id.Scheme && x.ParticipantValue == id.Value);

    public static IQueryable<RedirectRow> Of(this IQueryable<RedirectRow> query, DocumentTypeIdentifier id)
        => query.Where(x => x.DocumentTypeScheme == id.Scheme && x.DocumentTypeValue == id.Value);

    public static IQueryable<EndpointRow> Of(this IQueryable<EndpointRow> query, ParticipantIdentifier id)
        => query.Where(x => x.ParticipantScheme == id.Scheme && x.ParticipantValue == id.Value);
}
