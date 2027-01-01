// Xena.Smp - .NET port of phoss-SMP (https://github.com/phax/phoss-smp). Copyright 2026-2027 Jakub Vrbata.
// Licensed under the Apache License, Version 2.0 (see LICENSE).

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Xena.Smp.Data;
using Xena.Smp.Data.Managers;
using Xena.Smp.Server.Security;
using Xena.Smp.Server.Telemetry;

namespace Xena.Smp.Server;

/// <summary>What a job did.</summary>
/// <param name="Success">Without it something was not done.</param>
/// <param name="ResultType">The type of the result (<see cref="LongRunningJobManager.ResultText"/> or <see cref="LongRunningJobManager.ResultXml"/>).</param>
/// <param name="Result">The result.</param>
public sealed record SmpJobOutcome(bool Success, string ResultType, string Result)
{
    /// <summary>A few words for the description of the job, so that the lists tell them too.</summary>
    public string? Summary { get; init; }

    /// <summary>A text for people.</summary>
    public static SmpJobOutcome Text(bool success, string text) => new(success, LongRunningJobManager.ResultText, text);
}

/// <summary>A job to start.</summary>
/// <param name="JobType">Its type.</param>
/// <param name="Description">What it does.</param>
/// <param name="LockKey">The lock of the cluster it holds while it runs (<see cref="SmpClusterLock"/>).</param>
/// <param name="BusyMessage">What is answered while another node or request holds the lock.</param>
/// <param name="RetentionDays">For how many days the results of this type are kept; zero = for ever.</param>
/// <param name="Work">Does it.</param>
public sealed record SmpJob(string JobType, string Description, long LockKey, string BusyMessage, int RetentionDays, Func<CancellationToken, Task<SmpJobOutcome>> Work);

/// <summary>
/// Runs jobs in the background of the node that was asked, one of a kind at a time in the whole cluster, and stores
/// their results in the database for all nodes (<c>AbstractLongRunningJobRunnable</c> of phoss-SMP).
/// </summary>
public sealed partial class SmpJobRunner(
    LongRunningJobManager jobs,
    IDbContextFactory<SmpDbContext> contextFactory,
    SmpBackgroundWork backgroundWork,
    TimeProvider time,
    ILogger<SmpJobRunner> logger)
{
    /// <summary>Starts the job. Returns the ID its result will have.</summary>
    /// <exception cref="SmpServiceUnavailableException">Another one of its kind is running.</exception>
    public async Task<string> StartAsync(SmpJob job, string userId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(job);
        var clusterLock = await SmpClusterLock.TryAcquireAsync(contextFactory, job.LockKey, cancellationToken) ?? throw new SmpServiceUnavailableException(job.BusyMessage);
        var id = Guid.NewGuid().ToString();
        backgroundWork.Run(async stopping =>
        {
            // the request and its user are gone by the time of the audit
            SmpHttpCurrentUserProvider.SetBackgroundUser(userId);

            // nothing observes this task: every failure, of the release of the lock too, is logged
            try
            {
                await using (clusterLock)
                {
                    await RunAsync(id, job, userId, stopping);
                }
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                LogFailed(ex, job.JobType, id);
            }
        });
        return id;
    }

    private async Task RunAsync(string id, SmpJob job, string userId, CancellationToken cancellationToken)
    {
        var start = time.GetUtcNow();
        SmpJobOutcome outcome;
        try
        {
            if (job.RetentionDays > 0)
            {
                await jobs.DeleteOlderThanAsync(job.JobType, start.AddDays(-job.RetentionDays), cancellationToken);
            }

            outcome = await SmpTelemetry.TraceAsync("smp." + job.JobType, () => job.Work(cancellationToken));
        }
        catch (Exception ex)
        {
            LogFailed(ex, job.JobType, id);
            outcome = SmpJobOutcome.Text(false, ex switch
            {
                SmpServerException => ex.Message,
                OperationCanceledException => "It was stopped before its end",
                _ => "An internal error, see the log",
            });
        }

        await jobs.AddAsync(new SmpJobResult(id, job.JobType, outcome.Summary is null ? job.Description : $"{job.Description}: {outcome.Summary}", start, time.GetUtcNow(), outcome.Success, userId, outcome.ResultType, outcome.Result), CancellationToken.None);
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "The job {JobType} {Id} failed")]
    private partial void LogFailed(Exception exception, string jobType, string id);
}
