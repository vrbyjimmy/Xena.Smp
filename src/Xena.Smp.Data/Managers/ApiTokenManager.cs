// Xena.Smp - .NET port of phoss-SMP (https://github.com/phax/phoss-smp). Copyright 2026-2027 Jakub Vrbata.
// Licensed under the Apache License, Version 2.0 (see LICENSE).

using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Xena.Smp.Audit;
using Xena.Smp.Data.Entities;
using Xena.Smp.Data.Security;
using Xena.Smp.Extensions;
using Xena.Smp.Paging;

namespace Xena.Smp.Data.Managers;

/// <summary>An API token of a user, without its secret.</summary>
public sealed record SmpApiToken(
    string Id,
    string UserId,
    string? Description,
    DateTimeOffset? CreationDateTime,
    DateTimeOffset? NotBeforeDateTime,
    DateTimeOffset? ExpirationDateTime,
    DateTimeOffset? LastUsedDateTime,
    DateTimeOffset? RevocationDateTime)
{
    /// <summary>How much the clocks of the nodes may differ: a new token is valid at once on all of them.</summary>
    public static readonly TimeSpan ClockSkew = TimeSpan.FromMinutes(1);

    /// <summary>Whether the token was revoked; the time is not always known.</summary>
    public bool Revoked { get; init; }

    /// <summary>Whether the token can be used at the time.</summary>
    public bool IsValidAt(DateTimeOffset now)
        => !Revoked && NotBeforeDateTime is { } start && start <= now + ClockSkew && (ExpirationDateTime is null || ExpirationDateTime > now);
}

/// <summary>
/// The API tokens of the users (<c>smp_secusertoken</c>), used as Bearer tokens of the REST API. Only the SHA-256 hash
/// of a new token is stored: the token itself is shown once, when it is created. Tokens made by phoss-SMP, which stores
/// the token itself, go on working.
/// </summary>
public sealed class ApiTokenManager(SmpManagerServices services, ICurrentUserProvider currentUser)
{
    /// <summary>The start of every token, so that a leaked one can be recognized by secret scanners.</summary>
    public const string TokenPrefix = "xsmp_";

    /// <summary>The last use is written at most this often per token.</summary>
    public static readonly TimeSpan LastUsedResolution = TimeSpan.FromMinutes(1);

    /// <summary>Creates a token of the user; returns it with the token text, which can not be read again.</summary>
    /// <exception cref="SmpNotFoundException">The user does not exist.</exception>
    public async Task<(SmpApiToken Token, string Secret)> CreateAsync(
        string userId,
        string? description = null,
        DateTimeOffset? expirationDateTime = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(userId);
        var secret = TokenPrefix + Base64Url(RandomNumberGenerator.GetBytes(32));
        var now = services.UtcNow;
        var row = new UserTokenRow
        {
            Id = Guid.CreateVersion7().ToString(),
            UserId = userId,
            AccessTokens = SmpAccessTokens.Create(secret, now, expirationDateTime, services.TimeZone),
            Description = string.IsNullOrWhiteSpace(description) ? null : description.Trim(),
            CreationDateTime = now,
            CreationUserId = SmpUserGroups.GetCurrentUserId(currentUser),
        };
        try
        {
            await using var db = await services.CreateContextAsync(cancellationToken);
            if (!await db.Users.AnyAsync(u => u.Id == userId && u.DeletionDateTime == null, cancellationToken))
            {
                throw new SmpNotFoundException($"The user '{userId}' does not exist");
            }

            db.UserTokens.Add(row);
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (Exception ex) when (ex is not SmpServerException and not OperationCanceledException)
        {
            await services.Auditor.AuditAsync(AuditActionType.Create, false, AuditObjectTypes.ApiToken, row.Id, userId);
            throw new SmpInternalErrorException("Failed to create the API token", ex);
        }

        await services.Auditor.AuditAsync(AuditActionType.Create, true, AuditObjectTypes.ApiToken, row.Id, userId, row.Description);
        return (ToDomain(row), secret);
    }

    /// <summary>Revokes a token; it stays listed. Returns whether it was not revoked before.</summary>
    public async Task<bool> RevokeAsync(string id, CancellationToken cancellationToken = default)
    {
        var changed = await ChangeAsync(
            id,
            row =>
            {
                var userId = SmpUserGroups.GetCurrentUserId(currentUser);
                if (SmpAccessTokens.Revoke(row.AccessTokens, userId, services.UtcNow, "Revoked", services.TimeZone) is not { } revoked)
                {
                    return false;
                }

                row.AccessTokens = revoked;
                row.LastModificationDateTime = services.UtcNow;
                row.LastModificationUserId = userId;
                return true;
            },
            cancellationToken);
        await services.Auditor.AuditAsync(AuditActionType.Modify, changed, AuditObjectTypes.ApiToken, "revoke-access-token", id);
        return changed;
    }

    /// <summary>Marks a token as deleted, as phoss-SMP does; it is not listed any more. Returns whether it was there.</summary>
    public async Task<bool> DeleteAsync(string id, CancellationToken cancellationToken = default)
    {
        var deleted = await ChangeAsync(
            id,
            row =>
            {
                row.DeletionDateTime = services.UtcNow;
                row.DeletionUserId = SmpUserGroups.GetCurrentUserId(currentUser);
                return true;
            },
            cancellationToken);
        await services.Auditor.AuditAsync(AuditActionType.Delete, deleted, AuditObjectTypes.ApiToken, id);
        return deleted;
    }

    /// <summary>A token, or <c>null</c>.</summary>
    public async Task<SmpApiToken?> GetAsync(string? id, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(id))
        {
            return null;
        }

        await using var db = await services.CreateContextAsync(cancellationToken);
        var row = await db.UserTokens.AsNoTracking().SingleOrDefaultAsync(t => t.Id == id && t.DeletionDateTime == null, cancellationToken);
        return row is null ? null : ToDomain(row);
    }

