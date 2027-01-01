// Xena.Smp - .NET port of phoss-SMP (https://github.com/phax/phoss-smp). Copyright 2026-2027 Jakub Vrbata.
// Keeps the data of phoss-SMP and of its library ph-oton, Copyright Philip Helger and contributors.
// Licensed under the Apache License, Version 2.0 (see LICENSE).

using Microsoft.EntityFrameworkCore;
using Xena.Smp.Data.Entities;
using Xena.Smp.Data.Security;
using Xena.Smp.Paging;

namespace Xena.Smp.Data.Managers;

/// <summary>The two-factor login of a user, without its secret.</summary>
/// <param name="Enabled">Whether it is asked for; else the user has started its setup but not confirmed it.</param>
/// <param name="RegistrationDateTime">When its setup was started.</param>
/// <param name="ConfirmationDateTime">When it was confirmed.</param>
/// <param name="RecoveryCodeCount">The number of unused recovery codes.</param>
public sealed record SmpTwoFactorInfo(bool Enabled, DateTimeOffset RegistrationDateTime, DateTimeOffset? ConfirmationDateTime, int RecoveryCodeCount);

/// <summary>A user with what the other tables say about it.</summary>
/// <param name="User">The user.</param>
/// <param name="GroupIds">The IDs of its user groups.</param>
/// <param name="TwoFactor">Its two-factor login, or <c>null</c>.</param>
public sealed record SmpUserInfo(SmpUser User, IReadOnlyList<string> GroupIds, SmpTwoFactorInfo? TwoFactor);

/// <summary>Lists the users for the administration. They are changed by <see cref="SmpUserManager"/>.</summary>
public sealed class UserDirectory(SmpManagerServices services)
{
    /// <summary>A page of the users, by login name; the search looks into login name, e-mail address and names.</summary>
    public async Task<PagedResult<SmpUserInfo>> GetPageAsync(string? search, PagingSpec paging, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(paging);
        await using var db = await services.CreateContextAsync(cancellationToken);
        var query = db.Users.AsNoTracking().Where(u => u.DeletionDateTime == null);
        if (!string.IsNullOrWhiteSpace(search))
        {
            var text = search.Trim();
            query = query.Where(u => u.UserName.ToLower().Contains(EF.Parameter(text).ToLower())
                || (u.Email != null && u.Email.ToLower().Contains(EF.Parameter(text).ToLower()))
                || ((u.FirstName ?? "") + " " + (u.LastName ?? "")).ToLower().Contains(EF.Parameter(text).ToLower()));
        }

        var count = await query.LongCountAsync(cancellationToken);
        var users = paging.IsEmptyPage ? []
            : await query.OrderBy(u => u.UserName).ThenBy(u => u.Id).Skip(paging.Skip).Take(paging.Take).ToListAsync(cancellationToken);
        return new PagedResult<SmpUserInfo>(await CompleteAsync(db, users, cancellationToken), count);
    }

    /// <summary>The user of the ID, or <c>null</c>.</summary>
    public async Task<SmpUserInfo?> GetAsync(string id, CancellationToken cancellationToken = default)
    {
        await using var db = await services.CreateContextAsync(cancellationToken);
        var users = await db.Users.AsNoTracking().Where(u => u.Id == id && u.DeletionDateTime == null).ToListAsync(cancellationToken);
        return (await CompleteAsync(db, users, cancellationToken)).SingleOrDefault();
    }

    /// <summary>The login names of the IDs, also of deleted users.</summary>
    public async Task<IReadOnlyDictionary<string, string>> GetNamesAsync(IEnumerable<string> ids, CancellationToken cancellationToken = default)
    {
        var wanted = ids.Distinct(StringComparer.Ordinal).ToArray();
        await using var db = await services.CreateContextAsync(cancellationToken);
        return await db.Users.Where(u => wanted.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.UserName, StringComparer.Ordinal, cancellationToken);
    }

    private static async Task<List<SmpUserInfo>> CompleteAsync(SmpDbContext db, List<SmpUser> users, CancellationToken cancellationToken)
    {
        if (users.Count == 0)
        {
            return [];
        }

        var ids = users.ConvertAll(u => u.Id);
        var groups = (await db.UserGroups.AsNoTracking().Where(g => g.DeletionDateTime == null && g.UserIds != null).OrderBy(g => g.Id).ToListAsync(cancellationToken))
            .ConvertAll(g => (g.Id, UserIds: SmpAttributes.ParseIds(g.UserIds).ToHashSet(StringComparer.Ordinal)));
        var totps = await db.UserTotps.AsNoTracking().Where(t => ids.Contains(t.UserId))
            .Select(t => new { t.UserId, t.Enabled, t.RegistrationDateTime, t.ConfirmationDateTime, t.RecoveryCodes }).ToDictionaryAsync(t => t.UserId, cancellationToken);
        return users.ConvertAll(u => new SmpUserInfo(
            u,
            [.. groups.Where(g => g.UserIds.Contains(u.Id)).Select(g => g.Id)],
            totps.TryGetValue(u.Id, out var t)
                ? new SmpTwoFactorInfo(t.Enabled, t.RegistrationDateTime, t.ConfirmationDateTime, SmpUserStore.SplitCodes(t.RecoveryCodes).Count)
                : null));
    }
}
