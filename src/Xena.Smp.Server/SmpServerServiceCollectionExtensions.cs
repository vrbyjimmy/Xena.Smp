// Xena.Smp - .NET port of phoss-SMP (https://github.com/phax/phoss-smp). Copyright 2026 Jakub Vrbata.
// Licensed under the Apache License, Version 2.0 (see LICENSE).

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using Xena.Smp.Data;
using Xena.Smp.Hooks;
using Xena.Smp.Server.Caching;
using Xena.Smp.Server.Rest;

namespace Xena.Smp.Server;

/// <summary>Registers the SMP server.</summary>
public static class SmpServerServiceCollectionExtensions
{
    /// <summary>The application name of the Data Protection keys, the same on every node.</summary>
    public const string DataProtectionApplicationName = "Xena.Smp";

    /// <summary>
    /// Adds the storage, the cache, the signing key and the Data Protection keys in PostgreSQL. The database is
    /// <c>ConnectionStrings:Smp</c>; Garnet is <c>Smp:Cache:Garnet</c> or <c>ConnectionStrings:Garnet</c>.
    /// </summary>
    public static IServiceCollection AddSmpServer(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        var connectionString = configuration.GetConnectionString("Smp")
            ?? throw new InvalidOperationException("ConnectionStrings:Smp is not configured");
        services.AddOptions<SmpServerOptions>()
            .Bind(configuration.GetSection(SmpServerOptions.SectionName))
            .PostConfigure(o =>
            {
                if (string.IsNullOrWhiteSpace(o.Cache.Garnet))
                {
                    o.Cache.Garnet = configuration.GetConnectionString("Garnet");
                }
            })
            .Validate(o => AreOptionsValid(o), "Smp:IdentifierType, Smp:RestType or Smp:PublicUrlMode is unknown")
            .ValidateOnStart();

        services.TryAddSingleton(TimeProvider.System);
        services.TryAddSingleton<SmpGarnetConnection>();
        services.TryAddSingleton<SmpCacheEpoch>();
        services.TryAddSingleton<ISmpPublicDataSource, SmpPublicDataSource>();
        services.TryAddSingleton<SmpPublicDataCache>();
        services.TryAddSingleton<SmpSigningKey>();

        // drops cached data on all nodes after each change
        services.AddSingleton<ISmpChangeListener, SmpCacheInvalidator>();
        services.AddSmpData(connectionString);
        services.AddDataProtection()
            .SetApplicationName(DataProtectionApplicationName)
            .PersistKeysToDbContext<SmpDbContext>();
        return services;
    }

    /// <summary>Answers the public read REST API; place it after routing of the other parts of the application.</summary>
    public static IApplicationBuilder UseSmpPublicApi(this IApplicationBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);
        return app.UseMiddleware<SmpPublicApiMiddleware>();
    }

    private static bool AreOptionsValid(SmpServerOptions options)
    {
        try
        {
            _ = options.GetIdentifierType();
            _ = options.GetRestType();
            _ = options.GetPublicUrlMode();
            return options.GetPublicUrlMode() != SmpPublicUrlMode.Default || string.IsNullOrWhiteSpace(options.PublicUrl)
                || Uri.TryCreate(options.PublicUrl, UriKind.Absolute, out _);
        }
        catch (InvalidOperationException)
        {
            return false;
        }
    }
}
