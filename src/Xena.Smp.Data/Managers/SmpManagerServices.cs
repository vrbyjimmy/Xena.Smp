// Xena.Smp - .NET port of phoss-SMP (https://github.com/phax/phoss-smp). Copyright 2026 Jakub Vrbata.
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
    IRegistrationHook registrationHook,
    IEnumerable<ISmpChangeListener> listeners,
    ILogger<SmpManagerServices> logger)
{
    private readonly ISmpChangeListener[] _listeners = [.. listeners];

    /// <summary>The audit trail.</summary>
    public ISmpAuditor Auditor => auditor;

    /// <summary>The registration in the SML.</summary>
    public IRegistrationHook RegistrationHook => registrationHook;

    /// <summary>The current time (UTC).</summary>
    public DateTimeOffset UtcNow => timeProvider.GetUtcNow();

    /// <summary>The logger of the managers.</summary>
    public ILogger Logger => logger;

    /// <summary>A new context.</summary>
    public Task<SmpDbContext> CreateContextAsync(CancellationToken cancellationToken) => contextFactory.CreateDbContextAsync(cancellationToken);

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
    /// Sets the last modification of a service group. The update also locks its row, so that changes of one service
    /// group wait for each other. Returns whether the service group exists.
    /// </summary>
    public async Task<bool> TouchServiceGroupAsync(SmpDbContext db, ParticipantIdentifier participantId, CancellationToken cancellationToken)
    {
        var now = UtcNow;
        return await db.ServiceGroups.Of(participantId)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.LastModified, now), cancellationToken) > 0;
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
