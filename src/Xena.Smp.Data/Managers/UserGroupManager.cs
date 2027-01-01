// Xena.Smp - .NET port of phoss-SMP (https://github.com/phax/phoss-smp). Copyright 2026-2027 Jakub Vrbata.
// Keeps the data of phoss-SMP and of its library ph-oton, Copyright Philip Helger and contributors.
// Licensed under the Apache License, Version 2.0 (see LICENSE).

using Microsoft.EntityFrameworkCore;
using Xena.Smp.Audit;
using Xena.Smp.Data.Entities;
using Xena.Smp.Data.Security;

namespace Xena.Smp.Data.Managers;

/// <summary>A user group: its users have its roles.</summary>
/// <param name="Id">The ID.</param>
/// <param name="Name">The name.</param>
/// <param name="Description">A description.</param>
/// <param name="UserIds">The IDs of its users; deleted users may be among them.</param>
/// <param name="RoleIds">The IDs of its roles.</param>
/// <param name="PredefinedRoleIds">The roles it can not lose; a group that has such roles can not be deleted.</param>
public sealed record SmpUserGroup(
    string Id, string Name, string? Description, IReadOnlyList<string> UserIds, IReadOnlyList<string> RoleIds, IReadOnlyList<string> PredefinedRoleIds)
{
    /// <summary>Whether it is one of the groups that phoss-SMP and Xena.Smp create themselves.</summary>
    public bool IsPredefined => PredefinedRoleIds.Count > 0;

    /// <summary>The version of what a change of the group sets; its users do not count.</summary>
    public string Version => SmpRecordVersion.Of(RoleIds, Name, Description);
}

/// <summary>
/// Reads and changes the user groups (<c>smp_secusergroup</c>). The users of a group are changed with the user, see
/// <see cref="SmpUserManager.SetUserGroups"/>.
/// </summary>
public sealed class UserGroupManager(SmpManagerServices services, ICurrentUserProvider currentUser)
{
    /// <summary>All user groups, by name.</summary>
    public async Task<IReadOnlyList<SmpUserGroup>> GetAllAsync(CancellationToken cancellationToken = default)
    {
        await using var db = await services.CreateContextAsync(cancellationToken);
        return (await db.UserGroups.AsNoTracking().Where(g => g.DeletionDateTime == null).OrderBy(g => g.Name).ThenBy(g => g.Id).ToListAsync(cancellationToken)).ConvertAll(ToDomain);
    }

    /// <summary>The user group of the ID, or <c>null</c>.</summary>
    public async Task<SmpUserGroup?> GetAsync(string id, CancellationToken cancellationToken = default)
    {
        await using var db = await services.CreateContextAsync(cancellationToken);
        return await db.UserGroups.AsNoTracking().SingleOrDefaultAsync(g => g.Id == id && g.DeletionDateTime == null, cancellationToken) is { } row ? ToDomain(row) : null;
    }

    /// <summary>All roles, by name.</summary>
    public async Task<IReadOnlyList<SmpRole>> GetRolesAsync(CancellationToken cancellationToken = default)
    {
        await using var db = await services.CreateContextAsync(cancellationToken);
        return await db.Roles.AsNoTracking().Where(r => r.DeletionDateTime == null).OrderBy(r => r.Name).ThenBy(r => r.Id).ToListAsync(cancellationToken);
    }

    /// <summary>Creates a user group without users.</summary>
    /// <exception cref="SmpBadRequestException">The name or a role is invalid.</exception>
    /// <exception cref="SmpConflictException">Another group has the name.</exception>
    public async Task<SmpUserGroup> CreateAsync(string name, string? description, IReadOnlyCollection<string> roleIds, CancellationToken cancellationToken = default)
    {
        var row = new UserGroupRow { CreationDateTime = services.UtcNow, CreationUserId = SmpUserGroups.GetCurrentUserId(currentUser) };
        await ChangeAsync(
            AuditActionType.Create,
            row.Id,
            async (db, ct) =>
            {
                await SetAsync(db, row, name, description, roleIds, ct);
                db.UserGroups.Add(row);
            },
            cancellationToken);
        await services.Auditor.AuditAsync(AuditActionType.Create, true, AuditObjectTypes.UserGroup, row.Id, row.Name, row.Description, null, "custom");
        await AuditRolesAsync(row.Id, [], SmpAttributes.ParseIds(row.RoleIds));
        return ToDomain(row);
    }

    /// <summary>Changes a user group, if it still has this version. Returns it.</summary>
    /// <exception cref="SmpOutdatedException">It was changed since.</exception>
    /// <exception cref="SmpNotFoundException">There is no such group.</exception>
    /// <exception cref="SmpBadRequestException">The name or a role is invalid.</exception>
    /// <exception cref="SmpConflictException">
    /// Another group has the name, a predefined group would lose a predefined role, or nobody could administer the SMP any more.
    /// </exception>
    public async Task<SmpUserGroup> UpdateAsync(string id, string version, string name, string? description, IReadOnlyCollection<string> roleIds, CancellationToken cancellationToken = default)
    {
        UserGroupRow row = null!;
        List<string> oldRoleIds = [];
        await ChangeAsync(
            AuditActionType.Modify,
            id,
            async (db, ct) =>
            {
                row = await FindAsync(db, id, ct);
                SmpRecordVersion.Check(ToDomain(row).Version, version);
                oldRoleIds = SmpAttributes.ParseIds(row.RoleIds);
                if (SmpUserGroups.GetPredefinedRoleIds(id).Except(roleIds, StringComparer.Ordinal).FirstOrDefault() is { } missing)
                {
                    throw new SmpConflictException($"The predefined user group '{row.Name}' can not lose the role '{missing}'");
                }

                await SetAsync(db, row, name, description, roleIds, ct);
                row.LastModificationDateTime = services.UtcNow;
                row.LastModificationUserId = SmpUserGroups.GetCurrentUserId(currentUser);
            },
            cancellationToken);
        await services.Auditor.AuditAsync(AuditActionType.Modify, true, AuditObjectTypes.UserGroup, "set-all", id, row.Name, row.Description);
        await AuditRolesAsync(id, oldRoleIds, SmpAttributes.ParseIds(row.RoleIds));
        return ToDomain(row);
    }

