// Xena.Smp - .NET port of phoss-SMP (https://github.com/phax/phoss-smp). Copyright 2026 Jakub Vrbata.
// Licensed under the Apache License, Version 2.0 (see LICENSE).

using System.Globalization;
using System.Security.Claims;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Options;
using Xena.Smp.Server.Rest;

namespace Xena.Smp.Server.Administration;

/// <summary>
/// The export and import of service groups in the exchange XML, with the query parameters and answers of the REST API
/// (<see cref="SmpExchangeApi"/>).
/// </summary>
internal static class SmpExchangeEndpoints
{
    public static void Map(IEndpointRouteBuilder api, IEndpointRouteBuilder administrators)
    {
        // a user gets the own ones, or a single one of them
        api.MapGet("/export/own", (HttpContext context, SmpExchangeApi exchange, ClaimsPrincipal user, TimeProvider time) =>
        {
            SetFileName(context, time);
            var current = SmpMigrationEndpoints.GetApiUser(user);
            return exchange.ExportByOwnerAsync(context, current.UserName, current);
        });
        api.MapGet("/export/service-group", (string id, HttpContext context, SmpFormReader forms, SmpExchangeApi exchange, ClaimsPrincipal user, TimeProvider time) =>
        {
            SetFileName(context, time);
            return exchange.ExportSpecificAsync(context, forms.ParseParticipant(id), SmpMigrationEndpoints.GetApiUser(user));
        });
        administrators.MapGet("/export/all", (HttpContext context, SmpExchangeApi exchange, ClaimsPrincipal user, TimeProvider time) =>
        {
            SetFileName(context, time);
            return exchange.ExportAllAsync(context, SmpMigrationEndpoints.GetApiUser(user));
        });
        administrators.MapGet("/export/owner", (string ownerId, HttpContext context, SmpExchangeApi exchange, ClaimsPrincipal user, TimeProvider time) =>
        {
            SetFileName(context, time);
            return exchange.ExportByOwnerAsync(context, ownerId, SmpMigrationEndpoints.GetApiUser(user));
        });
        administrators.MapGet("/export/outbound-migrations", (HttpContext context, SmpExchangeApi exchange, ClaimsPrincipal user, TimeProvider time) =>
        {
            SetFileName(context, time);
            return exchange.ExportOutboundMigrationsInProgressAsync(context, SmpMigrationEndpoints.GetApiUser(user));
        });

        // the file is the body
        administrators.MapPost("/import", async (string ownerId, HttpContext context, SmpExchangeApi exchange, IOptions<SmpServerOptions> options, ClaimsPrincipal user) =>
            await exchange.ImportAsync(context, ownerId, await SmpRestIo.ReadXmlAsync(context, options.Value.Rest.MaxImportBodySize), SmpMigrationEndpoints.GetApiUser(user)));
    }

    private static void SetFileName(HttpContext context, TimeProvider time)
    {
        var name = $"smp-data-{time.GetUtcNow().ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture)}.xml";
        context.Response.OnStarting(() =>
        {
            if (context.Response.StatusCode == StatusCodes.Status200OK)
            {
                context.Response.Headers.ContentDisposition = $"attachment; filename=\"{name}\"";
            }

            return Task.CompletedTask;
        });
    }
}
