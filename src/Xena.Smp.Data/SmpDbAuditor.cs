// Xena.Smp - .NET port of phoss-SMP (https://github.com/phax/phoss-smp). Copyright 2026-2027 Jakub Vrbata.
// Ports the JDBC managers of phoss-smp-backend-sql, Copyright Philip Helger and contributors.
// Licensed under the Apache License, Version 2.0 (see LICENSE).

using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Xena.Smp.Audit;
using Xena.Smp.Data.Entities;
using Xena.Smp.Extensions;

namespace Xena.Smp.Data;

/// <summary>Names the user whose actions are audited.</summary>
public interface ICurrentUserProvider
{
    /// <summary>The ID of the current user, or <c>null</c> outside of a login.</summary>
    string? CurrentUserId { get; }
}

/// <summary>A provider without a user; the audit then names <c>$system$</c>.</summary>
public sealed class NoCurrentUserProvider : ICurrentUserProvider
{
    /// <inheritdoc/>
    public string? CurrentUserId => null;
}

/// <summary>
/// Writes the audit trail to <c>smp_audit</c> in the format of phoss-SMP: the action is the JSON object
/// <c>{"objecttype":[arguments]}</c>. It uses a connection of its own, so that failures are recorded as well.
/// </summary>
public sealed partial class SmpDbAuditor(
    IDbContextFactory<SmpDbContext> contextFactory,
    ICurrentUserProvider currentUser,
    TimeProvider timeProvider,
    ILogger<SmpDbAuditor> logger) : ISmpAuditor
{
    /// <summary>The user ID of actions without a login.</summary>
    public const string SystemUserId = "$system$";

    /// <inheritdoc/>
    public async Task AuditAsync(AuditActionType type, bool success, string objectType, params object?[] args)
    {
        try
        {
            var userId = currentUser.CurrentUserId ?? SystemUserId;
            await using var db = await contextFactory.CreateDbContextAsync();
            db.AuditItems.Add(new AuditRow
            {
                DateTime = timeProvider.GetUtcNow(),
                UserId = userId.Length > 45 ? userId[..45] : userId,
                ActionType = GetId(type),
                Success = success,
                Action = CreateAction(objectType, args),
            });
            await db.SaveChangesAsync();
        }
        catch (Exception ex) when (ex is DbUpdateException or Npgsql.NpgsqlException or InvalidOperationException)
        {
            // the audited change itself is done, it must not fail because of its audit
            LogFailed(ex, objectType);
        }
    }

    /// <summary>The text of an action: <c>{"objecttype":[arguments]}</c>.</summary>
    public static string CreateAction(string objectType, params object?[] args)
    {
        var data = new JsonArray();
        foreach (var arg in args)
        {
            // PostgreSQL text can not hold NUL
            data.Add(arg switch
            {
                null => null,
                bool b => JsonValue.Create(b),
                int i => JsonValue.Create(i),
                long l => JsonValue.Create(l),
                IFormattable f => JsonValue.Create(f.ToString(null, System.Globalization.CultureInfo.InvariantCulture)),
                _ => JsonValue.Create(arg.ToString()?.Replace("\0", string.Empty, StringComparison.Ordinal)),
            });
        }

        return new JsonObject { [objectType] = data }.ToJsonString(SmpJson.Options);
    }

    private static string GetId(AuditActionType type) => type switch
    {
        AuditActionType.Create => "create",
        AuditActionType.Modify => "modify",
        AuditActionType.Delete => "delete",
        AuditActionType.Undelete => "undelete",
        _ => "execute",
    };

    [LoggerMessage(Level = LogLevel.Error, Message = "Failed to write the audit of {ObjectType}")]
    private partial void LogFailed(Exception exception, string objectType);
}
