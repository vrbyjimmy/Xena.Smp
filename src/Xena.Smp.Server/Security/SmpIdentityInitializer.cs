// Xena.Smp - .NET port of phoss-SMP (https://github.com/phax/phoss-smp). Copyright 2026-2027 Jakub Vrbata.
// Licensed under the Apache License, Version 2.0 (see LICENSE).

using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Xena.Smp.Data;
using Xena.Smp.Data.Entities;
using Xena.Smp.Data.Security;

namespace Xena.Smp.Server.Security;

/// <summary>
/// Creates the predefined roles and user groups and, in an empty database, the first administrator of <see cref="SmpServerOptions.InitialAdministrator"/>.
/// Safe when several nodes start at once.
/// </summary>
public sealed partial class SmpIdentityInitializer(
    IServiceScopeFactory scopeFactory,
    IDbContextFactory<SmpDbContext> contextFactory,
    SmpUserGroups userGroups,
    IOptions<SmpServerOptions> options,
    ILogger<SmpIdentityInitializer> logger)
{
    /// <summary>Creates the predefined roles and user groups and the first administrator.</summary>
    public async Task InitializeAsync(CancellationToken cancellationToken = default)
    {
        await using var clusterLock = await SmpClusterLock.AcquireAsync(contextFactory, SmpClusterLock.InitialAdministrator, cancellationToken);
        await using var scope = scopeFactory.CreateAsyncScope();
        await userGroups.CreatePredefinedAsync(cancellationToken);

        var admin = options.Value.InitialAdministrator;
        if (string.IsNullOrWhiteSpace(admin.UserName) || string.IsNullOrEmpty(admin.Password))
        {
            await using var database = await contextFactory.CreateDbContextAsync(cancellationToken);
            if (!await database.Users.AnyAsync(cancellationToken))
            {
                LogNoUser();
            }

            return;
        }

        var users = scope.ServiceProvider.GetRequiredService<UserManager<SmpUser>>();
        if ((await users.GetUsersInRoleAsync(SmpRoles.Administrator)).Count > 0)
        {
            return;
        }

        // deleted users count too: the database is not new
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        var userCount = await db.Users.CountAsync(cancellationToken);

        // the configured user without the role, as the only user and with the configured password, is the remains of a
        // start that failed in between; any other user is never promoted
        if (await users.FindByNameAsync(admin.UserName.Trim()) is { } existing)
        {
            if (userCount == 1 && await users.CheckPasswordAsync(existing, admin.Password))
            {
                Check(await users.AddToRoleAsync(existing, SmpRoles.Administrator), "make the first user an administrator");
            }

            return;
        }

        if (userCount > 0)
        {
            return;
        }

        var user = new SmpUser
        {
            UserName = admin.UserName.Trim(),
            Email = admin.UserName.Contains('@', StringComparison.Ordinal) ? admin.UserName.Trim() : null,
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

    [LoggerMessage(Level = LogLevel.Warning, Message = "The database has no user, so nobody can log in: set Smp:InitialAdministrator:UserName and Password and start again")]
    private partial void LogNoUser();

    [LoggerMessage(Level = LogLevel.Warning, Message = "Created the first administrator '{UserName}' of Smp:InitialAdministrator; remove the password from the configuration")]
    private partial void LogCreated(string userName);
}
