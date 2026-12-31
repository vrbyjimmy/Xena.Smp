// Xena.Smp - .NET port of phoss-SMP (https://github.com/phax/phoss-smp). Copyright 2026 Jakub Vrbata.
// Licensed under the Apache License, Version 2.0 (see LICENSE).

using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Xena.Smp.Data;
using Xena.Smp.Data.Entities;
using Xena.Smp.Data.Managers;

namespace Xena.Smp.Server.Security;

/// <summary>
/// Creates the roles and, in an empty database, the first administrator of <see cref="SmpServerOptions.InitialAdministrator"/>.
/// Safe when several nodes start at once.
/// </summary>
public sealed partial class SmpIdentityInitializer(
    IServiceScopeFactory scopeFactory,
    IDbContextFactory<SmpDbContext> contextFactory,
    TimeProvider time,
    IOptions<SmpServerOptions> options,
    ILogger<SmpIdentityInitializer> logger)
{
    /// <summary>Creates the roles and the first administrator.</summary>
    public async Task InitializeAsync(CancellationToken cancellationToken = default)
    {
        await using var clusterLock = await SmpClusterLock.AcquireAsync(contextFactory, SmpClusterLock.InitialAdministrator, cancellationToken);
        await using var scope = scopeFactory.CreateAsyncScope();
        var roles = scope.ServiceProvider.GetRequiredService<RoleManager<SmpRole>>();
        if (!await roles.RoleExistsAsync(SmpRoles.Administrator))
        {
            Check(await roles.CreateAsync(new SmpRole(SmpRoles.Administrator)), "create the role " + SmpRoles.Administrator);
        }

        var admin = options.Value.InitialAdministrator;
        if (string.IsNullOrWhiteSpace(admin.UserName) || string.IsNullOrEmpty(admin.Password))
        {
            return;
        }

        var users = scope.ServiceProvider.GetRequiredService<UserManager<SmpUser>>();
        if ((await users.GetUsersInRoleAsync(SmpRoles.Administrator)).Count > 0)
        {
            return;
        }

        // the configured user without the role, as the only user and with the configured password, is the remains of a
        // start that failed in between; any other user is never promoted
        if (await users.FindByNameAsync(admin.UserName.Trim()) is { } existing)
        {
            if (await users.Users.CountAsync(cancellationToken) == 1 && await users.CheckPasswordAsync(existing, admin.Password))
            {
                Check(await users.AddToRoleAsync(existing, SmpRoles.Administrator), "make the first user an administrator");
            }

            return;
        }

        if (await users.Users.AnyAsync(cancellationToken))
        {
            return;
        }

        var user = new SmpUser
        {
            UserName = admin.UserName.Trim(),
            Email = admin.UserName.Contains('@', StringComparison.Ordinal) ? admin.UserName.Trim() : null,
            CreationDateTime = time.GetUtcNow(),
        };
        Check(await users.CreateAsync(user, admin.Password), "create the first administrator");
        Check(await users.AddToRoleAsync(user, SmpRoles.Administrator), "make the first user an administrator");
        LogCreated(Rest.SmpPublicApiMiddleware.LogEscape(user.UserName));
    }

    private static void Check(IdentityResult result, string action)
    {
        if (!result.Succeeded)
        {
            throw new InvalidOperationException($"Failed to {action}: {string.Join("; ", result.Errors.Select(e => e.Description))}");
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Created the first administrator '{UserName}' of Smp:InitialAdministrator; remove the password from the configuration")]
    private partial void LogCreated(string userName);
}
