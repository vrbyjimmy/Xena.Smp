// Xena.Smp - .NET port of phoss-SMP (https://github.com/phax/phoss-smp). Copyright 2026-2027 Jakub Vrbata.
// Licensed under the Apache License, Version 2.0 (see LICENSE).

using Microsoft.EntityFrameworkCore;
using Xena.Smp.Data.Entities;
using Xena.Smp.Data.Security;

namespace Xena.Smp.Data.Managers;

/// <summary>A login of the administration that has not ended.</summary>
public sealed record SmpAdminSession(string Id, string UserId, string UserName, DateTimeOffset Login, DateTimeOffset LastAccess, string? Address, string? UserAgent);

/// <summary>The logins of the administration, on all nodes.</summary>
public sealed class AdminSessionManager(SmpManagerServices services)
{
    // one write for each click would be too many
    private static readonly TimeSpan AccessPrecision = TimeSpan.FromMinutes(1);

    /// <summary>Keeps a new login; returns its ID. Forgets those that were last used before <paramref name="expired"/>.</summary>
    public async Task<string> CreateAsync(SmpUser user, string? address, string? userAgent, DateTimeOffset expired, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(user);
        await using var db = await services.CreateContextAsync(cancellationToken);
        await db.AdminSessions.Where(s => s.LastAccessDateTime < expired).ExecuteDeleteAsync(cancellationToken);
        var row = new AdminSessionRow
        {
            Id = Guid.NewGuid().ToString(),
            UserId = user.Id,
            Stamp = user.SecurityStamp,
            LoginDateTime = services.UtcNow,
            LastAccessDateTime = services.UtcNow,
            Address = Cut(address, 64),
            UserAgent = Cut(userAgent, 255),
        };
        db.AdminSessions.Add(row);
        await db.SaveChangesAsync(cancellationToken);
        return row.Id;
    }

    /// <summary>Whether the login has not been ended. Remembers that it is used.</summary>
    public async Task<bool> TouchAsync(string id, CancellationToken cancellationToken = default)
    {
        await using var db = await services.CreateContextAsync(cancellationToken);
        if (await db.AdminSessions.Where(s => s.Id == id).Select(s => (DateTimeOffset?)s.LastAccessDateTime).FirstOrDefaultAsync(cancellationToken) is not { } last)
        {
            return false;
        }

        var now = services.UtcNow;
        if (now - last >= AccessPrecision)
        {
            await db.AdminSessions.Where(s => s.Id == id).ExecuteUpdateAsync(s => s.SetProperty(x => x.LastAccessDateTime, now), cancellationToken);
        }

        return true;
    }

    /// <summary>The login goes on after a change of its user.</summary>
    public async Task RenewAsync(string id, SmpUser user, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(user);
        var stamp = user.SecurityStamp;
        await using var db = await services.CreateContextAsync(cancellationToken);
        await db.AdminSessions.Where(s => s.Id == id).ExecuteUpdateAsync(s => s.SetProperty(x => x.Stamp, stamp), cancellationToken);
    }

    /// <summary>Ends a login. Returns the ID of its user, or <c>null</c> when it has ended already.</summary>
    public async Task<string?> EndAsync(string id, CancellationToken cancellationToken = default)
    {
        await using var db = await services.CreateContextAsync(cancellationToken);
        var userId = await db.AdminSessions.Where(s => s.Id == id).Select(s => s.UserId).FirstOrDefaultAsync(cancellationToken);
        return userId is not null && await db.AdminSessions.Where(s => s.Id == id).ExecuteDeleteAsync(cancellationToken) > 0 ? userId : null;
    }

    /// <summary>The logins used since <paramref name="usedSince"/> and begun since <paramref name="begunSince"/>, the last used first.</summary>
    public async Task<IReadOnlyList<SmpAdminSession>> GetAllAsync(DateTimeOffset usedSince, DateTimeOffset begunSince, CancellationToken cancellationToken = default)
    {
        await using var db = await services.CreateContextAsync(cancellationToken);
        var rows = await db.AdminSessions.AsNoTracking().Where(s => s.LastAccessDateTime >= usedSince && s.LoginDateTime > begunSince)
            .OrderByDescending(s => s.LastAccessDateTime).ThenBy(s => s.Id).ToListAsync(cancellationToken);
        var ids = rows.Select(r => r.UserId).Distinct().ToList();

        // a change of the password or a disabled user has ended the others
        var users = await db.Users.AsNoTracking().Where(u => ids.Contains(u.Id) && u.DeletionDateTime == null && !u.Disabled).ToDictionaryAsync(u => u.Id, StringComparer.Ordinal, cancellationToken);
        return [.. rows.Where(r => users.TryGetValue(r.UserId, out var u) && u.SecurityStamp == r.Stamp)
            .Select(r => new SmpAdminSession(r.Id, r.UserId, users[r.UserId].UserName, r.LoginDateTime, r.LastAccessDateTime, r.Address, r.UserAgent))];
    }

    private static string? Cut(string? text, int length)
    {
        // PostgreSQL has no character 0
        text = text?.Replace("\0", string.Empty, StringComparison.Ordinal);
        return string.IsNullOrWhiteSpace(text) ? null : text.Length <= length ? text : text[..length];
    }
}
