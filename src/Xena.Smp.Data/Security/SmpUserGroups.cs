// Xena.Smp - .NET port of phoss-SMP (https://github.com/phax/phoss-smp). Copyright 2026-2027 Jakub Vrbata.
// Keeps the data of phoss-SMP and of its library ph-oton, Copyright Philip Helger and contributors.
// Licensed under the Apache License, Version 2.0 (see LICENSE).

using Microsoft.EntityFrameworkCore;
using Xena.Smp.Data.Entities;
using Xena.Smp.Data.Managers;

namespace Xena.Smp.Data.Security;

/// <summary>
/// The user groups (<c>smp_secusergroup</c>), which give their roles to their users. Creates the predefined roles and
/// groups of phoss-SMP (<c>SMPSecurity</c>).
/// </summary>
public sealed class SmpUserGroups(SmpManagerServices services, ICurrentUserProvider currentUser)
{
    /// <summary>The ID of the user group of the administrators.</summary>
    public const string AdministratorsId = "ugadmin";

    /// <summary>The key of the lock under which users, user groups and roles are changed ("XSMPS").</summary>
    private const long SecurityLock = 0x58534D5053;

    private static readonly (string Id, string Name)[] PredefinedRoles =
    [
        (SmpRoles.AdministratorId, SmpRoles.Administrator),
        (SmpRoles.ConfigId, SmpRoles.Config),
        (SmpRoles.WritableRestApiId, SmpRoles.WritableRestApi),
    ];

    private static readonly (string Id, string Name, string[] RoleIds)[] PredefinedGroups =
    [
        (AdministratorsId, "Administrators", [SmpRoles.AdministratorId, SmpRoles.ConfigId, SmpRoles.WritableRestApiId]),
        ("ugconfig", "Config user", [SmpRoles.ConfigId]),
        ("ugwritablerestapi", "Writable REST API users", [SmpRoles.WritableRestApiId]),
    ];

    /// <summary>
    /// Creates the predefined roles and user groups that are missing, and gives the groups their roles. Safe when
    /// several nodes start at once.
    /// </summary>
    public async Task CreatePredefinedAsync(CancellationToken cancellationToken = default)
    {
        await using var db = await services.CreateContextAsync(cancellationToken);
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await LockAsync(db, cancellationToken);
        var userId = GetCurrentUserId(currentUser);
        var roleIds = await db.Roles.Select(r => r.Id).ToListAsync(cancellationToken);
        db.Roles.AddRange(PredefinedRoles.Where(r => !roleIds.Contains(r.Id))
            .Select(r => new SmpRole(r.Name) { Id = r.Id, CreationDateTime = services.UtcNow, CreationUserId = userId }));

        var ids = PredefinedGroups.Select(g => g.Id).ToArray();
        var groups = await db.UserGroups.Where(g => ids.Contains(g.Id)).ToDictionaryAsync(g => g.Id, cancellationToken);
        foreach (var (id, name, roles) in PredefinedGroups)
        {
            if (!groups.TryGetValue(id, out var group))
            {
                group = new UserGroupRow { Id = id, Name = name, CreationDateTime = services.UtcNow, CreationUserId = userId };
                db.UserGroups.Add(group);
            }

            var current = SmpAttributes.ParseIds(group.RoleIds);
            if (roles.Except(current, StringComparer.Ordinal).Any())
            {
                group.RoleIds = SmpAttributes.IdsToString([.. current.Union(roles, StringComparer.Ordinal)]);
            }
        }

        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(CancellationToken.None);
    }

    /// <summary>The IDs of the roles the user has through its groups. The names of roles can be changed, their IDs not.</summary>
    public async Task<IReadOnlySet<string>> GetRoleIdsAsync(string userId, CancellationToken cancellationToken = default)
    {
        await using var db = await services.CreateContextAsync(cancellationToken);
        return await GetRoleIdsAsync(db, userId, cancellationToken);
    }

    /// <summary>The roles that every start gives to a predefined group again; empty for any other group.</summary>
    internal static IReadOnlyList<string> GetPredefinedRoleIds(string groupId) => PredefinedGroups.FirstOrDefault(g => g.Id == groupId).RoleIds ?? [];

    /// <summary>
    /// Whether somebody can administer the SMP: a user with a password that is not disabled and has the roles
    /// <see cref="SmpRoles.Administrator"/> and <see cref="SmpRoles.Config"/>. No change may take the last one away.
    /// </summary>
    internal static async Task<bool> HasUsableAdministratorAsync(SmpDbContext db, CancellationToken cancellationToken)
    {
        var groups = await db.UserGroups.AsNoTracking().Where(g => g.DeletionDateTime == null && g.UserIds != null && g.RoleIds != null).ToListAsync(cancellationToken);
        HashSet<string> UsersWith(string roleId) => groups.Where(g => SmpAttributes.ParseIds(g.RoleIds).Contains(roleId, StringComparer.Ordinal))
            .SelectMany(g => SmpAttributes.ParseIds(g.UserIds)).ToHashSet(StringComparer.Ordinal);
        var ids = UsersWith(SmpRoles.AdministratorId);
        ids.IntersectWith(UsersWith(SmpRoles.ConfigId));
        var candidates = ids.ToArray();
        return await db.Users.AnyAsync(u => candidates.Contains(u.Id) && u.DeletionDateTime == null && !u.Disabled && u.PasswordHashValue != "", cancellationToken);
    }

