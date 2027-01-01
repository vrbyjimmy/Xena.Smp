// Xena.Smp - .NET port of phoss-SMP (https://github.com/phax/phoss-smp). Copyright 2026-2027 Jakub Vrbata.
// Licensed under the Apache License, Version 2.0 (see LICENSE).

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

namespace Xena.Smp.Server.Administration;

/// <summary>The API of the administration below <c>/api</c>, for its web application. It is part of the server, but not of a read-only node.</summary>
public static class SmpAdministration
{
    /// <summary>The start of all paths of the API; never a service group.</summary>
    public const string PathPrefix = "/api";

    /// <summary>Adds the logins and the API of the administration.</summary>
    public static IServiceCollection AddSmpAdministration(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.AddSmpLoginCookies();
        services.TryAddSingleton<SmpLoginRateLimiter>();
        services.TryAddScoped<SmpLoginService>();
        services.TryAddScoped<SmpUserAdministration>();
        services.TryAddScoped<SmpProblemFinder>();
        services.TryAddSingleton<SmpFormReader>();
        services.ConfigureHttpJsonOptions(o => SmpAdminJson.Configure(o.SerializerOptions));

        // the middleware answers with the reason
        services.Configure<RouteHandlerOptions>(o => o.ThrowOnBadRequest = true);
        return services;
    }

    /// <summary>Answers the calls of the API; any other request goes on to the next middleware.</summary>
    public static IApplicationBuilder UseSmpAdministration(this IApplicationBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);
        if (app.ApplicationServices.GetRequiredService<IOptions<SmpServerOptions>>().Value.ReadOnly)
        {
            return app;
        }

        return app.UseWhen(c => c.Request.Path.StartsWithSegments(PathPrefix, StringComparison.Ordinal), branch =>
        {
            branch.UseMiddleware<SmpAdminApiMiddleware>();
            branch.UseRouting();
            branch.UseAuthorization();
            branch.Use(async (context, next) =>
            {
                // before the body is read
                if (context.GetEndpoint()?.Metadata.GetMetadata<LimitAttemptsMetadata>() is not null)
                {
                    context.RequestServices.GetRequiredService<SmpLoginRateLimiter>().Count(context);
                }

                await next(context);
            });
            branch.UseEndpoints(e =>
            {
                var api = e.MapGroup(PathPrefix);
                SmpSessionEndpoints.Map(api);
                SmpAccountEndpoints.Map(api.MapGroup("/account").RequireAuthorization(SmpLoginCookies.UserPolicy));
                SmpSettingsEndpoints.Map(api);
                var administrators = api.MapGroup(string.Empty).RequireAuthorization(SmpLoginCookies.AdministratorPolicy);
                var users = api.MapGroup(string.Empty).RequireAuthorization(SmpLoginCookies.UserPolicy);
                SmpFormOptionsEndpoints.Map(users);
                SmpServiceGroupEndpoints.Map(users);
                SmpEndpointEndpoints.Map(users);
                SmpRedirectEndpoints.Map(users);
                SmpBusinessCardEndpoints.Map(users);
                SmpSharedDataEndpoints.Map(users, administrators);
                SmpSmlEndpoints.Map(users, administrators);
                SmpMigrationEndpoints.Map(users);
                SmpExchangeEndpoints.Map(users, administrators);
                SmpBulkChangeEndpoints.Map(administrators);
                SmpUserEndpoints.Map(administrators);
                SmpMonitoringEndpoints.Map(administrators);
                SmpSystemEndpoints.Map(users, administrators);
                SmpServerEndpoints.Map(administrators);
                SmpNetworkToolEndpoints.Map(administrators);
            });
        });
    }

    /// <summary>Counts every call of the endpoint as an attempt to guess a password or code.</summary>
    internal static RouteHandlerBuilder LimitAttempts(this RouteHandlerBuilder builder) => builder.WithMetadata(new LimitAttemptsMetadata());

    private sealed class LimitAttemptsMetadata;
}
