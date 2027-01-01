// Xena.Smp - .NET port of phoss-SMP (https://github.com/phax/phoss-smp). Copyright 2026-2027 Jakub Vrbata.
// Ports the JDBC managers of phoss-smp-backend-sql, Copyright Philip Helger and contributors.
// Licensed under the Apache License, Version 2.0 (see LICENSE).

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Xena.Smp.Audit;
using Xena.Smp.Data.Managers;
using Xena.Smp.Data.Security;
using Xena.Smp.Domain;
using Xena.Smp.Hooks;
using Npgsql;

namespace Xena.Smp.Data;

/// <summary>Registers the storage of the SMP.</summary>
public static class SmpDataServiceCollectionExtensions
{
    /// <summary>
    /// Adds the database and all managers. Register an <see cref="ICurrentUserProvider"/>, an
    /// <see cref="SmpTimeZone"/>, an <see cref="IRegistrationHook"/>, <see cref="ISmpChangeListener"/>s or <see cref="SmpSettingsDefaults"/> before
    /// to replace the defaults; they are used as singletons. The connection is made for PgBouncer in the transaction mode.
    /// </summary>
    public static IServiceCollection AddSmpData(this IServiceCollection services, string connectionString)
    {
        ArgumentException.ThrowIfNullOrEmpty(connectionString);

        // the connection goes through PgBouncer, which pools per transaction: no state of the session may be used, and the
        // reset of a session by Npgsql (DISCARD ALL) would hit the session of someone else
        connectionString = new NpgsqlConnectionStringBuilder(connectionString) { NoResetOnClose = true }.ConnectionString;
        services.AddDbContextFactory<SmpDbContext>(o => o.UseNpgsql(connectionString));
        services.AddLogging();
        services.TryAddSingleton(TimeProvider.System);
        services.TryAddSingleton(SmpTimeZone.Utc);
        services.TryAddSingleton<ICurrentUserProvider, NoCurrentUserProvider>();
        services.TryAddSingleton<ISmpAuditor, SmpDbAuditor>();
        services.TryAddSingleton<IRegistrationHook>(NullRegistrationHook.Instance);
        services.TryAddSingleton(new SmpSettingsDefaults(new SmpSettings()));
        services.TryAddSingleton<SmpManagerServices>();
        services.TryAddSingleton<ServiceGroupManager>();
        services.TryAddSingleton<ServiceInformationManager>();
        services.TryAddSingleton<RedirectManager>();
        services.TryAddSingleton<BusinessCardManager>();
        services.TryAddSingleton<TransportProfileManager>();
        services.TryAddSingleton<AccessPointManager>();
        services.TryAddSingleton<ParticipantMigrationManager>();
        services.TryAddSingleton<SmlInfoManager>();
        services.TryAddSingleton<LongRunningJobManager>();
        services.TryAddSingleton<SettingsManager>();
        services.TryAddSingleton<ApiTokenManager>();
        services.TryAddSingleton<SmpUserGroups>();
        services.TryAddSingleton<UserGroupManager>();
        services.TryAddSingleton<UserDirectory>();
        services.TryAddSingleton<AuditTrailReader>();
        services.TryAddSingleton<SystemMessageManager>();
        services.TryAddSingleton<AdminSessionManager>();
        services.TryAddSingleton<LogLevelManager>();
        services.TryAddSingleton<UserSettingsManager>();
        services.TryAddSingleton<SmpDatabaseInitializer>();
        return services;
    }
}
