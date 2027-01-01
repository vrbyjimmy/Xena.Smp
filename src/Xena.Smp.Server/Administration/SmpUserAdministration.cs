// Xena.Smp - .NET port of phoss-SMP (https://github.com/phax/phoss-smp). Copyright 2026-2027 Jakub Vrbata.
// Licensed under the Apache License, Version 2.0 (see LICENSE).

using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Xena.Smp.Data.Entities;
using Xena.Smp.Data.Managers;
using Xena.Smp.Data.Security;

namespace Xena.Smp.Server.Administration;

/// <summary>What administrators enter for a user.</summary>
public record UserRequest
{
    /// <summary>The login name.</summary>
    public required string UserName { get; init; }

    /// <summary>The e-mail address.</summary>
    public required string? Email { get; init; }

    /// <summary>The first name.</summary>
    public required string? FirstName { get; init; }

    /// <summary>The last name.</summary>
    public required string? LastName { get; init; }

    /// <summary>A description.</summary>
    public required string? Description { get; init; }

    /// <summary>The language as Java writes it, e.g. <c>en_US</c>.</summary>
    public required string? Locale { get; init; }

    /// <summary>Whether the user may not log in.</summary>
    public required bool Disabled { get; init; }

    /// <summary>The IDs of all its user groups.</summary>
    public required IReadOnlyList<string> GroupIds { get; init; }
}

/// <summary>A new user.</summary>
public sealed record NewUserRequest : UserRequest
{
    /// <summary>The password.</summary>
    public required string Password { get; init; }
}

/// <summary>A change of a user.</summary>
public sealed record ChangeUserRequest : UserRequest
{
    /// <summary>The version of the user that was read before.</summary>
    public required string Version { get; init; }
}

/// <summary>A user as the administrators see it.</summary>
public sealed record UserResponse(
    string Id,
    string Version,
    string UserName,
    string? Email,
    string? FirstName,
    string? LastName,
    string? Description,
    string? Locale,
    bool Disabled,
    IReadOnlyList<string> GroupIds,
    SmpTwoFactorInfo? TwoFactor,
    DateTimeOffset? LockedOutUntil,
    DateTimeOffset? LastLoginDateTime,
    int LoginCount,
    DateTimeOffset? CreationDateTime,
    DateTimeOffset? LastModificationDateTime);

/// <summary>The changes of users by administrators.</summary>
public sealed class SmpUserAdministration(UserManager<SmpUser> users, UserDirectory directory, TimeProvider time)
{
    private readonly SmpUserManager _users = (SmpUserManager)users;

    /// <summary>The user of the ID.</summary>
    /// <exception cref="SmpNotFoundException">There is none.</exception>
    public async Task<UserResponse> GetAsync(string id, CancellationToken cancellationToken)
        => ToResponse(await directory.GetAsync(id, cancellationToken) ?? throw NotFound(id));

    /// <summary>The response of a user.</summary>
    public UserResponse ToResponse(SmpUserInfo info)
    {
        ArgumentNullException.ThrowIfNull(info);
        var u = info.User;
        return new UserResponse(
            u.Id, GetVersion(info), u.UserName, u.Email, u.FirstName, u.LastName, u.Description, u.Locale, u.Disabled, info.GroupIds, info.TwoFactor,
            u.LockoutEnd > time.GetUtcNow() ? u.LockoutEnd : null, u.LastLoginDateTime, u.LoginCount ?? 0, u.CreationDateTime, u.LastModificationDateTime);
    }

    /// <summary>Creates a user with its groups.</summary>
    public async Task<UserResponse> CreateAsync(NewUserRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var user = new SmpUser();
        Apply(user, request);
        SmpAdminException.ThrowIfFailed(await _users.CreateAsync(user, request.Password));
        return await GetAsync(user.Id, cancellationToken);
    }

    /// <summary>Changes a user and its groups, if it still has the version of the request.</summary>
    /// <exception cref="SmpOutdatedException">It was changed since.</exception>
    public async Task<UserResponse> UpdateAsync(string id, ChangeUserRequest request, ClaimsPrincipal currentUser, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.Disabled)
        {
            CheckNotSelf(id, currentUser, "disable");
        }