    /// <summary>Marks a user group as deleted, as phoss-SMP does.</summary>
    /// <exception cref="SmpNotFoundException">There is no such group.</exception>
    /// <exception cref="SmpConflictException">It is predefined or has users.</exception>
    public async Task DeleteAsync(string id, CancellationToken cancellationToken = default)
    {
        await ChangeAsync(
            AuditActionType.Delete,
            id,
            async (db, ct) =>
            {
                var row = await FindAsync(db, id, ct);
                if (SmpUserGroups.GetPredefinedRoleIds(id).Count > 0)
                {
                    throw new SmpConflictException($"The predefined user group '{row.Name}' can not be deleted");
                }

                var userIds = SmpAttributes.ParseIds(row.UserIds).ToArray();
                if (await db.Users.AnyAsync(u => userIds.Contains(u.Id) && u.DeletionDateTime == null, ct))
                {
                    throw new SmpConflictException($"The user group '{row.Name}' has users and can not be deleted");
                }

                row.DeletionDateTime = services.UtcNow;
                row.DeletionUserId = SmpUserGroups.GetCurrentUserId(currentUser);
            },
            cancellationToken);
        await services.Auditor.AuditAsync(AuditActionType.Delete, true, AuditObjectTypes.UserGroup, id);
    }

    private static SmpUserGroup ToDomain(UserGroupRow row) => new(
        row.Id, row.Name, row.Description, SmpAttributes.ParseIds(row.UserIds), SmpAttributes.ParseIds(row.RoleIds), SmpUserGroups.GetPredefinedRoleIds(row.Id));

    private static async Task<UserGroupRow> FindAsync(SmpDbContext db, string id, CancellationToken cancellationToken)
        => await db.UserGroups.SingleOrDefaultAsync(g => g.Id == id && g.DeletionDateTime == null, cancellationToken)
            ?? throw new SmpNotFoundException($"The user group '{id}' does not exist");

    private static async Task SetAsync(SmpDbContext db, UserGroupRow row, string name, string? description, IReadOnlyCollection<string> roleIds, CancellationToken cancellationToken)
    {
        name = name.Trim();
        if (name.Length is 0 or > 255 || name.Any(char.IsControl) || description?.Contains('\0', StringComparison.Ordinal) == true)
        {
            throw new SmpBadRequestException("The name of a user group must have 1 to 255 characters, and no control characters");
        }

        if (await db.UserGroups.AnyAsync(g => g.Id != row.Id && g.DeletionDateTime == null && g.Name.ToLower() == EF.Parameter(name).ToLower(), cancellationToken))
        {
            throw new SmpConflictException($"Another user group has the name '{name}'");
        }

        var known = await db.Roles.Where(r => r.DeletionDateTime == null).Select(r => r.Id).ToListAsync(cancellationToken);

        // a role that was deleted since may stay
        if (roleIds.Except(known, StringComparer.Ordinal).Except(SmpAttributes.ParseIds(row.RoleIds), StringComparer.Ordinal).FirstOrDefault() is { } unknown)
        {
            throw new SmpBadRequestException($"The role '{unknown}' does not exist");
        }

        row.Name = name;
        row.Description = string.IsNullOrWhiteSpace(description) ? null : description.Trim();
        row.RoleIds = SmpAttributes.IdsToString([.. roleIds.Distinct(StringComparer.Ordinal)]);
    }

    private async Task ChangeAsync(AuditActionType type, string id, Func<SmpDbContext, CancellationToken, Task> change, CancellationToken cancellationToken)
    {
        try
        {
            await using var db = await services.CreateContextAsync(cancellationToken);
            await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
            await SmpUserGroups.LockAsync(db, cancellationToken);
            var hadAdministrator = type != AuditActionType.Create && await SmpUserGroups.HasUsableAdministratorAsync(db, cancellationToken);
            await change(db, cancellationToken);
            await db.SaveChangesAsync(cancellationToken);
            if (hadAdministrator && !await SmpUserGroups.HasUsableAdministratorAsync(db, cancellationToken))
            {
                throw new SmpConflictException("The last administrator who can log in would lose its roles");
            }

            await transaction.CommitAsync(CancellationToken.None);
        }
        catch (SmpServerException ex)
        {
            await services.Auditor.AuditAsync(type, false, AuditObjectTypes.UserGroup, id, ex.Message);
            throw;
        }
    }

    private async Task AuditRolesAsync(string id, IReadOnlyCollection<string> before, IReadOnlyCollection<string> after)
    {
        foreach (var roleId in after.Except(before, StringComparer.Ordinal))
        {
            await services.Auditor.AuditAsync(AuditActionType.Modify, true, AuditObjectTypes.UserGroup, "assign-role", id, roleId);
        }

        foreach (var roleId in before.Except(after, StringComparer.Ordinal))
        {
            await services.Auditor.AuditAsync(AuditActionType.Modify, true, AuditObjectTypes.UserGroup, "unassign-role", id, roleId);
        }
    }
}
