// Xena.Smp - .NET port of phoss-SMP (https://github.com/phax/phoss-smp). Copyright 2026-2027 Jakub Vrbata.
// Licensed under the Apache License, Version 2.0 (see LICENSE).

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Xena.Smp.Data.Managers;
using Xena.Smp.Domain;
using Xena.Smp.Hooks;
using Xena.Smp.Identifiers;
using Xena.Smp.Server.Caching;

namespace Xena.Smp.Server.PeppolDirectory;

/// <summary>
/// Tells the Peppol Directory of changed and deleted business cards, and of changed service information of participants
/// with one, when the automatic update is on in the settings (the callbacks of <c>SMPWebAppListener</c> of phoss-SMP).
/// The calls run in the background of the node that made the change, one after the other for a participant.
/// </summary>
/// <remarks>
/// What is sent depends on whether there is a business card at that time, not on the change that asked for it: with
/// several changes in a short time, also on several nodes, the Directory ends with the state of the database.
/// The managers and the cache are resolved on first use: they take all listeners.
/// </remarks>
public sealed partial class SmpDirectoryUpdater(
    IServiceProvider services,
    SmpDirectoryClient client,
    SmpBackgroundWork backgroundWork,
    IOptions<SmpServerOptions> options,
    ILogger<SmpDirectoryUpdater> logger) : ISmpChangeListener, IDisposable
{
    private readonly SemaphoreSlim _slots = new(Math.Max(1, options.Value.Directory.Parallelism));

    // the last of the changes that wait, a deleted card before a saved one; a key without a waiting change is one being sent
    private readonly Dictionary<ParticipantIdentifier, Change?> _pending = [];
    private readonly Lock _lock = new();

    private enum Change
    {
        /// <summary>The business card or the service information was saved.</summary>
        Saved,

        /// <summary>The business card is gone, because the participant is with another SMP now.</summary>
        Moved,

        /// <summary>The business card was deleted.</summary>
        Deleted,
    }

    /// <inheritdoc/>
    public Task BusinessCardSavedAsync(SmpBusinessCard businessCard, bool syncToDirectory)
    {
        ArgumentNullException.ThrowIfNull(businessCard);
        return syncToDirectory ? UpdateAsync(businessCard.ParticipantId) : Task.CompletedTask;
    }

    /// <inheritdoc/>
    public Task BusinessCardDeletedAsync(ParticipantIdentifier participantId, bool syncToDirectory)
        => syncToDirectory ? QueueAsync(participantId, Change.Deleted) : Task.CompletedTask;

    /// <inheritdoc/>
    public Task ServiceInformationSavedAsync(SmpServiceInformation serviceInformation, bool created)
    {
        ArgumentNullException.ThrowIfNull(serviceInformation);
        return UpdateAsync(serviceInformation.ParticipantId);
    }

    /// <inheritdoc/>
    public Task ServiceInformationDeletedAsync(ParticipantIdentifier participantId, DocumentTypeIdentifier documentTypeId) => UpdateAsync(participantId);

    /// <summary>Queues the participant, whose data changed, when the automatic update is on. Never fails: the change is done.</summary>
    public Task UpdateAsync(ParticipantIdentifier participantId) => QueueAsync(participantId, Change.Saved);

    /// <summary>
    /// Queues the participant, whose business card was deleted because another SMP has it now. The entry is only deleted,
    /// not taken over first, which would make this SMP the owner of an entry that the other one may have made already.
    /// </summary>
    public Task MovedAsync(ParticipantIdentifier participantId) => QueueAsync(participantId, Change.Moved);

    private async Task QueueAsync(ParticipantIdentifier participantId, Change change)
    {
        ArgumentNullException.ThrowIfNull(participantId);
        try
        {
            var settings = await GetSettingsAsync();
            if (!settings.DirectoryIntegrationEnabled || !settings.DirectoryIntegrationAutoUpdate)
            {
                return;
            }
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            LogFailed(ex, participantId.UriEncoded);
            return;
        }

        lock (_lock)
        {
            var isRunning = _pending.TryGetValue(participantId, out var waiting);
            _pending[participantId] = change == Change.Saved && waiting is not null ? waiting : change;
            if (isRunning)
            {
                return;
            }
        }

        backgroundWork.Run(ct => SendPendingAsync(participantId, ct));
    }

    /// <inheritdoc/>
    public void Dispose() => _slots.Dispose();

    private async Task SendPendingAsync(ParticipantIdentifier participantId, CancellationToken cancellationToken)
    {
        while (true)
        {
            Change change;
            lock (_lock)
            {
                if (_pending[participantId] is not { } waiting)
                {
                    _pending.Remove(participantId);
                    return;
                }

                change = waiting;
                _pending[participantId] = null;
            }

            try
            {
                await _slots.WaitAsync(cancellationToken);
                try
                {
                    await SendAsync(participantId, change, cancellationToken);
                }
                finally
                {
                    _slots.Release();
                }
            }
            catch (Exception ex)
            {
                // the change itself is done; the business card can be sent again by the push call
                LogFailed(ex, participantId.UriEncoded);
            }
        }
    }

    private async Task SendAsync(ParticipantIdentifier participantId, Change change, CancellationToken cancellationToken)
    {
        var settings = await GetSettingsAsync();
        var businessCards = services.GetRequiredService<BusinessCardManager>();
        for (var attempt = 0; attempt < 3; attempt++)
        {
            var hasCard = await businessCards.ContainsAsync(participantId, cancellationToken);
            if (hasCard)
            {
                await client.AddAsync(settings, participantId, cancellationToken);
                LogSent("changed", participantId.UriEncoded);
            }
            else if (change != Change.Saved)
            {
                // first added: that makes this SMP the owner of the entry, also after a change of its certificate
                if (change == Change.Deleted)
                {
                    await client.AddAsync(settings, participantId, cancellationToken);
                }

                await client.DeleteAsync(settings, participantId, cancellationToken);
                LogSent("deleted", participantId.UriEncoded);
            }
            else
            {
                return;
            }

            // another node may have changed it while this one was sending
            if (await businessCards.ContainsAsync(participantId, cancellationToken) == hasCard)
            {
                return;
            }

            // this SMP has just sent it, so it needs not take the entry over again, nor should it if the participant has moved
            change = Change.Moved;
        }
    }

    private Task<SmpSettings> GetSettingsAsync() => services.GetRequiredService<SmpPublicDataCache>().GetSettingsAsync(CancellationToken.None);

    [LoggerMessage(Level = LogLevel.Information, Message = "Told the Peppol Directory of the {Change} business card of '{Participant}'")]
    private partial void LogSent(string change, string participant);

    [LoggerMessage(Level = LogLevel.Error, Message = "Failed to tell the Peppol Directory of the business card of '{Participant}'")]
    private partial void LogFailed(Exception exception, string participant);
}