        await ChangeAsync(id, async user =>
        {
            // read after the user: a change in between makes the save fail, and all of this is done again
            SmpRecordVersion.Check(GetVersion(await directory.GetAsync(id, cancellationToken) ?? throw NotFound(id)), request.Version);
            var isDisabledNow = request.Disabled && !user.Disabled;
            Apply(user, request);

            // the logins of a disabled user must not come back when it is enabled again
            return isDisabledNow ? await _users.UpdateSecurityStampAsync(user) : await _users.UpdateAsync(user);
        });
        return await GetAsync(id, cancellationToken);
    }

    /// <summary>Marks a user as deleted; its login name stays taken, and its service groups keep it as their owner.</summary>
    public Task DeleteAsync(string id, ClaimsPrincipal currentUser)
    {
        CheckNotSelf(id, currentUser, "delete");
        return ChangeAsync(id, _users.DeleteAsync);
    }

    /// <summary>Gives another user a new password and ends its logins and its lockout. The own one needs the current password.</summary>
    public Task SetPasswordAsync(string id, string password, ClaimsPrincipal currentUser)
    {
        CheckNotSelf(id, currentUser, "set a password without the current one for");
        return ChangeAsync(id, async user =>
        {
            user.LockoutEnd = null;
            user.FailedLogins = 0;
            return await _users.ResetPasswordAsync(user, await _users.GeneratePasswordResetTokenAsync(user), password);
        });
    }

    /// <summary>Ends the lockout of another user after failed logins. The own one protects the current password from being guessed.</summary>
    public Task UnlockAsync(string id, ClaimsPrincipal currentUser)
    {
        CheckNotSelf(id, currentUser, "unlock");
        return ChangeAsync(id, user =>
        {
            user.LockoutEnd = null;
            user.FailedLogins = 0;
            return _users.UpdateAsync(user);
        });
    }

    /// <summary>Removes the two-factor login of another user who has lost the device and the recovery codes, and ends its logins.</summary>
    public Task RemoveTwoFactorAsync(string id, ClaimsPrincipal currentUser)
    {
        CheckNotSelf(id, currentUser, "remove the two-factor login without the password for");
        return ChangeAsync(id, _users.RemoveTwoFactorAsync);
    }

    private static SmpNotFoundException NotFound(string id) => new($"The user '{id}' does not exist");

    // the other administrators can do it; the own login is changed below /api/account, which asks for the current password:
    // who only has the browser of an administrator must not take the user over
    private static void CheckNotSelf(string id, ClaimsPrincipal currentUser, string action)
    {
        if (currentUser.FindFirstValue(ClaimTypes.NameIdentifier) == id)
        {
            throw new SmpAdminException(StatusCodes.Status409Conflict, "OwnUser", $"You can not {action} your own user");
        }
    }

    private static string GetVersion(SmpUserInfo info)
    {
        var u = info.User;
        return SmpRecordVersion.Of(info.GroupIds, u.UserName, u.Email, u.FirstName, u.LastName, u.Description, u.Locale, u.Disabled ? "disabled" : null);
    }

    private static string? Trim(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();

    private void Apply(SmpUser user, UserRequest request)
    {
        user.UserName = request.UserName.Trim();
        user.Email = Trim(request.Email);
        user.FirstName = Trim(request.FirstName);
        user.LastName = Trim(request.LastName);
        user.Description = Trim(request.Description);
        user.Locale = Trim(request.Locale);
        user.Disabled = request.Disabled;
        _users.SetUserGroups(user, [.. request.GroupIds.OfType<string>()]);
    }

    /// <summary>
    /// Makes a change on the current user. Every login changes the user as well, so a change at the same time is no
    /// conflict to report: the change is made again.
    /// </summary>
    private async Task ChangeAsync(string id, Func<SmpUser, Task<IdentityResult>> change)
    {
        for (var attempt = 1; ; attempt++)
        {
            var user = await _users.FindByIdAsync(id) ?? throw NotFound(id);
            var result = await change(user);
            if (attempt < 5 && result.Errors.Any(e => e.Code == nameof(IdentityErrorDescriber.ConcurrencyFailure)))
            {
                continue;
            }

            SmpAdminException.ThrowIfFailed(result);
            return;
        }
    }
}
