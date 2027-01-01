// Xena.Smp - .NET port of phoss-SMP (https://github.com/phax/phoss-smp). Copyright 2026-2027 Jakub Vrbata.
// Keeps the data of phoss-SMP and of its library ph-oton, Copyright Philip Helger and contributors.
// Licensed under the Apache License, Version 2.0 (see LICENSE).

using Microsoft.EntityFrameworkCore;
using Xena.Smp.Audit;
using Xena.Smp.Data.Entities;

namespace Xena.Smp.Data.Managers;

/// <summary>The kind of the system message.</summary>
public enum SystemMessageType
{
    /// <summary>An information (<c>i</c>).</summary>
    Info,

    /// <summary>A warning (<c>w</c>).</summary>
    Warning,

    /// <summary>An error (<c>e</c>).</summary>
    Error,

    /// <summary>A success (<c>s</c>).</summary>
    Success,
}

/// <summary>The message that the administrators show to everybody, on the login page too.</summary>
/// <param name="Type">The kind.</param>
/// <param name="Message">The text; <c>null</c> = there is none.</param>
/// <param name="LastUpdate">When it was changed.</param>
public sealed record SmpSystemMessage(SystemMessageType Type, string? Message, DateTimeOffset? LastUpdate);

/// <summary>Reads and changes the system message (<c>smp_sys_message</c>, which has at most one row).</summary>
public sealed class SystemMessageManager(SmpManagerServices services)
{
    /// <summary>The message.</summary>
    public async Task<SmpSystemMessage> GetAsync(CancellationToken cancellationToken = default)
    {
        await using var db = await services.CreateContextAsync(cancellationToken);
        var row = await db.SysMessages.AsNoTracking().OrderBy(x => x.Id).FirstOrDefaultAsync(cancellationToken);
        return row is null ? new SmpSystemMessage(SystemMessageType.Info, null, null) : new SmpSystemMessage(FromId(row.MessageType), string.IsNullOrEmpty(row.Message) ? null : row.Message, row.LastUpdate);
    }

    /// <summary>Changes the message. Returns whether anything changed.</summary>
    public async Task<bool> SetAsync(SystemMessageType type, string? message, CancellationToken cancellationToken = default)
    {
        message = string.IsNullOrWhiteSpace(message) ? null : message.Trim();
        var id = GetId(type);
        await using (var db = await services.CreateContextAsync(cancellationToken))
        {
            await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

            // two nodes must not both add the row
            await db.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock({SmpClusterLock.SystemMessage})", cancellationToken);
            var row = await db.SysMessages.OrderBy(x => x.Id).FirstOrDefaultAsync(cancellationToken);
            if (row is null)
            {
                row = new SysMessageRow { MessageType = GetId(SystemMessageType.Info) };
                db.SysMessages.Add(row);
            }

            if (row.MessageType == id && (row.Message ?? string.Empty) == (message ?? string.Empty))
            {
                return false;
            }

            row.MessageType = id;
            row.Message = message;
            row.LastUpdate = services.UtcNow;
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(CancellationToken.None);
        }

        await services.Auditor.AuditAsync(AuditActionType.Execute, true, "update-system-message", id, message);
        return true;
    }

    private static string GetId(SystemMessageType type) => type switch
    {
        SystemMessageType.Warning => "w",
        SystemMessageType.Error => "e",
        SystemMessageType.Success => "s",
        _ => "i",
    };

    private static SystemMessageType FromId(string id) => id switch
    {
        "w" => SystemMessageType.Warning,
        "e" => SystemMessageType.Error,
        "s" => SystemMessageType.Success,
        _ => SystemMessageType.Info,
    };
}
