// Xena.Smp - .NET port of phoss-SMP (https://github.com/phax/phoss-smp). Copyright 2026-2027 Jakub Vrbata.
// Licensed under the Apache License, Version 2.0 (see LICENSE).

using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Xena.Smp.Data;
using Xena.Smp.Data.Managers;
using Xena.Smp.Domain;
using Xena.Smp.Identifiers;
using Xena.Smp.Server.Caching;
using Xena.Smp.Server.Security;
using Xena.Smp.Server.Telemetry;

namespace Xena.Smp.Server.PeppolDirectory;

/// <summary>
/// Sends all business cards to the Peppol Directory in the background, one push on all nodes at a time (the action
/// "Update all" of the business cards of phoss-SMP). The result is stored as that of a long running job.
/// </summary>
public sealed partial class SmpDirectoryPush(
    IDbContextFactory<SmpDbContext> contextFactory,
    BusinessCardManager businessCards,
    SmpPublicDataCache cache,
    SmpDirectoryClient client,
    LongRunningJobManager jobs,
    SmpBackgroundWork backgroundWork,
    TimeProvider time,
    ILogger<SmpDirectoryPush> logger)
{
    /// <summary>The type of the job.</summary>
    public const string JobType = "directory-push";

    private const string Description = "Send all business cards to the Peppol Directory";

    // the result is for people
    private const int MaxFailuresInResult = 1000;

    /// <summary>The settings, when they allow to send to the Directory.</summary>
    /// <exception cref="SmpPreconditionFailedException">They do not.</exception>
    public static async Task<SmpSettings> GetSettingsAsync(SmpPublicDataCache cache, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(cache);
        var settings = await cache.GetSettingsAsync(cancellationToken);
        return !settings.DirectoryIntegrationEnabled ? throw new SmpPreconditionFailedException("The Peppol Directory is not used: it is off in the settings")
            : !SmpDirectoryClient.IsConfigured(settings) ? throw new SmpPreconditionFailedException("The URL of the Peppol Directory in the settings is missing or invalid")
            : settings;
    }

    /// <summary>Starts to send and returns the ID of the job.</summary>
    /// <exception cref="SmpPreconditionFailedException">The Directory is not used.</exception>
    /// <exception cref="SmpConflictException">A push is running already.</exception>
    public async Task<string> StartAsync(string userId, CancellationToken cancellationToken)
    {
        var settings = await GetSettingsAsync(cache, cancellationToken);
        var clusterLock = await SmpClusterLock.TryAcquireAsync(contextFactory, SmpClusterLock.DirectoryPush, cancellationToken)
            ?? throw new SmpConflictException("All business cards are being sent to the Peppol Directory already");
        var id = Guid.NewGuid().ToString();
        backgroundWork.Run(async stopping =>
        {
            SmpHttpCurrentUserProvider.SetBackgroundUser(userId);
            try
            {
                await using (clusterLock)
                {
                    await RunAsync(id, userId, settings, stopping);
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

    private async Task RunAsync(string id, string userId, SmpSettings settings, CancellationToken cancellationToken)
    {
        var start = time.GetUtcNow();
        var (sent, failed, success) = (0, 0, false);
        var result = new StringBuilder();
        try
        {
            await SmpTelemetry.TraceAsync("smp." + JobType, async () =>
            {
                foreach (var pid in await businessCards.GetAllIdsAsync(cancellationToken))
                {
                    try
                    {
                        // one after the other: the Directory only queues them
                        if (SmpIdentifierHelper.ParseParticipant(pid) is { } participant)
                        {
                            await client.AddAsync(settings, participant, cancellationToken);
                            sent++;
                        }
                    }
                    catch (SmpDirectoryException ex)
                    {
                        LogFailed(ex, pid);
                        if (++failed <= MaxFailuresInResult)
                        {
                            result.Append(pid).Append(": ").AppendLine(ex.Message);
                        }
                    }
                }

                return sent;
            });
            success = failed == 0;
        }
        catch (Exception ex)
        {
            result.AppendLine(ex is OperationCanceledException ? "It was stopped before its end" : "It was stopped by an internal error, see the log");
            throw;
        }
        finally
        {
            result.Insert(0, $"{sent} business cards were sent, {failed} failed{Environment.NewLine}");
            await jobs.AddAsync(new SmpJobResult(id, JobType, Description, start, time.GetUtcNow(), success, userId, LongRunningJobManager.ResultText, result.ToString()), CancellationToken.None);
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Sending all business cards to the Peppol Directory failed, job {Id}")]
    private partial void LogJobFailed(Exception exception, string id);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Failed to send the business card of '{Participant}' to the Peppol Directory")]
    private partial void LogFailed(Exception exception, string participant);
}