    /// <summary>All tokens of a user, the newest first.</summary>
    public async Task<IReadOnlyList<SmpApiToken>> GetAllOfUserAsync(string userId, CancellationToken cancellationToken = default)
    {
        await using var db = await services.CreateContextAsync(cancellationToken);
        var rows = await db.UserTokens.AsNoTracking().Where(t => t.UserId == userId && t.DeletionDateTime == null)
            .OrderByDescending(t => t.CreationDateTime).ThenByDescending(t => t.Id).ToListAsync(cancellationToken);
        return rows.ConvertAll(ToDomain);
    }

    /// <summary>A page of the tokens of all users, the newest first.</summary>
    public async Task<PagedResult<SmpApiToken>> GetPageAsync(PagingSpec paging, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(paging);
        await using var db = await services.CreateContextAsync(cancellationToken);

        // the tokens of deleted users are of no use
        var query = db.UserTokens.AsNoTracking().Where(t => t.DeletionDateTime == null && db.Users.Any(u => u.Id == t.UserId && u.DeletionDateTime == null));
        var count = await query.LongCountAsync(cancellationToken);
        var rows = paging.IsEmptyPage ? []
            : await query.OrderByDescending(t => t.CreationDateTime).ThenByDescending(t => t.Id).Skip(paging.Skip).Take(paging.Take).ToListAsync(cancellationToken);
        return new PagedResult<SmpApiToken>(rows.ConvertAll(ToDomain), count);
    }

    /// <summary>
    /// The valid token of the text (not revoked, not expired), or <c>null</c>. Notes its use, at most once per
    /// <see cref="LastUsedResolution"/>.
    /// </summary>
    public Task<SmpApiToken?> FindValidAsync(string? secret, CancellationToken cancellationToken = default) => FindValidAsync(secret, true, cancellationToken);

    /// <summary>The valid token of the text, or <c>null</c>; <paramref name="noteUse"/> is <c>false</c> on a read-only node.</summary>
    public async Task<SmpApiToken?> FindValidAsync(string? secret, bool noteUse, CancellationToken cancellationToken = default)
    {
        // a stored hash is no token
        if (string.IsNullOrEmpty(secret) || secret.Length > 200 || secret.Any(char.IsControl) || secret.StartsWith(SmpAccessTokens.HashMarker, StringComparison.Ordinal))
        {
            return null;
        }

        var hash = SmpAccessTokens.Hash(secret);
        var text = JsonSerializer.Serialize(secret, SmpJson.Options);
        await using var db = await services.CreateContextAsync(cancellationToken);

        // the database finds the text anywhere, which leaves out nearly all rows; the JSON decides
        var rows = await db.UserTokens.AsNoTracking()
            .Where(t => t.DeletionDateTime == null && t.AccessTokens != null && (t.AccessTokens.Contains(hash) || t.AccessTokens.Contains(text))).ToListAsync(cancellationToken);
        var now = services.UtcNow;
        var token = rows.Where(r => SmpAccessTokens.GetCurrent(r.AccessTokens, services.TimeZone) is { } current && SmpAccessTokens.IsOf(current.Token, secret))
            .Select(ToDomain).FirstOrDefault(t => t.IsValidAt(now));
        if (token is null || !noteUse || token.LastUsedDateTime > now - LastUsedResolution)
        {
            return token;
        }

        await NoteUseAsync(db, token.Id, now, cancellationToken);
        return token with { LastUsedDateTime = now };
    }

    private static async Task NoteUseAsync(SmpDbContext db, string id, DateTimeOffset now, CancellationToken cancellationToken)
    {
        // another call that has the row does the same or takes the token away: this one does not wait
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var rows = await db.UserTokens.FromSql($"SELECT * FROM smp_secusertoken WHERE id = {id} FOR UPDATE SKIP LOCKED").ToListAsync(cancellationToken);
        foreach (var row in rows)
        {
            row.Attributes = SmpAttributes.Set(row.Attributes, SmpAttributes.LastUsed, now.ToString("O", CultureInfo.InvariantCulture));
        }

        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(CancellationToken.None);
    }

    private static string Base64Url(byte[] bytes) => Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private SmpApiToken ToDomain(UserTokenRow row)
    {
        var current = SmpAccessTokens.GetCurrent(row.AccessTokens, services.TimeZone);
        DateTimeOffset? lastUsed = DateTimeOffset.TryParse(
            SmpAttributes.Get(row.Attributes, SmpAttributes.LastUsed), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var used) ? used : null;
        return new(row.Id, row.UserId, row.Description, row.CreationDateTime, current?.NotBefore, current?.NotAfter, lastUsed, current?.RevocationDateTime)
        {
            Revoked = current?.Revoked ?? false,
        };
    }

    /// <summary>Changes a token that is not deleted, one change at a time. Returns whether it is there and was changed.</summary>
    private async Task<bool> ChangeAsync(string id, Func<UserTokenRow, bool> change, CancellationToken cancellationToken)
    {
        await using var db = await services.CreateContextAsync(cancellationToken);
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var rows = await db.UserTokens.FromSql($"SELECT * FROM smp_secusertoken WHERE id = {id} AND deletedt IS NULL FOR UPDATE").ToListAsync(cancellationToken);
        if (rows.Count == 0 || !change(rows[0]))
        {
            return false;
        }

        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(CancellationToken.None);
        return true;
    }
}
