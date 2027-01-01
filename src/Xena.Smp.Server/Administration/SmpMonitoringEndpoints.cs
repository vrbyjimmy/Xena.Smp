// Xena.Smp - .NET port of phoss-SMP (https://github.com/phax/phoss-smp). Copyright 2026 Jakub Vrbata.
// Licensed under the Apache License, Version 2.0 (see LICENSE).

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Xena.Smp.Data;
using Xena.Smp.Data.Managers;
using Xena.Smp.Paging;
using Xena.Smp.Server.Rest;

namespace Xena.Smp.Server.Administration;

/// <summary>The system message as administrators enter it.</summary>
public sealed record SystemMessageRequest
{
    /// <summary>The kind.</summary>
    public required SystemMessageType Type { get; init; }

    /// <summary>The text; empty = no message.</summary>
    public required string? Message { get; init; }
}

/// <summary>An entry of the audit trail with the login name of its user.</summary>
public sealed record AuditEntryResponse(int Id, DateTimeOffset DateTime, string UserId, string? UserName, string Type, bool Success, string? Action);

/// <summary>A page of the audit trail.</summary>
/// <param name="Items">The entries, the newest first.</param>
/// <param name="Next">The value of <c>before</c> for the next page, or <c>null</c> when this is the last one.</param>
public sealed record AuditPageResponse(IReadOnlyList<AuditEntryResponse> Items, int? Next);

/// <summary>A finished job; the list leaves out the result.</summary>
public sealed record JobResponse(
    string Id, string JobType, string Description, DateTimeOffset Start, DateTimeOffset End, bool Success, string UserId, string? UserName, string? ResultType, string? Result);

/// <summary>What runs now, on any node.</summary>
/// <param name="Sml">A comparison with the SML, or a repair of its differences.</param>
/// <param name="DirectoryPush">All business cards are being sent to the Peppol Directory.</param>
/// <param name="Import">An import of service groups.</param>
/// <param name="Export">An export of service groups.</param>
/// <param name="BulkChange">A bulk change of endpoints or owners.</param>
public sealed record RunningJobsResponse(bool Sml, bool DirectoryPush, bool Import, bool Export, bool BulkChange);

/// <summary>The audit trail, the results of long running jobs and the change of the system message, for administrators.</summary>
internal static class SmpMonitoringEndpoints
{
    private static readonly long[] BulkChangeLocks =
    [
        SmpClusterLock.EndpointUrlBulkChange, SmpClusterLock.EndpointTechnicalContactUrlBulkChange, SmpClusterLock.EndpointServiceValidityBulkChange,
        SmpClusterLock.EndpointCertificateBulkChange, SmpClusterLock.ServiceGroupOwnerBulkChange,
    ];

    public static void Map(IEndpointRouteBuilder api)
    {
        api.MapGet("/audit", async (
            int? before, int? take, DateTimeOffset? from, DateTimeOffset? to, string? userId, string? type, bool? success, string? text,
            AuditTrailReader reader, UserDirectory directory, CancellationToken cancellationToken) =>
        {
            var size = SmpUserEndpoints.GetTake(take);
            var entries = await reader.GetAsync(new SmpAuditFilter(from, to, userId, type, success, text), before, size + 1, cancellationToken);
            var page = entries.Take(size).ToList();
            var names = await directory.GetNamesAsync(page.Select(e => e.UserId), cancellationToken);
            return new AuditPageResponse(
                page.ConvertAll(e => new AuditEntryResponse(e.Id, e.DateTime, e.UserId, names.GetValueOrDefault(e.UserId), e.Type, e.Success, e.Action)),
                entries.Count > size ? page[^1].Id : null);
        });

        api.MapPut("/system-message", async (SystemMessageRequest request, SystemMessageManager messages, CancellationToken cancellationToken) =>
        {
            await messages.SetAsync(request.Type, request.Message, cancellationToken);
            return await messages.GetAsync(cancellationToken);
        });

        api.MapGet("/jobs", async (string? type, int? skip, int? take, LongRunningJobManager jobs, UserDirectory directory, CancellationToken cancellationToken) =>
        {
            var page = await jobs.GetPageAsync(SmpUserEndpoints.GetPaging(skip, take), type is null ? null : [type], cancellationToken);
            var names = await directory.GetNamesAsync(page.Items.Select(j => j.UserId), cancellationToken);
            return new PagedResult<JobResponse>([.. page.Items.Select(j => ToSummary(j, names))], page.TotalCount);
        });

        // on any node; a finished one is in the list
        api.MapGet("/jobs/running", async (IDbContextFactory<SmpDbContext> contextFactory, CancellationToken cancellationToken) =>
        {
            var held = await SmpClusterLock.GetHeldAsync(
                contextFactory,
                [SmpClusterLock.SmlReconciliation, SmpClusterLock.DirectoryPush, SmpClusterLock.ServiceGroupImport, SmpClusterLock.ServiceGroupExport, .. BulkChangeLocks],
                cancellationToken);
            return new RunningJobsResponse(
                held.Contains(SmpClusterLock.SmlReconciliation),
                held.Contains(SmpClusterLock.DirectoryPush),
                held.Contains(SmpClusterLock.ServiceGroupImport),
                held.Contains(SmpClusterLock.ServiceGroupExport),
                BulkChangeLocks.Any(held.Contains));
        });
        api.MapGet("/jobs/{id}", async (string id, LongRunningJobManager jobs, UserDirectory directory, CancellationToken cancellationToken) =>
        {
            var job = await jobs.GetAsync(id, cancellationToken) ?? throw NoJob(id);
            if (job.JobType == SmpExchangeApi.ExportJobType && job.Success)
            {
                // the file is not for reading
                job = job with { ResultType = LongRunningJobManager.ResultText, Result = SmpExportFile.Describe(job.Result) };
            }

            return ToResponse(job, await directory.GetNamesAsync([job.UserId], cancellationToken));
        });
        api.MapDelete("/jobs/{id}", async (string id, LongRunningJobManager jobs, CancellationToken cancellationToken) =>
            await jobs.DeleteAsync(id, cancellationToken) ? TypedResults.NoContent() : throw NoJob(id));
    }

    public static SmpNotFoundException NoJob(string id) => new($"There is no result of a job '{id}'");

    /// <summary>A job in a list.</summary>
    public static JobResponse ToSummary(SmpJobResult job, IReadOnlyDictionary<string, string> names) => ToResponse(job, names) with { ResultType = null, Result = null };

    public static JobResponse ToResponse(SmpJobResult job, IReadOnlyDictionary<string, string> names)
        => new(job.Id, job.JobType, job.Description, job.Start, job.End, job.Success, job.UserId, names.GetValueOrDefault(job.UserId), job.ResultType, job.Result);
}
