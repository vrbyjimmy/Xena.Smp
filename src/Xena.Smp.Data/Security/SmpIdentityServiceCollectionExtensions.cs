// Xena.Smp - .NET port of phoss-SMP (https://github.com/phax/phoss-smp). Copyright 2026-2027 Jakub Vrbata.
// Keeps the data of phoss-SMP and of its library ph-oton, Copyright Philip Helger and contributors.
// Licensed under the Apache License, Version 2.0 (see LICENSE).

using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Xena.Smp.Data.Entities;

namespace Xena.Smp.Data.Security;

/// <summary>Registers ASP.NET Core Identity on the tables of phoss-SMP.</summary>
public static class SmpIdentityServiceCollectionExtensions
{
    /// <summary>Adds the users, roles and two-factor logins, after <see cref="SmpDataServiceCollectionExtensions.AddSmpData"/>.</summary>
    public static IdentityBuilder AddSmpIdentity(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.TryAddScoped<ILookupNormalizer, SmpLookupNormalizer>();
        services.TryAddScoped<IPasswordHasher<SmpUser>, SmpPasswordHasher>();

        // no provider for codes sent by e-mail or phone: they would be a second factor that phoss-SMP does not have
        return services.AddIdentityCore<SmpUser>(o =>
            {
                o.User.RequireUniqueEmail = false;

                // phoss-SMP allows every character
                o.User.AllowedUserNameCharacters = string.Empty;
                o.Lockout.AllowedForNewUsers = true;
                o.Lockout.MaxFailedAccessAttempts = 5;
                o.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(5);
            })
            .AddRoles<SmpRole>()
            .AddUserStore<SmpUserStore>()
            .AddRoleStore<SmpRoleStore>()
            .AddUserManager<SmpUserManager>()
            .AddTokenProvider<DataProtectorTokenProvider<SmpUser>>(TokenOptions.DefaultProvider)
            .AddTokenProvider<SmpAuthenticatorTokenProvider>(TokenOptions.DefaultAuthenticatorProvider);
    }
}

/// <summary>Leaves names as they are: the stores ignore case themselves, and the exact name comes first.</summary>
public sealed class SmpLookupNormalizer : ILookupNormalizer
{
    /// <inheritdoc/>
    public string? NormalizeName(string? name) => name;

    /// <inheritdoc/>
    public string? NormalizeEmail(string? email) => email;
}

