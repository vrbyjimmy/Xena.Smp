// Xena.Smp - .NET port of phoss-SMP (https://github.com/phax/phoss-smp).
// Copyright (C) 2014-2026 Philip Helger and contributors; .NET port Copyright 2026-2027 Jakub Vrbata.
// This Source Code Form is subject to the terms of the Mozilla Public License, v. 2.0. If a copy of the MPL
// was not distributed with this file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Globalization;
using System.Runtime.ExceptionServices;
using System.Text;
using System.Xml.Linq;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Xena.Smp.Audit;
using Xena.Smp.Data;
using Xena.Smp.Data.Managers;
using Xena.Smp.Identifiers;
using Xena.Smp.Server.Security;
using Xena.Smp.Server.Telemetry;
using Xena.Smp.Sml;

namespace Xena.Smp.Server.Sml;

/// <summary>
/// Compares the service groups with the participants the SML has for this SMP, and repairs the differences
/// (<c>SMLSyncJob</c> and <c>SMLRepairJob</c> of phoss-SMP). One of them runs at a time in the whole cluster; the
/// results are in the database, so that every node has them.
/// </summary>
public sealed partial class SmlReconciliation(
    SmlConnector connector,
    ServiceGroupManager serviceGroups,
    LongRunningJobManager jobs,
    IDbContextFactory<SmpDbContext> contextFactory,
    SmpBackgroundWork backgroundWork,
    ISmpAuditor auditor,
    TimeProvider time,
    IOptions<SmpServerOptions> options,
    ILogger<SmlReconciliation> logger)
{
    /// <summary>The job type of a comparison.</summary>
    public const string SyncJobType = "sml-sync";

    /// <summary>The job type of a repair.</summary>
    public const string RepairJobType = "sml-repair";

    private const string SyncPurpose = "the participants can not be compared";
    private const string ZipElement = "zip";

    private readonly SmpIdentifierFactory _identifiers = SmpIdentifierFactory.Of(options.Value.GetIdentifierType());

    // ---- comparison

    /// <summary>Compares now and waits for the result.</summary>
    /// <exception cref="SmpServiceUnavailableException">A comparison or repair is running.</exception>
    /// <exception cref="SmpSmlException">The SML refused.</exception>
    public async Task<SmpJobResult> SyncAsync(string userId, CancellationToken cancellationToken = default)
    {
        await connector.ConnectAsync(SyncPurpose, cancellationToken);
        await using var clusterLock = await LockAsync(cancellationToken);
        return await RunSyncAsync(NewId(), userId, cancellationToken);
    }

    /// <summary>Starts a comparison in the background of this node. Returns the ID its result will have.</summary>
    /// <exception cref="SmpServiceUnavailableException">A comparison or repair is running.</exception>
    public async Task<string> StartSyncAsync(string userId, CancellationToken cancellationToken = default)
    {
        await connector.ConnectAsync(SyncPurpose, cancellationToken);
        return await StartAsync(userId, (id, ct) => RunSyncAsync(id, userId, ct), cancellationToken);
    }

    /// <summary>The counts of a comparison, or <c>null</c> when it failed.</summary>
    public static SmlSyncResult? GetSummary(SmpJobResult job)
    {
        ArgumentNullException.ThrowIfNull(job);
        return job is { JobType: SyncJobType, Success: true, ResultType: LongRunningJobManager.ResultXml } ? SmlSyncReport.ReadSummary(XElement.Parse(job.Result)) : null;
    }

    /// <summary>The report of a comparison as a ZIP file (<see cref="SmlSyncReport"/>), or <c>null</c> when it failed.</summary>
    public static byte[]? GetReport(SmpJobResult job)
        => GetSummary(job) is null ? null : Convert.FromBase64String(XElement.Parse(job.Result).Element(ZipElement)!.Value);

    private async Task<SmpJobResult> RunSyncAsync(string id, string userId, CancellationToken cancellationToken)
    {
        var smlOptions = options.Value.Sml;
        if (smlOptions.SyncRetentionDays > 0)
        {
            var oldest = time.GetUtcNow().AddDays(-smlOptions.SyncRetentionDays);
            await jobs.DeleteOlderThanAsync(SyncJobType, oldest, cancellationToken);
            await jobs.DeleteOlderThanAsync(RepairJobType, oldest, cancellationToken);
        }

        return await RunAsync(id, SyncJobType, "Compare the service groups with the SML", userId, async start =>
        {
            var sml = await connector.ConnectAsync(SyncPurpose, cancellationToken);
            try
            {
                var differ = new SmlSyncDiffer(await serviceGroups.GetAllIdsAsync(cancellationToken));
                var pageCount = await ReadAllPagesAsync(sml, differ, cancellationToken);
                var (missing, orphans) = differ.GetDifferences(await serviceGroups.GetAllIdsAsync(cancellationToken));
                var result = new SmlSyncResult(
                    start, time.GetUtcNow(), sml.Client.Sml.Id, sml.SmpId, pageCount, differ.AllInSml.Count, differ.LocalCount, missing.Count, orphans.Count);
                var summary = SmlSyncReport.CreateSummary(result);
                summary.Add(new XElement(ZipElement, Convert.ToBase64String(SmlSyncReport.CreateZip(result, differ.AllInSml, missing, orphans))));
                LogCompared(result.SmlParticipantCount, result.LocalParticipantCount, missing.Count, orphans.Count);
                await auditor.AuditAsync(
                    AuditActionType.Execute, true, "smp-sml-sync", sml.SmpId, sml.Client.Sml.Id, result.SmlParticipantCount, result.LocalParticipantCount, missing.Count, orphans.Count);
                return (true, LongRunningJobManager.ResultXml, summary.ToString(SaveOptions.DisableFormatting));
            }
            catch (SmlException ex)
            {
                await auditor.AuditAsync(AuditActionType.Execute, false, "smp-sml-sync", sml.SmpId, sml.Client.Sml.Id, ex.Message);
                throw new SmpSmlException("Failed to read the participants from the SML - " + ex.Message, ex);
            }
        });
    }

    private async Task<int> ReadAllPagesAsync(SmlConnection sml, SmlSyncDiffer differ, CancellationToken cancellationToken)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        string? pageId = null;
        while (true)
        {
            var page = await sml.Client.ListParticipantsAsync(sml.SmpId, pageId, cancellationToken);
            foreach (var participant in page.Participants)
            {
                // the SML may write a participant in other letters than the service groups have
                differ.Add((_identifiers.Normalize(participant) ?? participant).UriEncoded);
            }

            pageId = page.NextPageId;
            if (pageId is null)
            {
                return seen.Count + 1;
            }

            if (!seen.Add(pageId))
            {
                throw new SmlException(SmlErrorKind.Communication, $"The SML returned the page '{pageId}' twice");
            }

            if (options.Value.Sml.SyncPageDelay > TimeSpan.Zero)
            {
                await Task.Delay(options.Value.Sml.SyncPageDelay, time, cancellationToken);
            }
        }
    }

    // ---- repair

    /// <summary>Repairs the differences of a report and waits for the result.</summary>
    /// <param name="syncJobId">The ID of the comparison.</param>
    /// <param name="action">What to do.</param>
    /// <param name="participants">The participants (URI encoded) of the report to repair; <c>null</c> = all of its list.</param>
    /// <param name="userId">Who does it; the owner of service groups that are created.</param>
    /// <param name="cancellationToken">Stops between two calls.</param>
    /// <exception cref="SmpNotFoundException">There is no such report.</exception>
    /// <exception cref="SmpConflictException">It is a report of another SML or SMP.</exception>
    /// <exception cref="SmpServiceUnavailableException">A comparison or repair is running.</exception>
    public async Task<SmpJobResult> RepairAsync(string syncJobId, SmlRepairAction action, IReadOnlySet<string>? participants, string userId, CancellationToken cancellationToken = default)
    {
        var (sml, list) = await PrepareRepairAsync(syncJobId, action, participants, cancellationToken);
        await using var clusterLock = await LockAsync(cancellationToken);
        return await RunRepairAsync(NewId(), syncJobId, sml, action, list, userId, cancellationToken);
    }

    /// <summary>Starts a repair in the background of this node. Returns the ID its result will have.</summary>
    /// <inheritdoc cref="RepairAsync"/>
    public async Task<string> StartRepairAsync(string syncJobId, SmlRepairAction action, IReadOnlySet<string>? participants, string userId, CancellationToken cancellationToken = default)
    {
        var (sml, list) = await PrepareRepairAsync(syncJobId, action, participants, cancellationToken);
        return await StartAsync(userId, (id, ct) => RunRepairAsync(id, syncJobId, sml, action, list, userId, ct), cancellationToken);
    }

    private async Task<(SmlConnection Sml, IReadOnlyList<string> Participants)> PrepareRepairAsync(string syncJobId, SmlRepairAction action, IReadOnlySet<string>? participants, CancellationToken cancellationToken)
    {
        var job = await jobs.GetAsync(syncJobId, cancellationToken);
        if (job is null || GetSummary(job) is not { } summary)
        {
            throw new SmpNotFoundException($"There is no SML report '{syncJobId}'");
        }

        var sml = await connector.ConnectAsync("nothing can be repaired in it", cancellationToken);
        if (summary.SmlId != sml.Client.Sml.Id || summary.SmpId != sml.SmpId)
        {
            throw new SmpConflictException("The report is of another SML or SMP ID than the ones selected now");
        }

        return (sml, [.. SmlSyncReport.ReadLines(GetReport(job)!, action.GetReportEntry()).Where(p => participants?.Contains(p) != false)]);
    }

    private Task<SmpJobResult> RunRepairAsync(
        string id, string syncJobId, SmlConnection sml, SmlRepairAction action, IReadOnlyList<string> participants, string userId, CancellationToken cancellationToken)
        => RunAsync(id, RepairJobType, "Repair the differences with the SML: " + action.GetId(), userId, async _ =>
        {
            var log = new RepairLog();
            log.Line($"Action: {action.GetId()}\nReport: {syncJobId}\nSMP ID: {sml.SmpId}\nParticipants: {participants.Count.ToString(CultureInfo.InvariantCulture)}\n");
            var list = new List<ParticipantIdentifier>();
            foreach (var uri in participants)
            {
                if (_identifiers.ParseParticipantIdentifier(uri) is not { } participant)
                {
                    log.Failed(uri, "no valid participant identifier");
                }
                else
                {
                    list.Add(participant);
                }
            }

            try
            {
                await (action == SmlRepairAction.CreateLocally
                    ? CreateLocallyAsync(list, userId, log, cancellationToken)
                    : RepairInSmlAsync(sml, action, list, log, cancellationToken));
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                // what was done until now is told in the result
                log.Line("\n" + ReasonOf(ex));
                await FinishAsync(false);
                throw new JobStoppedException(log.ToString(), ex);
            }

            // the list of the jobs must not call it done when the SML refused some of them
            var isComplete = log.FailedCount == 0;
            await FinishAsync(isComplete);
            return (isComplete, LongRunningJobManager.ResultText, log.ToString());

            Task FinishAsync(bool success)
            {
                log.Line($"\nSucceeded: {log.SucceededCount}\nAlready done: {log.AlreadyDoneCount}\nFailed: {log.FailedCount}");
                LogRepaired(action.GetId(), log.SucceededCount, log.AlreadyDoneCount, log.FailedCount);
                return auditor.AuditAsync(AuditActionType.Execute, success, "smp-sml-repair", action.GetId(), sml.SmpId, log.SucceededCount, log.AlreadyDoneCount, log.FailedCount);
            }
        });

    private async Task CreateLocallyAsync(List<ParticipantIdentifier> participants, string userId, RepairLog log, CancellationToken cancellationToken)
    {
        foreach (var participant in participants)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if ((await LeaveOutdatedAsync(SmlRepairAction.CreateLocally, [participant], log, cancellationToken)).Length == 0)
            {
                continue;
            }

            try
            {
                // not in the SML, which has them already
                await serviceGroups.CreateAsync(userId, participant, null, null, false, cancellationToken);
                log.Succeeded(participant.UriEncoded);
            }
            catch (SmpServerException ex)
            {
                log.Failed(participant.UriEncoded, ex.Message);
            }
        }
    }

    private async Task RepairInSmlAsync(SmlConnection sml, SmlRepairAction action, List<ParticipantIdentifier> participants, RepairLog log, CancellationToken cancellationToken)
    {
        var register = action == SmlRepairAction.RegisterMissing;
        foreach (var part in participants.Chunk(Math.Max(1, options.Value.Sml.RepairChunkSize)))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var chunk = await LeaveOutdatedAsync(action, part, log, cancellationToken);
            if (chunk.Length == 0)
            {
                continue;
            }

            try
            {
                // a call that was sent is not cancelled: nobody would know whether it was done
                await (register
                    ? sml.Client.CreateParticipantsAsync(sml.SmpId, chunk, CancellationToken.None)
                    : sml.Client.DeleteParticipantsAsync(sml.SmpId, chunk, CancellationToken.None));
                foreach (var participant in chunk)
                {
                    log.Succeeded(participant.UriEncoded);
                }

                continue;
            }
            catch (SmlException ex)
            {
                // the SML takes all or none and does not say which one it refused
                log.Line($"A list of {chunk.Length.ToString(CultureInfo.InvariantCulture)} participants was refused ({ex.Message}), sending them one by one");
            }

            foreach (var participant in chunk)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if ((await LeaveOutdatedAsync(action, [participant], log, cancellationToken)).Length == 0)
                {
                    continue;
                }

                try
                {
                    await (register
                        ? sml.Client.CreateParticipantAsync(sml.SmpId, participant, CancellationToken.None)
                        : sml.Client.DeleteParticipantAsync(sml.SmpId, participant, CancellationToken.None));
                    log.Succeeded(participant.UriEncoded);
                }
                catch (SmlException ex) when (register ? ex.IsAlreadyRegistered : ex.Kind == SmlErrorKind.NotFound)
                {
                    log.AlreadyDone(participant.UriEncoded, ex.Message);
                }
                catch (SmlException ex)
                {
                    log.Failed(participant.UriEncoded, ex.Message);
                }
            }
        }
    }

    /// <summary>
    /// The participants that still differ, asked right before they are sent: the report is older than a change, and the SML
    /// must not lose a participant that has a service group again.
    /// </summary>
    private async Task<ParticipantIdentifier[]> LeaveOutdatedAsync(SmlRepairAction action, ParticipantIdentifier[] participants, RepairLog log, CancellationToken cancellationToken)
    {
        var register = action == SmlRepairAction.RegisterMissing;
        var existing = await serviceGroups.GetExistingAsync(participants, cancellationToken);
        foreach (var participant in participants.Where(p => existing.Contains(p) != register))
        {
            log.AlreadyDone(participant.UriEncoded, register ? "the service group was deleted since" : "the service group exists");
        }

        return [.. participants.Where(p => existing.Contains(p) == register)];
    }

    // ---- both

    private static string NewId() => Guid.NewGuid().ToString();

    private async Task<SmpClusterLock> LockAsync(CancellationToken cancellationToken)
        => await SmpClusterLock.TryAcquireAsync(contextFactory, SmpClusterLock.SmlReconciliation, cancellationToken)
            ?? throw new SmpServiceUnavailableException("Another comparison with the SML or a repair of it is already running. Please try again later");

    private async Task<string> StartAsync(string userId, Func<string, CancellationToken, Task<SmpJobResult>> run, CancellationToken cancellationToken)
    {
        var id = NewId();
        var clusterLock = await LockAsync(cancellationToken);
        backgroundWork.Run(async stopping =>
        {
            SmpHttpCurrentUserProvider.SetBackgroundUser(userId);
            try
            {
                await using (clusterLock)
                {
                    await run(id, stopping);
                }
            }
            catch (Exception ex)
            {
                // the result tells it too, unless the database is the reason
                LogJobFailed(ex, id);
            }
        });
        return id;
    }

    /// <summary>Runs a job and stores its result, that of a failure too. Without success something of it was not done.</summary>
    private async Task<SmpJobResult> RunAsync(string id, string jobType, string description, string userId, Func<DateTimeOffset, Task<(bool Success, string Type, string Result)>> work)
    {
        var start = time.GetUtcNow();
        try
        {
            var (success, type, result) = await SmpTelemetry.TraceAsync("smp." + jobType, () => work(start));
            var job = new SmpJobResult(id, jobType, description, start, time.GetUtcNow(), success, userId, type, result);
            await jobs.AddAsync(job, CancellationToken.None);
            return job;
        }
        catch (Exception ex)
        {
            var reason = ex is JobStoppedException ? ex.Message : ReasonOf(ex);
            await jobs.AddAsync(new SmpJobResult(id, jobType, description, start, time.GetUtcNow(), false, userId, LongRunningJobManager.ResultText, reason), CancellationToken.None);
            if (ex is JobStoppedException { InnerException: { } cause })
            {
                ExceptionDispatchInfo.Throw(cause);
            }

            throw;
        }
    }

    private static string ReasonOf(Exception ex) => ex switch
    {
        SmpServerException => ex.Message,
        OperationCanceledException => "It was stopped before its end",
        _ => "An internal error, see the log",
    };

    [LoggerMessage(Level = LogLevel.Information, Message = "The SML has {SmlCount} participants of this SMP, which has {LocalCount}: {Missing} are missing in the SML, {Orphans} are only there")]
    private partial void LogCompared(int smlCount, int localCount, int missing, int orphans);

    [LoggerMessage(Level = LogLevel.Information, Message = "Finished the SML repair '{Action}': {Succeeded} succeeded, {AlreadyDone} already done, {Failed} failed")]
    private partial void LogRepaired(string action, int succeeded, int alreadyDone, int failed);

    [LoggerMessage(Level = LogLevel.Error, Message = "The SML job '{JobId}' failed")]
    private partial void LogJobFailed(Exception exception, string jobId);

    /// <summary>A job that did a part of its work; the message tells which.</summary>
    private sealed class JobStoppedException(string result, Exception inner) : Exception(result, inner);

    private sealed class RepairLog
    {
        private readonly StringBuilder _text = new();

        public int SucceededCount { get; private set; }

        public int AlreadyDoneCount { get; private set; }

        public int FailedCount { get; private set; }

        public void Line(string line) => _text.Append(line).Append('\n');

        public void Succeeded(string id)
        {
            SucceededCount++;
            Line("OK - " + id);
        }

        public void AlreadyDone(string id, string reason)
        {
            AlreadyDoneCount++;
            Line($"ALREADY DONE - {id} - {reason}");
        }

        public void Failed(string id, string reason)
        {
            FailedCount++;
            Line($"FAILED - {id} - {reason}");
        }

        public override string ToString() => _text.ToString();
    }
}