    /// <summary>
    /// Lets the transaction be the only one that changes users, user groups and roles. The database can not keep login
    /// names unique, and the groups hold their users as text.
    /// </summary>
    internal static Task LockAsync(SmpDbContext db, CancellationToken cancellationToken)
        => db.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock({SecurityLock})", cancellationToken);

    /// <summary>The ID of the current user for the columns that name who changed something.</summary>
    internal static string GetCurrentUserId(ICurrentUserProvider currentUser)
        => currentUser.CurrentUserId is { Length: > 0 and <= 45 } id ? id : SmpDbAuditor.SystemUserId;

    /// <summary>The role of the name, or <c>null</c>: the one with the same case first.</summary>
    internal static async Task<SmpRole?> FindRoleAsync(SmpDbContext db, string name, CancellationToken cancellationToken)
    {
        if (name.Equals(SmpRoles.Administrator, StringComparison.OrdinalIgnoreCase))
        {
            // no other role of the name makes an administrator
            return await db.Roles.AsNoTracking().SingleOrDefaultAsync(r => r.Id == SmpRoles.AdministratorId && r.DeletionDateTime == null, cancellationToken);
        }

        var roles = await db.Roles.AsNoTracking().Where(r => r.DeletionDateTime == null && (r.Name == name || r.Name.ToLower() == EF.Parameter(name).ToLower())).OrderBy(r => r.Id).ToListAsync(cancellationToken);
        return roles.Find(r => r.Name == name) ?? roles.FirstOrDefault();
    }

    /// <summary>The user groups that are not deleted and have the user.</summary>
    internal static async Task<List<UserGroupRow>> GetGroupsOfUserAsync(IQueryable<UserGroupRow> groups, string userId, CancellationToken cancellationToken)
    {
        // the database leaves out most groups; the JSON decides
        var rows = await groups.Where(g => g.DeletionDateTime == null && g.UserIds != null && g.UserIds.Contains(userId)).ToListAsync(cancellationToken);
        return rows.FindAll(g => SmpAttributes.ParseIds(g.UserIds).Contains(userId, StringComparer.Ordinal));
    }

    /// <summary>The IDs of the roles the user has through its groups; deleted roles may be among them.</summary>
    internal static async Task<HashSet<string>> GetRoleIdsAsync(SmpDbContext db, string userId, CancellationToken cancellationToken)
        => (await GetGroupsOfUserAsync(db.UserGroups.AsNoTracking(), userId, cancellationToken))
            .SelectMany(g => SmpAttributes.ParseIds(g.RoleIds)).ToHashSet(StringComparer.Ordinal);

    /// <summary>
    /// Adds the user to the group that stands for the role: "Administrators" for <see cref="SmpRoles.Administrator"/>,
    /// else a group that has this role alone, a predefined one first, so that the user gets no other one with it. Returns whether there is one.
    /// </summary>
    internal static async Task<bool> AddToRoleAsync(SmpDbContext db, string userId, SmpRole role, DateTimeOffset now, string changedBy, CancellationToken cancellationToken)
    {
        var groups = await db.UserGroups.Where(g => g.DeletionDateTime == null).OrderBy(g => g.Id).ToListAsync(cancellationToken);
        var group = role.Id == SmpRoles.AdministratorId
            ? groups.Find(g => g.Id == AdministratorsId && SmpAttributes.ParseIds(g.RoleIds).Contains(role.Id, StringComparer.Ordinal))
            : groups.Where(g => SmpAttributes.ParseIds(g.RoleIds) is [var only] && only == role.Id)
                .OrderBy(g => PredefinedGroups.Any(p => p.Id == g.Id) ? 0 : 1).FirstOrDefault();
        if (group is null)
        {
            return false;
        }

        var users = SmpAttributes.ParseIds(group.UserIds);
        if (!users.Contains(userId, StringComparer.Ordinal))
        {
            users.Add(userId);
            SetUsers(group, users, now, changedBy);
        }

        return true;
    }

    /// <summary>Takes the user out of every group that has the role; it loses the other roles of these groups too.</summary>
    internal static async Task RemoveFromRoleAsync(SmpDbContext db, string userId, SmpRole role, DateTimeOffset now, string changedBy, CancellationToken cancellationToken)
    {
        foreach (var group in await GetGroupsOfUserAsync(db.UserGroups, userId, cancellationToken))
        {
            if (SmpAttributes.ParseIds(group.RoleIds).Contains(role.Id, StringComparer.Ordinal))
            {
                SetUsers(group, SmpAttributes.ParseIds(group.UserIds).FindAll(id => id != userId), now, changedBy);
            }
        }
    }

    internal static void SetUsers(UserGroupRow group, List<string> users, DateTimeOffset now, string changedBy)
    {
        group.UserIds = SmpAttributes.IdsToString(users);
        group.LastModificationDateTime = now;
        group.LastModificationUserId = changedBy;
    }
}