/// <summary>The manager of ASP.NET Core Identity with the recovery codes of phoss-SMP, which counts every failed login.</summary>
public sealed class SmpUserManager(
    IUserStore<SmpUser> store,
    IOptions<IdentityOptions> optionsAccessor,
    IPasswordHasher<SmpUser> passwordHasher,
    IEnumerable<IUserValidator<SmpUser>> userValidators,
    IEnumerable<IPasswordValidator<SmpUser>> passwordValidators,
    ILookupNormalizer keyNormalizer,
    IdentityErrorDescriber errors,
    IServiceProvider services,
    ILogger<SmpUserManager> logger)
    : UserManager<SmpUser>(store, optionsAccessor, passwordHasher, userValidators, passwordValidators, keyNormalizer, errors, services, logger)
{
    /// <summary>Counts a failed login. The one of ASP.NET Core Identity counts failures at the same time only once.</summary>
    public override Task<IdentityResult> AccessFailedAsync(SmpUser user) => CountLoginAsync(user, failed: true);

    /// <summary>Starts the count of failed logins again.</summary>
    public override async Task<IdentityResult> ResetAccessFailedCountAsync(SmpUser user)
        => await GetAccessFailedCountAsync(user) == 0 ? IdentityResult.Success : await CountLoginAsync(user, failed: false);

    /// <summary>
    /// Puts the user into exactly these user groups with the next <see cref="UserManager{TUser}.CreateAsync(TUser)"/> or
    /// <see cref="UserManager{TUser}.UpdateAsync"/>.
    /// </summary>
    public void SetUserGroups(SmpUser user, IReadOnlyCollection<string> groupIds)
    {
        ThrowIfDisposed();
        ArgumentNullException.ThrowIfNull(user);
        ArgumentNullException.ThrowIfNull(groupIds);
        ((SmpUserStore)Store).SetGroups(user, groupIds);
    }

    /// <summary>
    /// Removes the two-factor login with its secret and recovery codes, and ends the logins of the user. Unlike
    /// <see cref="UserManager{TUser}.SetTwoFactorEnabledAsync"/> it leaves no secret that waits for its confirmation.
    /// </summary>
    public Task<IdentityResult> RemoveTwoFactorAsync(SmpUser user)
    {
        ThrowIfDisposed();
        ArgumentNullException.ThrowIfNull(user);
        ((SmpUserStore)Store).RemoveTwoFactor(user);
        return UpdateSecurityStampAsync(user);
    }

    /// <summary>
    /// Switches the two-factor login on with new recovery codes, both or nothing, and ends the logins of the user.
    /// <see cref="UserManager{TUser}.SetTwoFactorEnabledAsync"/> would leave a user without codes when the user is
    /// changed before they are saved.
    /// </summary>
    public async Task<(IdentityResult Result, IReadOnlyList<string> RecoveryCodes)> EnableTwoFactorAsync(SmpUser user, int recoveryCodeCount)
    {
        ThrowIfDisposed();
        ArgumentNullException.ThrowIfNull(user);
        var store = (SmpUserStore)Store;
        string[] codes = [.. Enumerable.Range(0, recoveryCodeCount).Select(_ => CreateTwoFactorRecoveryCode())];
        await store.SetTwoFactorEnabledAsync(user, true, CancellationToken);
        await store.ReplaceCodesAsync(user, codes, CancellationToken);
        return (await UpdateSecurityStampAsync(user), codes);
    }

    /// <summary>
    /// Uses up a recovery code. The one of ASP.NET Core Identity also saves the user, and reports a failure when the
    /// user was changed at the same time, although the code is gone by then.
    /// </summary>
    public override async Task<IdentityResult> RedeemTwoFactorRecoveryCodeAsync(SmpUser user, string code)
    {
        ThrowIfDisposed();
        ArgumentNullException.ThrowIfNull(user);
        return await ((SmpUserStore)Store).RedeemCodeAsync(user, code, CancellationToken)
            ? IdentityResult.Success
            : IdentityResult.Failed(ErrorDescriber.RecoveryCodeRedemptionFailed());
    }

    private async Task<IdentityResult> CountLoginAsync(SmpUser user, bool failed)
    {
        ThrowIfDisposed();
        var lockout = Options.Lockout;
        return await ((SmpUserStore)Store).CountLoginAsync(user, failed, lockout.MaxFailedAccessAttempts, DateTimeOffset.UtcNow + lockout.DefaultLockoutTimeSpan, CancellationToken)
            ? IdentityResult.Success
            : IdentityResult.Failed(ErrorDescriber.ConcurrencyFailure());
    }

    /// <inheritdoc/>
    protected override string CreateTwoFactorRecoveryCode() => SmpTotp.CreateRecoveryCode();
}

/// <summary>
/// The codes of authenticator apps. Unlike the provider of ASP.NET Core Identity it accepts each code only once, as
/// phoss-SMP does.
/// </summary>
public sealed class SmpAuthenticatorTokenProvider(IUserStore<SmpUser> store, TimeProvider time) : IUserTwoFactorTokenProvider<SmpUser>
{
    /// <inheritdoc/>
    public async Task<bool> CanGenerateTwoFactorTokenAsync(UserManager<SmpUser> manager, SmpUser user)
    {
        ArgumentNullException.ThrowIfNull(manager);
        return !string.IsNullOrEmpty(await manager.GetAuthenticatorKeyAsync(user));
    }

    /// <summary>Always empty: the app of the user makes the code.</summary>
    public Task<string> GenerateAsync(string purpose, UserManager<SmpUser> manager, SmpUser user) => Task.FromResult(string.Empty);

    /// <summary>Whether the code is right and was not used before; uses it up.</summary>
    public async Task<bool> ValidateAsync(string purpose, string token, UserManager<SmpUser> manager, SmpUser user)
    {
        ArgumentNullException.ThrowIfNull(manager);
        return await manager.GetAuthenticatorKeyAsync(user) is { Length: > 0 } key
            && SmpTotp.FindTimeSlot(key, token, time.GetUtcNow()) is { } slot
            && await ((SmpUserStore)store).UseTimeSlotAsync(user, key, slot, CancellationToken.None);
    }
}
