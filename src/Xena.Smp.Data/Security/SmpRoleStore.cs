// Xena.Smp - .NET port of phoss-SMP (https://github.com/phax/phoss-smp). Copyright 2026-2027 Jakub Vrbata.
// Keeps the data of phoss-SMP and of its library ph-oton, Copyright Philip Helger and contributors.
// Licensed under the Apache License, Version 2.0 (see LICENSE).

using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Xena.Smp.Audit;
using Xena.Smp.Data.Entities;
using Xena.Smp.Data.Managers;

namespace Xena.Smp.Data.Security;

/// <summary>The roles of ASP.NET Core Identity in the table <c>smp_secrole</c> of phoss-SMP.</summary>
public sealed class SmpRoleStore(SmpManagerServices services, ICurrentUserProvider currentUser, IdentityErrorDescriber errors) : IRoleStore<SmpRole>
{
    /// <inheritdoc/>
    public async Task<IdentityResult> CreateAsync(SmpRole role, CancellationToken cancellationToken)
        => await SaveAsync(role, AuditActionType.Create, cancellationToken);

    /// <inheritdoc/>
    public async Task<IdentityResult> UpdateAsync(SmpRole role, CancellationToken cancellationToken)
        => await SaveAsync(role, AuditActionType.Modify, cancellationToken);

    /// <summary>Marks the role as deleted, as phoss-SMP does. The predefined roles can not be deleted.</summary>
    public async Task<IdentityResult> DeleteAsync(SmpRole role, CancellationToken cancellationToken)
        => await SaveAsync(role, AuditActionType.Delete, cancellationToken);

    /// <inheritdoc/>
    public async Task<SmpRole?> FindByIdAsync(string roleId, CancellationToken cancellationToken)
    {
        await using var db = await services.CreateContextAsync(cancellationToken);
        return await db.Roles.AsNoTracking().SingleOrDefaultAsync(r => r.Id == roleId && r.DeletionDateTime == null, cancellationToken);
    }

    /// <inheritdoc/>
    public async Task<SmpRole?> FindByNameAsync(string normalizedRoleName, CancellationToken cancellationToken)
    {
        await using var db = await services.CreateContextAsync(cancellationToken);
        return await SmpUserGroups.FindRoleAsync(db, normalizedRoleName, cancellationToken);
    }

    /// <inheritdoc/>
    public Task<string> GetRoleIdAsync(SmpRole role, CancellationToken cancellationToken) => Task.FromResult(role.Id);

    /// <inheritdoc/>
    public Task<string?> GetRoleNameAsync(SmpRole role, CancellationToken cancellationToken) => Task.FromResult<string?>(role.Name);

    /// <inheritdoc/>
    public Task SetRoleNameAsync(SmpRole role, string? roleName, CancellationToken cancellationToken)
    {
        role.Name = roleName ?? string.Empty;
        return Task.CompletedTask;
    }

    /// <summary>The name itself: there is no column for a normalized one.</summary>
    public Task<string?> GetNormalizedRoleNameAsync(SmpRole role, CancellationToken cancellationToken) => Task.FromResult<string?>(role.Name);

    /// <summary>Does nothing: there is no column for a normalized name.</summary>
    public Task SetNormalizedRoleNameAsync(SmpRole role, string? normalizedName, CancellationToken cancellationToken) => Task.CompletedTask;

    /// <summary>Does nothing: every call has a context of its own.</summary>
    public void Dispose()
    {
    }

    private static bool IsPredefined(string id) => id is SmpRoles.AdministratorId or SmpRoles.ConfigId or SmpRoles.WritableRestApiId;

    private async Task<IdentityResult> SaveAsync(SmpRole role, AuditActionType type, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(role);
        IdentityError? error;
        await using (var db = await services.CreateContextAsync(cancellationToken))
        {
            await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
            await SmpUserGroups.LockAsync(db, cancellationToken);
            error = await ApplyAsync(db, role, type, cancellationToken);
            if (error is null)
            {
                await db.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(CancellationToken.None);
                role.ConcurrencyStamp = db.Roles.Local.Single().ConcurrencyStamp;
            }
        }

        await services.Auditor.AuditAsync(type, error is null, AuditObjectTypes.Role, role.Id, role.Name, role.Description, error?.Code);
        return error is null ? IdentityResult.Success : IdentityResult.Failed(error);
    }

    private async Task<IdentityError?> ApplyAsync(SmpDbContext db, SmpRole role, AuditActionType type, CancellationToken cancellationToken)
    {
        var userId = SmpUserGroups.GetCurrentUserId(currentUser);
        if (type == AuditActionType.Delete && IsPredefined(role.Id))
        {
            return new IdentityError { Code = "PredefinedRole", Description = $"The role '{role.Name}' can not be deleted" };
        }

        if (type != AuditActionType.Delete)
        {
            if (string.IsNullOrWhiteSpace(role.Name) || role.Name.Length > 255 || (role.Name + role.Description).Contains('\0', StringComparison.Ordinal))
            {
                return errors.InvalidRoleName(role.Name);
            }

            if (await db.Roles.AnyAsync(r => r.Id != role.Id && r.DeletionDateTime == null && (r.Name == role.Name || r.Name.ToLower() == EF.Parameter(role.Name).ToLower()), cancellationToken))
            {
                return errors.DuplicateRoleName(role.Name);
            }
        }

        if (type == AuditActionType.Create)
        {
            role.CreationDateTime ??= services.UtcNow;
            role.CreationUserId ??= userId;
            db.Roles.Add(role);
            return null;
        }

        if (await db.Roles.SingleOrDefaultAsync(r => r.Id == role.Id && r.DeletionDateTime == null, cancellationToken) is not { } row
            || row.ConcurrencyStamp != role.ConcurrencyStamp)
        {
            return errors.ConcurrencyFailure();
        }

        row.ConcurrencyStamp = Guid.NewGuid().ToString("N");
        if (type == AuditActionType.Delete)
        {
            row.DeletionDateTime = services.UtcNow;
            row.DeletionUserId = userId;
            return null;
        }

        row.Name = role.Name;
        row.Description = role.Description;
        row.LastModificationDateTime = services.UtcNow;
        row.LastModificationUserId = userId;
        return null;
    }
}
