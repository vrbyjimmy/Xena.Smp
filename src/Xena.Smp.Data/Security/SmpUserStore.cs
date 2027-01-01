// Xena.Smp - .NET port of phoss-SMP (https://github.com/phax/phoss-smp). Copyright 2026-2027 Jakub Vrbata.
// Keeps the data of phoss-SMP and of its library ph-oton, Copyright Philip Helger and contributors.
// Licensed under the Apache License, Version 2.0 (see LICENSE).

using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Xena.Smp.Audit;
using Xena.Smp.Data.Entities;
using Xena.Smp.Data.Managers;

namespace Xena.Smp.Data.Security;

/// <summary>
/// The users of ASP.NET Core Identity in the tables of phoss-SMP: <c>smp_secuser</c>, <c>smp_secusergroup</c> and
/// <c>smp_sectotp</c>. As usual with Identity, a change is saved with the next save of the user, all in one transaction;
/// only a used recovery code or code of an authenticator app is saved at once.
/// </summary>
public sealed class SmpUserStore(SmpManagerServices services, ICurrentUserProvider currentUser, IdentityErrorDescriber errors) :
    IUserPasswordStore<SmpUser>,
    IUserEmailStore<SmpUser>,
    IUserSecurityStampStore<SmpUser>,
    IUserRoleStore<SmpUser>,
    IUserLockoutStore<SmpUser>,
    IUserTwoFactorStore<SmpUser>,
    IUserAuthenticatorKeyStore<SmpUser>,
    IUserTwoFactorRecoveryCodeStore<SmpUser>
{
    /// <summary>The code of the error of a change that would leave the SMP without an administrator who can log in.</summary>
    public const string LastAdministratorCode = "LastAdministrator";

    /// <summary>As many hashes as the column can hold.</summary>
    private const int MaxRecoveryCodes = 4000 / 129;

    /// <summary>Only the store itself writes them; those in memory are finer than those of PostgreSQL.</summary>
    private static readonly string[] Bookkeeping =
    [
        nameof(SmpUser.CreationDateTime), nameof(SmpUser.CreationUserId), nameof(SmpUser.LastModificationDateTime),
        nameof(SmpUser.LastModificationUserId), nameof(SmpUser.DeletionDateTime), nameof(SmpUser.DeletionUserId),
    ];

    private static readonly string[] LoginStatistics =
        [nameof(SmpUser.Attributes), nameof(SmpUser.FailedLogins), nameof(SmpUser.LastLoginDateTime), nameof(SmpUser.LoginCount)];

    // ---- the user

    /// <inheritdoc/>
    public async Task<IdentityResult> CreateAsync(SmpUser user, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(user);
        var error = FindInvalidValue(user);
        if (error is null)
        {
            await using var db = await services.CreateContextAsync(cancellationToken);
            await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
            await SmpUserGroups.LockAsync(db, cancellationToken);
            error = await FindDuplicateAsync(db, user, cancellationToken);
            if (error is null)
            {
                user.CreationDateTime ??= services.UtcNow;
                user.CreationUserId ??= SmpUserGroups.GetCurrentUserId(currentUser);
                user.ConcurrencyStamp = NewStamp();
                db.Users.Add(user);
                error = await ApplyPendingAsync(db, user, cancellationToken);
            }

            if (error is null)
            {
                await db.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(CancellationToken.None);
            }
        }

        if (error is not null)
        {
            user.PendingChanges.Clear();
            await services.Auditor.AuditAsync(AuditActionType.Create, false, AuditObjectTypes.User, error.Code, user.UserName);
            return IdentityResult.Failed(error);
        }

        await services.Auditor.AuditAsync(
            AuditActionType.Create, true, AuditObjectTypes.User, user.Id, user.UserName, user.Email, user.FirstName, user.LastName, user.Description, user.Locale, user.Disabled);
        await AuditPendingAsync(user);
        return IdentityResult.Success;
    }

    /// <inheritdoc/>
    public async Task<IdentityResult> UpdateAsync(SmpUser user, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(user);
        var error = FindInvalidValue(user);
        var profileChanged = false;
        var passwordChanged = false;
        if (error is null)
        {
            await using var db = await services.CreateContextAsync(cancellationToken);
            await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
            await SmpUserGroups.LockAsync(db, cancellationToken);
            var row = await db.Users.SingleOrDefaultAsync(u => u.Id == user.Id && u.DeletionDateTime == null, cancellationToken);
            error = row is null || row.ConcurrencyStamp != user.ConcurrencyStamp ? errors.ConcurrencyFailure()
                : row.UserName != user.UserName ? await FindDuplicateAsync(db, user, cancellationToken)
                : null;
            var hadAdministrator = error is null
                && (user.PendingChanges.Count > 0 || (user.Disabled && !row!.Disabled) || user.PasswordHash is null)
                && await SmpUserGroups.HasUsableAdministratorAsync(db, cancellationToken);
            error ??= await ApplyPendingAsync(db, user, cancellationToken);
            if (error is null)
            {
                var entry = db.Entry(row!);
                entry.CurrentValues.SetValues(user);
                foreach (var name in Bookkeeping)
                {
                    entry.Property(name).CurrentValue = entry.Property(name).OriginalValue;
                    entry.Property(name).IsModified = false;
                }

                passwordChanged = row!.PasswordHash != SmpPasswordHasher.Join(
                    entry.OriginalValues.GetValue<string>(nameof(SmpUser.PasswordAlgorithm)),
                    entry.OriginalValues.GetValue<string>(nameof(SmpUser.PasswordSalt)),
                    entry.OriginalValues.GetValue<string>(nameof(SmpUser.PasswordHashValue)));
                profileChanged = HasProfileChange(entry);
                if (profileChanged || passwordChanged)
                {
                    row.LastModificationDateTime = services.UtcNow;
                    row.LastModificationUserId = SmpUserGroups.GetCurrentUserId(currentUser);
                }

                row.ConcurrencyStamp = NewStamp();
                await db.SaveChangesAsync(cancellationToken);
                if (hadAdministrator && !await SmpUserGroups.HasUsableAdministratorAsync(db, cancellationToken))
                {
                    // rolled back
                    error = LastAdministrator();
                }
                else
                {
                    await transaction.CommitAsync(CancellationToken.None);
                    user.Attributes = row.Attributes;
                    user.LastModificationDateTime = row.LastModificationDateTime;
                    user.LastModificationUserId = row.LastModificationUserId;
                }
            }
        }

        if (error is not null)
        {
            user.PendingChanges.Clear();
            await services.Auditor.AuditAsync(AuditActionType.Modify, false, AuditObjectTypes.User, "set-all", user.Id, error.Code);
            return IdentityResult.Failed(error);
        }

        if (profileChanged)
        {
            await services.Auditor.AuditAsync(
                AuditActionType.Modify, true, AuditObjectTypes.User, "set-all", user.Id, user.UserName, user.Email, user.FirstName, user.LastName, user.Description, user.Locale, user.Disabled);
        }

        if (passwordChanged)
        {
            await services.Auditor.AuditAsync(AuditActionType.Modify, true, AuditObjectTypes.User, "set-password", user.Id);
        }

        await AuditPendingAsync(user);
        return IdentityResult.Success;
    }

    /// <summary>Marks the user as deleted, as phoss-SMP does: its login name stays taken and its service groups keep their owner.</summary>
    public async Task<IdentityResult> DeleteAsync(SmpUser user, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(user);
        IdentityError? error;
        await using (var db = await services.CreateContextAsync(cancellationToken))
        {
            await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
            await SmpUserGroups.LockAsync(db, cancellationToken);
            var row = await db.Users.SingleOrDefaultAsync(u => u.Id == user.Id && u.DeletionDateTime == null, cancellationToken);
            error = row is not null && row.ConcurrencyStamp == user.ConcurrencyStamp ? null : errors.ConcurrencyFailure();
            if (error is null)
            {
                var hadAdministrator = await SmpUserGroups.HasUsableAdministratorAsync(db, cancellationToken);
                row!.DeletionDateTime = services.UtcNow;
                row.DeletionUserId = SmpUserGroups.GetCurrentUserId(currentUser);
                row.ConcurrencyStamp = NewStamp();
                await db.SaveChangesAsync(cancellationToken);
                if (hadAdministrator && !await SmpUserGroups.HasUsableAdministratorAsync(db, cancellationToken))
                {
                    // rolled back
                    error = LastAdministrator();
                }
                else
                {
                    await transaction.CommitAsync(CancellationToken.None);
                }
            }
        }

        if (error is not null)
        {
            await services.Auditor.AuditAsync(AuditActionType.Delete, false, AuditObjectTypes.User, user.Id, error.Code);
            return IdentityResult.Failed(error);
        }

        await services.Auditor.AuditAsync(AuditActionType.Delete, true, AuditObjectTypes.User, user.Id);
        return IdentityResult.Success;
    }

    /// <inheritdoc/>
    public async Task<SmpUser?> FindByIdAsync(string userId, CancellationToken cancellationToken)
    {
        if (!IsSearchable(userId))
        {
            return null;
        }

        await using var db = await services.CreateContextAsync(cancellationToken);
        return await db.Users.AsNoTracking().SingleOrDefaultAsync(u => u.Id == userId && u.DeletionDateTime == null, cancellationToken);
    }

    /// <summary>
    /// The user of the login name. phoss-SMP tells upper and lower case apart: the user of exactly this name comes
    /// first, then the one whose name differs only in case, unless there are several.
    /// </summary>
    public async Task<SmpUser?> FindByNameAsync(string normalizedUserName, CancellationToken cancellationToken)
    {
        if (!IsSearchable(normalizedUserName))
        {
            return null;
        }

        await using var db = await services.CreateContextAsync(cancellationToken);
        var users = await db.Users.AsNoTracking().Where(u => u.DeletionDateTime == null && (u.UserName == normalizedUserName || u.UserName.ToLower() == EF.Parameter(normalizedUserName).ToLower())).ToListAsync(cancellationToken);
        return OnlyMatch(users, users.FindAll(u => u.UserName == normalizedUserName));
    }

    /// <summary>The user of the e-mail address, searched as a login name; <c>null</c> when several users have it.</summary>
    public async Task<SmpUser?> FindByEmailAsync(string normalizedEmail, CancellationToken cancellationToken)
    {
        if (!IsSearchable(normalizedEmail))
        {
            return null;
        }

        await using var db = await services.CreateContextAsync(cancellationToken);
        var users = await db.Users.AsNoTracking().Where(u => u.DeletionDateTime == null && u.Email != null && (u.Email == normalizedEmail || u.Email.ToLower() == EF.Parameter(normalizedEmail).ToLower())).ToListAsync(cancellationToken);
        return OnlyMatch(users, users.FindAll(u => u.Email == normalizedEmail));
    }

    /// <inheritdoc/>
    public Task<string> GetUserIdAsync(SmpUser user, CancellationToken cancellationToken) => Task.FromResult(user.Id);

    /// <inheritdoc/>
    public Task<string?> GetUserNameAsync(SmpUser user, CancellationToken cancellationToken) => Task.FromResult<string?>(user.UserName);

    /// <inheritdoc/>
    public Task SetUserNameAsync(SmpUser user, string? userName, CancellationToken cancellationToken)
    {
        user.UserName = userName ?? string.Empty;
        return Task.CompletedTask;
    }

    /// <summary>The login name itself: there is no column for a normalized one.</summary>
    public Task<string?> GetNormalizedUserNameAsync(SmpUser user, CancellationToken cancellationToken) => Task.FromResult<string?>(user.UserName);

    /// <summary>Does nothing: there is no column for a normalized login name.</summary>
    public Task SetNormalizedUserNameAsync(SmpUser user, string? normalizedName, CancellationToken cancellationToken) => Task.CompletedTask;

    // ---- password, e-mail address, stamp, lockout

    /// <inheritdoc/>
    public Task SetPasswordHashAsync(SmpUser user, string? passwordHash, CancellationToken cancellationToken)
    {
        user.PasswordHash = passwordHash;
        return Task.CompletedTask;
    }

    /// <inheritdoc/>
    public Task<string?> GetPasswordHashAsync(SmpUser user, CancellationToken cancellationToken) => Task.FromResult(user.PasswordHash);

    /// <inheritdoc/>
    public Task<bool> HasPasswordAsync(SmpUser user, CancellationToken cancellationToken) => Task.FromResult(user.PasswordHash is not null);

    /// <inheritdoc/>
    public Task SetEmailAsync(SmpUser user, string? email, CancellationToken cancellationToken)
    {
        user.Email = string.IsNullOrWhiteSpace(email) ? null : email;
        return Task.CompletedTask;
    }

    /// <inheritdoc/>
    public Task<string?> GetEmailAsync(SmpUser user, CancellationToken cancellationToken) => Task.FromResult(user.Email);

    /// <summary>Always <c>false</c>: phoss-SMP knows no confirmed e-mail addresses.</summary>
    public Task<bool> GetEmailConfirmedAsync(SmpUser user, CancellationToken cancellationToken) => Task.FromResult(false);

    /// <summary>Only <c>false</c> is possible: phoss-SMP knows no confirmed e-mail addresses.</summary>
    public Task SetEmailConfirmedAsync(SmpUser user, bool confirmed, CancellationToken cancellationToken)
        => confirmed ? throw new NotSupportedException("The confirmation of an e-mail address can not be stored") : Task.CompletedTask;

    /// <inheritdoc/>
    public Task<string?> GetNormalizedEmailAsync(SmpUser user, CancellationToken cancellationToken) => Task.FromResult(user.Email);

    /// <summary>Does nothing: there is no column for a normalized e-mail address.</summary>
    public Task SetNormalizedEmailAsync(SmpUser user, string? normalizedEmail, CancellationToken cancellationToken) => Task.CompletedTask;

    /// <inheritdoc/>
    public Task SetSecurityStampAsync(SmpUser user, string stamp, CancellationToken cancellationToken)
    {
        user.SecurityStamp = stamp;
        return Task.CompletedTask;
    }

    /// <inheritdoc/>
    public Task<string?> GetSecurityStampAsync(SmpUser user, CancellationToken cancellationToken) => Task.FromResult<string?>(user.SecurityStamp);

    /// <inheritdoc/>
    public Task<DateTimeOffset?> GetLockoutEndDateAsync(SmpUser user, CancellationToken cancellationToken) => Task.FromResult(user.LockoutEnd);

    /// <inheritdoc/>
    public Task SetLockoutEndDateAsync(SmpUser user, DateTimeOffset? lockoutEnd, CancellationToken cancellationToken)
    {
        user.LockoutEnd = lockoutEnd;
        return Task.CompletedTask;
    }

    /// <inheritdoc/>
    public Task<int> IncrementAccessFailedCountAsync(SmpUser user, CancellationToken cancellationToken)
    {
        user.FailedLogins = (user.FailedLogins ?? 0) + 1;
        return Task.FromResult(user.FailedLogins.Value);
    }

    /// <inheritdoc/>
    public Task ResetAccessFailedCountAsync(SmpUser user, CancellationToken cancellationToken)
    {
        user.FailedLogins = 0;
        return Task.CompletedTask;
    }

    /// <inheritdoc/>
    public Task<int> GetAccessFailedCountAsync(SmpUser user, CancellationToken cancellationToken) => Task.FromResult(user.FailedLogins ?? 0);

    /// <summary>
    /// Counts a failed login, or starts again at 0, at once: failed logins at the same time, on any node, all count.
    /// Locks the user out when the count reaches the maximum. <c>false</c> when the user is deleted.
    /// </summary>
    public async Task<bool> CountLoginAsync(SmpUser user, bool failed, int maxFailed, DateTimeOffset lockoutEnd, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(user);
        await using var db = await services.CreateContextAsync(cancellationToken);
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await SmpUserGroups.LockAsync(db, cancellationToken);
        if (await db.Users.SingleOrDefaultAsync(u => u.Id == user.Id && u.DeletionDateTime == null, cancellationToken) is not { } row)
        {
            return false;
        }

        var isCurrent = row.ConcurrencyStamp == user.ConcurrencyStamp;
        row.FailedLogins = failed ? (row.FailedLogins ?? 0) + 1 : 0;
        if (failed && row.FailedLogins >= maxFailed)
        {
            row.FailedLogins = 0;
            row.LockoutEnd = lockoutEnd;
        }

        row.ConcurrencyStamp = NewStamp();
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(CancellationToken.None);

        // a user that was changed elsewhere stays outdated: its next save must fail
        user.FailedLogins = row.FailedLogins;
        user.LockoutEnd = row.LockoutEnd;
        if (isCurrent)
        {
            user.ConcurrencyStamp = row.ConcurrencyStamp;
        }

        return true;
    }

    /// <summary>Always <c>true</c>: every user can be locked out.</summary>
    public Task<bool> GetLockoutEnabledAsync(SmpUser user, CancellationToken cancellationToken) => Task.FromResult(true);

    /// <summary>Only <c>true</c> is possible: every user can be locked out.</summary>
    public Task SetLockoutEnabledAsync(SmpUser user, bool enabled, CancellationToken cancellationToken)
        => enabled ? Task.CompletedTask : throw new NotSupportedException("Every user can be locked out");

    // ---- roles

    /// <summary>
    /// Adds the user to the user group that stands for the role. Fails when only groups with further roles have it: then
    /// the group has to be chosen.
    /// </summary>
    public Task AddToRoleAsync(SmpUser user, string roleName, CancellationToken cancellationToken)
    {
        user.PendingChanges.Add(new PendingUserChange(
            async (db, ct) => await SmpUserGroups.FindRoleAsync(db, roleName, ct) is not { } role ? errors.InvalidRoleName(roleName)
                : await SmpUserGroups.AddToRoleAsync(db, user.Id, role, services.UtcNow, SmpUserGroups.GetCurrentUserId(currentUser), ct) ? null
                : new IdentityError { Code = "NoUserGroupOfRole", Description = $"No user group has only the role '{roleName}'" },
            auditor => auditor.AuditAsync(AuditActionType.Modify, true, AuditObjectTypes.UserGroup, "assign-role", user.Id, roleName)));
        return Task.CompletedTask;
    }

    /// <summary>Takes the user out of all user groups that have the role, and so also takes the other roles of these groups.</summary>
    public Task RemoveFromRoleAsync(SmpUser user, string roleName, CancellationToken cancellationToken)
    {
        user.PendingChanges.Add(new PendingUserChange(
            async (db, ct) =>
            {
                if (await SmpUserGroups.FindRoleAsync(db, roleName, ct) is { } role)
                {
                    await SmpUserGroups.RemoveFromRoleAsync(db, user.Id, role, services.UtcNow, SmpUserGroups.GetCurrentUserId(currentUser), ct);
                }

                return null;
            },
            auditor => auditor.AuditAsync(AuditActionType.Modify, true, AuditObjectTypes.UserGroup, "unassign-role", user.Id, roleName)));
        return Task.CompletedTask;
    }

    /// <summary>Puts the user into exactly these user groups with the next save.</summary>
    internal void SetGroups(SmpUser user, IReadOnlyCollection<string> groupIds)
    {
        var wanted = groupIds.ToHashSet(StringComparer.Ordinal);
        List<(string Action, string GroupId)> changes = [];
        user.PendingChanges.Add(new PendingUserChange(
            async (db, ct) =>
            {
                var groups = await db.UserGroups.Where(g => g.DeletionDateTime == null).ToListAsync(ct);
                if (wanted.Except(groups.Select(g => g.Id), StringComparer.Ordinal).FirstOrDefault() is { } unknown)
                {
                    return new IdentityError { Code = "UnknownUserGroup", Description = $"The user group '{unknown}' does not exist" };
                }

                foreach (var group in groups)
                {
                    var users = SmpAttributes.ParseIds(group.UserIds);
                    var isMember = users.Contains(user.Id, StringComparer.Ordinal);
                    if (isMember == wanted.Contains(group.Id))
                    {
                        continue;
                    }

                    if (isMember)
                    {
                        users.Remove(user.Id);
                    }
                    else
                    {
                        users.Add(user.Id);
                    }

                    SmpUserGroups.SetUsers(group, users, services.UtcNow, SmpUserGroups.GetCurrentUserId(currentUser));
                    changes.Add((isMember ? "unassign-user" : "assign-user", group.Id));
                }

                return null;
            },
            async auditor =>
            {
                foreach (var (action, groupId) in changes)
                {
                    await auditor.AuditAsync(AuditActionType.Modify, true, AuditObjectTypes.UserGroup, action, groupId, user.Id);
                }
            }));
    }

    /// <inheritdoc/>
    public async Task<IList<string>> GetRolesAsync(SmpUser user, CancellationToken cancellationToken)
    {
        await using var db = await services.CreateContextAsync(cancellationToken);
        var ids = await SmpUserGroups.GetRoleIdsAsync(db, user.Id, cancellationToken);
        var roles = await db.Roles.AsNoTracking().Where(r => ids.Contains(r.Id) && r.DeletionDateTime == null).ToListAsync(cancellationToken);

        // the name of the administrators given to another role makes nobody an administrator
        return [.. roles.Where(r => r.Id == SmpRoles.AdministratorId || !r.Name.Equals(SmpRoles.Administrator, StringComparison.OrdinalIgnoreCase))
            .Select(r => r.Id == SmpRoles.AdministratorId ? SmpRoles.Administrator : r.Name).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)];
    }

    /// <inheritdoc/>
    public async Task<bool> IsInRoleAsync(SmpUser user, string roleName, CancellationToken cancellationToken)
    {
        await using var db = await services.CreateContextAsync(cancellationToken);
        return await SmpUserGroups.FindRoleAsync(db, roleName, cancellationToken) is { } role
            && (await SmpUserGroups.GetRoleIdsAsync(db, user.Id, cancellationToken)).Contains(role.Id);
    }

    /// <inheritdoc/>
    public async Task<IList<SmpUser>> GetUsersInRoleAsync(string roleName, CancellationToken cancellationToken)
    {
        await using var db = await services.CreateContextAsync(cancellationToken);
        if (await SmpUserGroups.FindRoleAsync(db, roleName, cancellationToken) is not { } role)
        {
            return [];
        }

        var groups = await db.UserGroups.AsNoTracking().Where(g => g.DeletionDateTime == null).ToListAsync(cancellationToken);
        var ids = groups.Where(g => SmpAttributes.ParseIds(g.RoleIds).Contains(role.Id, StringComparer.Ordinal)).SelectMany(g => SmpAttributes.ParseIds(g.UserIds)).Distinct().ToArray();
        return await db.Users.AsNoTracking().Where(u => ids.Contains(u.Id) && u.DeletionDateTime == null).OrderBy(u => u.UserName).ToListAsync(cancellationToken);
    }

    // ---- two-factor logins

    /// <summary>Asks for the second factor from now on, or no more. The user needs an authenticator key first.</summary>
    public Task SetTwoFactorEnabledAsync(SmpUser user, bool enabled, CancellationToken cancellationToken)
    {
        user.PendingChanges.Add(new PendingUserChange(
            async (db, ct) =>
            {
                var row = await FindTotpAsync(db, user.Id, ct);
                if (row is null)
                {
                    return enabled ? new IdentityError { Code = "NoAuthenticatorKey", Description = "The user has no authenticator key yet" } : null;
                }

                if (row.Enabled != enabled)
                {
                    row.Enabled = enabled;
                    row.ConfirmationDateTime = enabled ? services.UtcNow : null;
                }

                return null;
            },
            auditor => auditor.AuditAsync(AuditActionType.Modify, true, AuditObjectTypes.UserTotp, "set-enabled", user.Id, enabled)));
        return Task.CompletedTask;
    }

    /// <inheritdoc/>
    public async Task<bool> GetTwoFactorEnabledAsync(SmpUser user, CancellationToken cancellationToken)
    {
        await using var db = await services.CreateContextAsync(cancellationToken);
        return await db.UserTotps.AnyAsync(t => t.UserId == user.Id && t.Enabled, cancellationToken);
    }

    /// <summary>
    /// Starts a new two-factor login, as phoss-SMP: it replaces the old one with its recovery codes and is not asked for
    /// until <see cref="SetTwoFactorEnabledAsync"/>.
    /// </summary>
    public Task SetAuthenticatorKeyAsync(SmpUser user, string key, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(key);
        user.PendingChanges.Add(new PendingUserChange(
            async (db, ct) =>
            {
                var row = await FindTotpAsync(db, user.Id, ct);
                if (row is null)
                {
                    row = new UserTotpRow { UserId = user.Id };
                    db.UserTotps.Add(row);
                }

                row.Secret = key;
                row.Enabled = false;
                row.RegistrationDateTime = services.UtcNow;
                row.ConfirmationDateTime = null;
                row.LastUsedTimeSlot = null;
                row.RecoveryCodes = null;
                return null;
            },
            auditor => auditor.AuditAsync(AuditActionType.Create, true, AuditObjectTypes.UserTotp, user.Id)));
        return Task.CompletedTask;
    }

    /// <summary>Removes the two-factor login with its secret and recovery codes with the next save, as phoss-SMP does.</summary>
    internal void RemoveTwoFactor(SmpUser user)
    {
        var removed = false;
        user.PendingChanges.Add(new PendingUserChange(
            async (db, ct) =>
            {
                if (await FindTotpAsync(db, user.Id, ct) is { } row)
                {
                    db.UserTotps.Remove(row);
                    removed = true;
                }

                return null;
            },
            auditor => auditor.AuditAsync(AuditActionType.Delete, removed, AuditObjectTypes.UserTotp, user.Id)));
    }

    /// <inheritdoc/>
    public async Task<string?> GetAuthenticatorKeyAsync(SmpUser user, CancellationToken cancellationToken)
    {
        await using var db = await services.CreateContextAsync(cancellationToken);
        return await db.UserTotps.Where(t => t.UserId == user.Id).Select(t => t.Secret).SingleOrDefaultAsync(cancellationToken);
    }

    /// <summary>
    /// Marks the code of a time slot as used, at once. <c>false</c> when it, or a later one, was used before: the code
    /// must be refused. Of several logins with the same code, on any node, one succeeds.
    /// </summary>
    public async Task<bool> UseTimeSlotAsync(SmpUser user, string key, long timeSlot, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(user);
        bool used;
        await using (var db = await services.CreateContextAsync(cancellationToken))
        {
            used = await db.UserTotps
                .Where(t => t.UserId == user.Id && t.Secret == key && (t.LastUsedTimeSlot == null || t.LastUsedTimeSlot < timeSlot))
                .ExecuteUpdateAsync(s => s.SetProperty(t => t.LastUsedTimeSlot, timeSlot), cancellationToken) > 0;
        }

        await (used
            ? services.Auditor.AuditAsync(AuditActionType.Modify, true, AuditObjectTypes.UserTotp, "set-last-used-time-slot", user.Id, timeSlot)
            : services.Auditor.AuditAsync(AuditActionType.Modify, false, AuditObjectTypes.UserTotp, "set-last-used-time-slot", user.Id, "not-newer-or-no-such-id"));
        return used;
    }

    /// <summary>Replaces the recovery codes; only their hashes are stored.</summary>
    public Task ReplaceCodesAsync(SmpUser user, IEnumerable<string> recoveryCodes, CancellationToken cancellationToken)
    {
        var hashes = recoveryCodes.Select(SmpTotp.HashRecoveryCode).OfType<string>().Distinct(StringComparer.Ordinal).ToArray();
        ArgumentOutOfRangeException.ThrowIfGreaterThan(hashes.Length, MaxRecoveryCodes, nameof(recoveryCodes));
        user.PendingChanges.Add(new PendingUserChange(
            async (db, ct) =>
            {
                if (await FindTotpAsync(db, user.Id, ct) is not { } row)
                {
                    return new IdentityError { Code = "NoAuthenticatorKey", Description = "The user has no authenticator key yet" };
                }

                row.RecoveryCodes = JoinCodes(hashes);
                return null;
            },
            auditor => auditor.AuditAsync(AuditActionType.Modify, true, AuditObjectTypes.UserTotp, "set-recovery-codes", user.Id, hashes.Length)));
        return Task.CompletedTask;
    }

    /// <summary>Uses up a recovery code, at once. Of several logins with the same code, on any node, one succeeds.</summary>
    public async Task<bool> RedeemCodeAsync(SmpUser user, string code, CancellationToken cancellationToken)
    {
        if (SmpTotp.HashRecoveryCode(code) is not { } hash)
        {
            return false;
        }

        await using (var db = await services.CreateContextAsync(cancellationToken))
        {
            await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
            await SmpUserGroups.LockAsync(db, cancellationToken);
            var row = await FindTotpAsync(db, user.Id, cancellationToken);
            var codes = SplitCodes(row?.RecoveryCodes);
            if (!codes.Remove(hash))
            {
                return false;
            }

            row!.RecoveryCodes = JoinCodes(codes);
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(CancellationToken.None);
        }

        await services.Auditor.AuditAsync(AuditActionType.Modify, true, AuditObjectTypes.UserTotp, "consume-recovery-code", user.Id);
        return true;
    }

    /// <inheritdoc/>
    public async Task<int> CountCodesAsync(SmpUser user, CancellationToken cancellationToken)
    {
        await using var db = await services.CreateContextAsync(cancellationToken);
        return SplitCodes(await db.UserTotps.Where(t => t.UserId == user.Id).Select(t => t.RecoveryCodes).SingleOrDefaultAsync(cancellationToken)).Count;
    }

    /// <summary>Does nothing: every call has a context of its own.</summary>
    public void Dispose()
    {
    }

    // ---- helpers

    private static IdentityError LastAdministrator()
        => new() { Code = LastAdministratorCode, Description = "The last administrator who can log in can not be disabled, deleted or taken out of the administrators" };

    private static string NewStamp() => Guid.NewGuid().ToString("N");

    private static SmpUser? OnlyMatch(List<SmpUser> users, List<SmpUser> exact)
    {
        var matches = exact.Count > 0 ? exact : users;
        return matches.Count == 1 ? matches[0] : null;
    }

    /// <summary>PostgreSQL refuses NUL, even in a search.</summary>
    private static bool IsSearchable(string? text) => !string.IsNullOrEmpty(text) && !text.Contains('\0', StringComparison.Ordinal);

    // tracked or added earlier in the same transaction
    private static async Task<UserTotpRow?> FindTotpAsync(SmpDbContext db, string userId, CancellationToken cancellationToken)
        => await db.UserTotps.FindAsync([userId], cancellationToken);

    internal static List<string> SplitCodes(string? codes) => [.. (codes ?? string.Empty).Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)];

    private static string? JoinCodes(IReadOnlyCollection<string> hashes) => hashes.Count == 0 ? null : string.Join('\n', hashes);

    private static bool HasProfileChange(EntityEntry<SmpUser> entry)
        => entry.Properties.Any(p => p.IsModified && !LoginStatistics.Contains(p.Metadata.Name)
            && p.Metadata.Name is not (nameof(SmpUser.PasswordAlgorithm) or nameof(SmpUser.PasswordSalt) or nameof(SmpUser.PasswordHashValue)));

    /// <summary>The login name must differ, in more than case, from those of all others; also of the deleted ones, which can come back.</summary>
    private async Task<IdentityError?> FindDuplicateAsync(SmpDbContext db, SmpUser user, CancellationToken cancellationToken)
        => await db.Users.AnyAsync(u => u.Id != user.Id && (u.UserName == user.UserName || u.UserName.ToLower() == EF.Parameter(user.UserName).ToLower()), cancellationToken) ? errors.DuplicateUserName(user.UserName)
            : null;

    private IdentityError? FindInvalidValue(SmpUser user)
    {
        if (string.IsNullOrWhiteSpace(user.UserName) || user.UserName.Any(char.IsControl))
        {
            return errors.InvalidUserName(user.UserName);
        }

        (string Name, string? Value, int? Max)[] values =
        [
            (nameof(user.Id), user.Id, 45), (nameof(user.UserName), user.UserName, 200), (nameof(user.Email), user.Email, 200), (nameof(user.Locale), user.Locale, 20),
            (nameof(user.FirstName), user.FirstName, null), (nameof(user.LastName), user.LastName, null), (nameof(user.Description), user.Description, null),
        ];
        foreach (var (name, value, max) in values)
        {
            if (value is not null && (value.Contains('\0', StringComparison.Ordinal) || value.EnumerateRunes().Count() > max))
            {
                return new IdentityError { Code = "InvalidValue", Description = $"The value of '{name}' is too long or has an invalid character" };
            }
        }

        return null;
    }

    private static async Task<IdentityError?> ApplyPendingAsync(SmpDbContext db, SmpUser user, CancellationToken cancellationToken)
    {
        foreach (var change in user.PendingChanges)
        {
            if (await change.ApplyAsync(db, cancellationToken) is { } error)
            {
                return error;
            }
        }

        return null;
    }

    private async Task AuditPendingAsync(SmpUser user)
    {
        var changes = user.PendingChanges.ToArray();
        user.PendingChanges.Clear();
        foreach (var change in changes)
        {
            await change.AuditAsync(services.Auditor);
        }
    }
}
