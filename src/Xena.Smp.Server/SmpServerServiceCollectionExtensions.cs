// Xena.Smp - .NET port of phoss-SMP (https://github.com/phax/phoss-smp). Copyright 2026-2027 Jakub Vrbata.
// Licensed under the Apache License, Version 2.0 (see LICENSE).

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.DataProtection.KeyManagement;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.ResponseCompression;
using Xena.Smp.Data;
using Xena.Smp.Domain;
using Xena.Smp.Data.Entities;
using Xena.Smp.Data.Managers;
using Xena.Smp.Data.Security;
using Xena.Smp.Hooks;
using Xena.Smp.Server.Administration;
using Xena.Smp.Server.Caching;
using Xena.Smp.Server.PeppolDirectory;
using Xena.Smp.Server.Rest;
using Xena.Smp.Server.Security;
using Xena.Smp.Server.Sml;
using Xena.Smp.Server.Telemetry;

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

                o.CompleteTruststores(Environment.CurrentDirectory);
            })
            .Validate(o => AreOptionsValid(o), "Smp:IdentifierType, Smp:RestType, Smp:PublicUrlMode, Smp:TrustedProxies or Smp:TimeZone is invalid, or Smp:PublicUrl is no https URL")
            .Validate(o => AreOutboundOptionsValid(o), "Smp:Sml:LogicalAddress or Smp:HttpProxy:Address is no http or https URL, Smp:DnsCheck:Servers has something else than IP addresses, or a number or time of Smp:Rest, Smp:Sml, Smp:Directory, Smp:DnsCheck or Smp:Jobs is out of range")
            .Validate(o => o.Administration.SessionTimeout >= TimeSpan.FromMinutes(1) && o.Administration.LongestSession >= o.Administration.SessionTimeout && o.Administration.LoginAttemptsPerMinute >= 0 && !string.IsNullOrWhiteSpace(o.Administration.TwoFactorIssuer)
                && !o.Administration.TwoFactorIssuer.Contains(':', StringComparison.Ordinal), "Smp:Administration:SessionTimeout is less than a minute, LongestSession is shorter than SessionTimeout, LoginAttemptsPerMinute is negative, or TwoFactorIssuer is empty or has a colon")
            .Validate(o => !o.HrEDelivery.Enabled || (o.RestType == "bdxr" && SgPredefinedCustomProperty.HrOib.IsValueValid(o.HrEDelivery.AccessPointOib)), "Smp:HrEDelivery needs the Smp:RestType 'bdxr' and an AccessPointOib of 11 digits")
            .Validate(o => o.Mail.IsValid, "Smp:Mail:From or To is no e-mail address, or Port or Timeout is out of range")
            .Validate(o => o.Appearance.IsValid, "Smp:Appearance:ApplicationName or DirectoryName is empty, LogoUrl is no https URL, or ImprintUrl is no http, https or mailto URL")
            .Validate(o => o.OpenTelemetry.IsValid, "Smp:OpenTelemetry:Endpoint is no http or https URL, or MetricsInterval is not between 1 second and 1 day")
            .ValidateOnStart();
        services.AddSmpTelemetry(configuration);

        services.TryAddSingleton(TimeProvider.System);
        services.TryAddSingleton(p => p.GetRequiredService<IOptions<SmpServerOptions>>().Value.GetTimeZone());
        services.TryAddSingleton<SmpGarnetConnection>();
        services.TryAddSingleton<SmpCacheEpoch>();
        services.TryAddSingleton<ISmpPublicDataSource, SmpPublicDataSource>();
        services.TryAddSingleton<SmpPublicDataCache>();
        services.TryAddSingleton<SmpSigningKey>();

        // drops cached data on all nodes after each change
        services.AddSingleton<ISmpChangeListener, SmpCacheInvalidator>();

        // the SML and the Peppol Directory; whether they are used is a runtime setting
        services.TryAddSingleton<SmpCertificateStores>();
        services.TryAddSingleton(p => new SmpOutboundHttp(p.GetRequiredService<SmpSigningKey>(), p.GetRequiredService<SmpCertificateStores>(), p.GetRequiredService<IOptions<SmpServerOptions>>()));
        services.TryAddSingleton<SmpIdentifierNames>();
        services.TryAddSingleton<SmpPeriodicTasks>();
        services.AddHostedService<SmpFileWatcher>();
        services.TryAddSingleton<SmpStatistics>();
        services.AddHostedService(p => p.GetRequiredService<SmpStatistics>());

        // the log levels of the database come over those of the configuration
        services.TryAddSingleton<SmpLogLevels>();
        services.AddSingleton<IPostConfigureOptions<LoggerFilterOptions>>(p => p.GetRequiredService<SmpLogLevels>());
        services.AddSingleton<IOptionsChangeTokenSource<LoggerFilterOptions>>(p => p.GetRequiredService<SmpLogLevels>());
        services.TryAddSingleton<SmpLogLevelWatcher>();
        services.AddHostedService(p => p.GetRequiredService<SmpLogLevelWatcher>());

        // errors by e-mail
        services.TryAddSingleton<SmpErrorLog>();
        services.AddSingleton<ILoggerProvider>(p => p.GetRequiredService<SmpErrorLog>());
        services.TryAddSingleton<SmpErrorMailer>();
        services.AddHostedService(p => p.GetRequiredService<SmpErrorMailer>());
        services.TryAddSingleton<SmlConnector>();
        services.TryAddSingleton<IRegistrationHook, SmlRegistrationHook>();
        services.TryAddSingleton<SmlPublisherRegistration>();
        services.TryAddSingleton<SmlReconciliation>();
        services.TryAddSingleton<INaptrResolver, NaptrResolver>();
        services.TryAddSingleton<SmpDnsChecker>();
        services.TryAddSingleton<SmpRemoteQueryApi>();
        services.TryAddSingleton<SmpDirectoryClient>();
        services.TryAddSingleton<SmpDirectoryUpdater>();
        services.TryAddSingleton<SmpDirectoryPush>();
        services.AddSingleton<ISmpChangeListener>(p => p.GetRequiredService<SmpDirectoryUpdater>());
        services.TryAddSingleton(p => new SmpSettingsDefaults(p.GetRequiredService<IOptions<SmpServerOptions>>().Value.Settings));

        // the audit names the user of the request
        services.AddHttpContextAccessor();
        services.TryAddSingleton<ICurrentUserProvider, SmpHttpCurrentUserProvider>();
        services.AddSmpData(connectionString);
        services.AddSmpIdentity();
        services.AddSmpAdministration();
        services.TryAddSingleton<SmpIdentityInitializer>();
        services.TryAddSingleton<SmpApiAuthenticator>();
        services.TryAddSingleton<SmpServiceGroupApi>();
        services.TryAddSingleton<SmpAccessPointApi>();
        services.TryAddSingleton<SmpBackgroundWork>();
        services.AddHostedService(p => p.GetRequiredService<SmpBackgroundWork>());
        services.TryAddSingleton<SmpJobRunner>();
        services.TryAddSingleton<SmpBulkChangeApi>();
        services.TryAddSingleton<SmpExchangeApi>();
        services.TryAddSingleton<SmpMigrationApi>();
        services.TryAddSingleton<SmpHealthEndpoints>();

        // the order is the preference when a client takes several: zstd, and gzip for the clients without it
        services.AddResponseCompression(o =>
        {
            o.EnableForHttps = true;
            o.Providers.Add<ZstandardCompressionProvider>();
            o.Providers.Add<GzipCompressionProvider>();
        });
        services.AddDataProtection()
            .SetApplicationName(DataProtectionApplicationName)
            .PersistKeysToDbContext<SmpDbContext>();

        // a read-only node has no logins and must not write a key
        services.AddOptions<KeyManagementOptions>().Configure<IOptions<SmpServerOptions>>((keys, options) => keys.AutoGenerateKeys = !options.Value.ReadOnly);
        return services;
    }

    /// <summary>
    /// Migrates the database, creates the predefined data, the roles and, in an empty database, the first
    /// administrator. Safe when several nodes start at once. A read-only node changes nothing and only checks that the
    /// database is up to date.
    /// </summary>
    /// <exception cref="InvalidOperationException">A read-only node, and another node has to bring the database up to date first.</exception>
    public static async Task InitializeSmpAsync(this IServiceProvider services, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(services);
        var database = services.GetRequiredService<SmpDatabaseInitializer>();
        if (services.GetRequiredService<IOptions<SmpServerOptions>>().Value.ReadOnly)
        {
            await database.CheckAsync(cancellationToken);
            return;
        }

        await database.InitializeAsync(cancellationToken);
        await services.GetRequiredService<SmpIdentityInitializer>().InitializeAsync(cancellationToken);
    }

    /// <summary>
    /// Requires HTTPS, compresses the responses and answers the public page, the reference of the REST API, <c>/ping</c>, <c>/smp-status/</c>, <c>/smp-ready</c>, the API and the web application of the administration, the management REST API and the public read REST
    /// API; any other request goes on to the next middleware.
    /// </summary>
    public static IApplicationBuilder UseSmpServer(this IApplicationBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);
        app.UseMiddleware<SmpTelemetryMiddleware>();
        app.UseMiddleware<SmpHttpsMiddleware>();
        app.UseResponseCompression();
        var health = app.ApplicationServices.GetRequiredService<SmpHealthEndpoints>();
        app.Use(async (context, next) =>
        {
            var path = context.Request.Path;
            if (HttpMethods.IsGet(context.Request.Method) || HttpMethods.IsHead(context.Request.Method))
            {
                if (path.Equals("/ping", StringComparison.Ordinal) || path.Equals("/ping/", StringComparison.Ordinal))
                {
                    SmpTelemetry.SetRoute(context, "/ping");
                    context.Response.Headers.CacheControl = "no-cache, no-store, must-revalidate";
                    await context.Response.WriteAsync("pong", context.RequestAborted);
                    return;
                }

                if (path.Equals("/smp-status", StringComparison.Ordinal) || path.Equals("/smp-status/", StringComparison.Ordinal))
                {
                    SmpTelemetry.SetRoute(context, "/smp-status");
                    await health.WriteStatusAsync(context);
                    return;
                }

                if (path.Equals("/smp-ready", StringComparison.Ordinal) || path.Equals("/smp-ready/", StringComparison.Ordinal))
                {
                    SmpTelemetry.SetRoute(context, "/smp-ready");
                    await health.WriteReadyAsync(context);
                    return;
                }
            }

            await next(context);
        });
        app.UseSmpContentSecurityReports();
        app.UseSmpPublicPage();
        app.UseSmpApiReference();
        app.UseSmpRestApiBelowApi();
        app.UseSmpAdministration();
        app.UseSmpWebApplication();
        app.UseMiddleware<SmpManagementApiMiddleware>();
        return app.UseSmpPublicApi();
    }

    /// <summary>Answers the public read REST API; place it after routing of the other parts of the application.</summary>
    public static IApplicationBuilder UseSmpPublicApi(this IApplicationBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);
        return app.UseMiddleware<SmpPublicApiMiddleware>();
    }

    private static bool AreOutboundOptionsValid(SmpServerOptions options)
    {
        var limit = TimeSpan.FromDays(1);
        return (string.IsNullOrWhiteSpace(options.Sml.LogicalAddress) || (Uri.TryCreate(options.Sml.LogicalAddress, UriKind.Absolute, out var url) && url.Scheme is "http" or "https"))
            && options.Sml.RequestTimeout >= TimeSpan.Zero && options.Sml.RequestTimeout <= limit
            && options.Sml.ConnectTimeout > TimeSpan.Zero && options.Sml.ConnectTimeout <= limit
            && options.Directory.ConnectTimeout > TimeSpan.Zero && options.Directory.ConnectTimeout <= limit
            && (string.IsNullOrWhiteSpace(options.HttpProxy.Address) || (Uri.TryCreate(options.HttpProxy.Address, UriKind.Absolute, out var proxy) && proxy.Scheme is "http" or "https"))
            && options.Sml.SyncPageDelay >= TimeSpan.Zero && options.Sml.SyncPageDelay <= limit
            && options.Sml.SyncRetentionDays is >= 0 and <= 36500
            && options.Jobs.ExportRetentionDays is >= 0 and <= 36500
            && options.Jobs.ImportRetentionDays is >= 0 and <= 36500
            && options.Sml.RepairChunkSize is >= 1 and <= 10_000
            && options.Rest.RemoteQueryParallelism is >= 1 and <= 1000
            && options.Sml.Parallelism is >= 1 and <= 1000
            && options.Directory.RequestTimeout >= TimeSpan.Zero && options.Directory.RequestTimeout <= limit
            && options.Directory.Parallelism is >= 1 and <= 1000
            && options.Rest.RemoteQueryTimeout > TimeSpan.Zero && options.Rest.RemoteQueryTimeout <= limit
            && options.DnsCheck.Parallelism is >= 1 and <= 1000
            && options.DnsCheck.Servers.All(s => System.Net.IPAddress.TryParse(s, out _));
    }

    private static bool AreOptionsValid(SmpServerOptions options)
    {
        try
        {
            _ = options.GetIdentifierType();
            _ = options.GetRestType();
            _ = options.GetPublicUrlMode();
            _ = options.GetTrustedProxies();
            _ = options.GetTimeZone();
            return options.GetPublicUrlMode() != SmpPublicUrlMode.Default || string.IsNullOrWhiteSpace(options.PublicUrl)
                || (Uri.TryCreate(options.PublicUrl, UriKind.Absolute, out var url) && url.Scheme == Uri.UriSchemeHttps);
        }
        catch (InvalidOperationException)
        {
            return false;
        }
    }
}
