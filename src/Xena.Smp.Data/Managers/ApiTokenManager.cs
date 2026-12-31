// Xena.Smp - .NET port of phoss-SMP (https://github.com/phax/phoss-smp). Copyright 2026 Jakub Vrbata.
// Licensed under the Apache License, Version 2.0 (see LICENSE).

using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Xena.Smp.Audit;
using Xena.Smp.Data.Entities;

namespace Xena.Smp.Data.Managers;

/// <summary>The roles of the users.</summary>
public static class SmpRoles
{
    /// <summary>Administrators: manage Access Points, bulk changes, imports and exports of all service groups, users.</summary>
    public const string Administrator = "Administrator";
}

/// <summary>An API token of a user, without its secret.</summary>
public sealed record SmpApiToken(
    string Id,
    string UserId,
    string? Description,
    DateTimeOffset CreationDateTime,
    DateTimeOffset? ExpirationDateTime,
    DateTimeOffset? LastUsedDateTime,
    DateTimeOffset? RevocationDateTime)
{
    /// <summary>Whether the token can be used at the time.</summary>
    public bool IsValidAt(DateTimeOffset now) => RevocationDateTime is null && (ExpirationDateTime is null || ExpirationDateTime > now);
}

/// <summary>
/// The API tokens of the users (<c>smp_api_token</c>), used as Bearer tokens of the REST API. Only the SHA-256 hash of
/// a token is stored: the token itself is shown once, when it is created.
/// </summary>
public sealed class ApiTokenManager(SmpManagerServices services)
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
        var row = new ApiTokenRow
        {
            Id = Guid.CreateVersion7().ToString(),
            UserId = userId,
            TokenHash = Hash(secret),
            Description = string.IsNullOrWhiteSpace(description) ? null : description.Trim(),
            CreationDateTime = services.UtcNow,
            ExpirationDateTime = expirationDateTime,
        };
        try
        {
            await using var db = await services.CreateContextAsync(cancellationToken);
            if (!await db.Users.AnyAsync(u => u.Id == userId, cancellationToken))
            {
                throw new SmpNotFoundException($"The user '{userId}' does not exist");
            }

            db.ApiTokens.Add(row);
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (Exception ex) when (ex is not SmpServerException and not OperationCanceledException)
        {
            await services.Auditor.AuditAsync(AuditActionType.Create, false, AuditObjectTypes.ApiToken, row.Id, userId);
            throw ex is DbUpdateException update && update.IsForeignKeyViolation()
                ? new SmpNotFoundException($"The user '{userId}' does not exist")
                : new SmpInternalErrorException("Failed to create the API token", ex);
        }

        await services.Auditor.AuditAsync(AuditActionType.Create, true, AuditObjectTypes.ApiToken, row.Id, userId, row.Description);
        return (ToDomain(row), secret);
    }

    /// <summary>Revokes a token; it stays listed. Returns whether it was valid before.</summary>
    public async Task<bool> RevokeAsync(string id, CancellationToken cancellationToken = default)
    {
        await using var db = await services.CreateContextAsync(cancellationToken);
        var now = services.UtcNow;
        var changed = await db.ApiTokens.Where(t => t.Id == id && t.RevocationDateTime == null)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.RevocationDateTime, now), cancellationToken) > 0;
        await services.Auditor.AuditAsync(AuditActionType.Modify, changed, AuditObjectTypes.ApiToken, "revoke", id);
        return changed;
    }

    /// <summary>Deletes a token. Returns whether it was there.</summary>
    public async Task<bool> DeleteAsync(string id, CancellationToken cancellationToken = default)
    {
        await using var db = await services.CreateContextAsync(cancellationToken);
        var deleted = await db.ApiTokens.Where(t => t.Id == id).ExecuteDeleteAsync(cancellationToken) > 0;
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
        var row = await db.ApiTokens.AsNoTracking().SingleOrDefaultAsync(t => t.Id == id, cancellationToken);
        return row is null ? null : ToDomain(row);
    }

    /// <summary>All tokens of a user, the newest first.</summary>
    public async Task<IReadOnlyList<SmpApiToken>> GetAllOfUserAsync(string userId, CancellationToken cancellationToken = default)
    {
        await using var db = await services.CreateContextAsync(cancellationToken);
        var rows = await db.ApiTokens.AsNoTracking().Where(t => t.UserId == userId).OrderByDescending(t => t.CreationDateTime).ThenByDescending(t => t.Id)
            .ToListAsync(cancellationToken);
        return rows.ConvertAll(ToDomain);
    }

    /// <summary>
    /// The valid token of the text (not revoked, not expired), or <c>null</c>. Notes its use, at most once per
    /// <see cref="LastUsedResolution"/>.
    /// </summary>
    public async Task<SmpApiToken?> FindValidAsync(string? secret, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(secret) || secret.Length > 200)
        {
            return null;
        }

        var hash = Hash(secret);
        await using var db = await services.CreateContextAsync(cancellationToken);
        var row = await db.ApiTokens.AsNoTracking().SingleOrDefaultAsync(t => t.TokenHash == hash, cancellationToken);
        var now = services.UtcNow;
        if (row is null || !ToDomain(row).IsValidAt(now))
        {
            return null;
        }

        if (row.LastUsedDateTime is null || row.LastUsedDateTime < now - LastUsedResolution)
        {
            var before = now - LastUsedResolution;
            await db.ApiTokens.Where(t => t.Id == row.Id && (t.LastUsedDateTime == null || t.LastUsedDateTime < before))
                .ExecuteUpdateAsync(s => s.SetProperty(t => t.LastUsedDateTime, now), cancellationToken);
            row.LastUsedDateTime = now;
        }

        return ToDomain(row);
    }

    /// <summary>The stored hash of a token text: SHA-256, lower-case hex.</summary>
    public static string Hash(string secret) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(secret)));

    private static string Base64Url(byte[] bytes) => Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private static SmpApiToken ToDomain(ApiTokenRow row)
        => new(row.Id, row.UserId, row.Description, row.CreationDateTime, row.ExpirationDateTime, row.LastUsedDateTime, row.RevocationDateTime);
}
