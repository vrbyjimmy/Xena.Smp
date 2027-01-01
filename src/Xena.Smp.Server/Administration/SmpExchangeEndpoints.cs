// Xena.Smp - .NET port of phoss-SMP (https://github.com/phax/phoss-smp). Copyright 2026 Jakub Vrbata.
// Licensed under the Apache License, Version 2.0 (see LICENSE).

using System.Globalization;
using System.Security.Claims;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Options;
using Xena.Smp.Data.Managers;
using Xena.Smp.Paging;
using Xena.Smp.Server.Rest;

namespace Xena.Smp.Server.Administration;

/// <summary>Which service groups an export has.</summary>
public enum ExportSelection
{
    /// <summary>All.</summary>
    All,

    /// <summary>Those of an owner.</summary>
    Owner,

    /// <summary>Those that are being given to another SMP.</summary>
    OutboundMigrations,
}

/// <summary>An export to start.</summary>
public sealed record ExportRequest(ExportSelection What, string? OwnerId, bool IncludeBusinessCards);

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
            SetFileName(context, time.GetUtcNow());
            var current = SmpMigrationEndpoints.GetApiUser(user);
            return exchange.ExportByOwnerAsync(context, current.UserName, current);
        });
        api.MapGet("/export/service-group", (string id, HttpContext context, SmpFormReader forms, SmpExchangeApi exchange, ClaimsPrincipal user, TimeProvider time) =>
        {
            SetFileName(context, time.GetUtcNow());
            return exchange.ExportSpecificAsync(context, forms.ParseParticipant(id), SmpMigrationEndpoints.GetApiUser(user));
        });

        // of other users: in the background, and the file is kept for a while
        administrators.MapGet("/exports", async (int? skip, int? take, LongRunningJobManager jobs, UserDirectory directory, CancellationToken cancellationToken) =>
        {
            var page = await jobs.GetPageAsync(SmpUserEndpoints.GetPaging(skip, take), [SmpExchangeApi.ExportJobType], cancellationToken);
            var names = await directory.GetNamesAsync(page.Items.Select(j => j.UserId), cancellationToken);
            return new PagedResult<JobResponse>([.. page.Items.Select(j => SmpMonitoringEndpoints.ToSummary(j, names))], page.TotalCount);
        });
        administrators.MapPost("/exports", async (ExportRequest request, SmpExchangeApi exchange, ClaimsPrincipal user, CancellationToken cancellationToken) =>
        {
            if (request.What == ExportSelection.Owner && string.IsNullOrEmpty(request.OwnerId))
            {
                throw new SmpBadRequestException("The owner is missing");
            }

            return TypedResults.Accepted((string?)null, new StartedJobResponse(await exchange.StartExportAsync(
                request.What == ExportSelection.Owner ? request.OwnerId : null,
                request.What == ExportSelection.OutboundMigrations,
                request.IncludeBusinessCards,
                SmpMigrationEndpoints.GetApiUser(user).Id,
                cancellationToken)));
        });
        administrators.MapGet("/exports/{id}/file", async (string id, HttpContext context, LongRunningJobManager jobs, CancellationToken cancellationToken) =>
        {
            var job = await jobs.GetAsync(id, cancellationToken) is { JobType: SmpExchangeApi.ExportJobType, Success: true } found ? found : throw new SmpNotFoundException("There is no such export, or it failed");
            SetFileName(context, job.Start);
            context.Response.ContentType = "application/xml; charset=utf-8";
            await using var content = SmpExportFile.Open(job.Result);
            await content.CopyToAsync(context.Response.Body, cancellationToken);
        });

        // the file is the body
        administrators.MapPost("/import", async (
            string ownerId,
            [FromQuery(Name = SmpExchangeApi.ParamOverwriteExisting)] bool? overwrite,
            [FromQuery(Name = SmpExchangeApi.ParamDryRun)] bool? dryRun,
            HttpContext context, SmpExchangeApi exchange, IOptions<SmpServerOptions> options, ClaimsPrincipal user) =>
        {
            var file = await SmpRestIo.ReadXmlAsync(context, options.Value.Rest.MaxImportBodySize);
            return TypedResults.Accepted((string?)null, new StartedJobResponse(
                await exchange.StartImportAsync(ownerId, file, overwrite == true, dryRun == true, SmpMigrationEndpoints.GetApiUser(user).Id, context.RequestAborted)));
        });
        administrators.MapGet("/import/{id}", async (string id, LongRunningJobManager jobs, CancellationToken cancellationToken) =>
            await jobs.GetAsync(id, cancellationToken) is { JobType: SmpExchangeApi.ImportJobType } job
                ? SmpExchangeApi.ReadImportReport(job.Result)
                : throw SmpMonitoringEndpoints.NoJob(id));
    }

    private static void SetFileName(HttpContext context, DateTimeOffset time)
    {
        var name = $"smp-data-{time.ToUniversalTime().ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture)}.xml";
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
