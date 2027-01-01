// Xena.Smp - .NET port of phoss-SMP (https://github.com/phax/phoss-smp).
// Copyright (C) 2014-2026 Philip Helger and contributors; .NET port Copyright 2026-2027 Jakub Vrbata.
// This Source Code Form is subject to the terms of the Mozilla Public License, v. 2.0. If a copy of the MPL
// was not distributed with this file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Xena.Smp.Data.Managers;
using Xena.Smp.Domain;
using Xena.Smp.Hooks;
using Xena.Smp.Identifiers;
using Xena.Smp.Sml;

namespace Xena.Smp.Server.Sml;

/// <summary>The SML of the settings, ready to be called.</summary>
/// <param name="Client">The calls.</param>
/// <param name="SmpId">The ID of this SMP in the SML.</param>
public sealed record SmlConnection(SmlClient Client, string SmpId);

/// <summary>Connects to the SML that is selected in the settings.</summary>
/// <remarks>The managers are resolved on first use: they take the registration hook, which takes this.</remarks>
public sealed class SmlConnector(IServiceProvider services, SmpOutboundHttp http, IOptions<SmpServerOptions> options) : IDisposable
{
    private static readonly TimeSpan MaxWait = TimeSpan.FromMinutes(1);

    private readonly SemaphoreSlim _slots = new(options.Value.Sml.Parallelism);

    /// <summary>
    /// Waits until this node may change one more participant. A change keeps a connection to the database while the SML
    /// is called: without the limit a slow SML would take all connections of PgBouncer. Taken once per change, before any
    /// lock or transaction, and before the settings are read, which may change while it waits.
    /// </summary>
    /// <exception cref="SmpServiceUnavailableException">The others took too long.</exception>
    public async Task<IDisposable> EnterAsync(CancellationToken cancellationToken)
    {
        return await _slots.WaitAsync(MaxWait, cancellationToken)
            ? new Slot(_slots)
            : throw new SmpServiceUnavailableException("Too many changes wait for the SML. Please try again later");
    }

    /// <inheritdoc/>
    public void Dispose() => _slots.Dispose();

    /// <summary>
    /// The connection by the settings in the database, not those of the cache: an old value would register a participant
    /// in the wrong SML. <c>null</c> when the SML is disabled.
    /// </summary>
    /// <exception cref="SmpPreconditionFailedException">It is enabled, but no SML or no SMP ID is configured.</exception>
    public async Task<SmlConnection?> TryConnectAsync(CancellationToken cancellationToken)
    {
        var settings = await services.GetRequiredService<SettingsManager>().GetAsync(cancellationToken);
        return settings.SmlEnabled ? await ConnectAsync(settings, cancellationToken) : null;
    }

    /// <summary>The connection.</summary>
    /// <param name="purpose">What can not be done without it, for the message, e.g. "no participant can be migrated".</param>
    /// <param name="cancellationToken">Cancels the read of the settings.</param>
    /// <exception cref="SmpPreconditionFailedException">The SML is disabled or not configured.</exception>
    public async Task<SmlConnection> ConnectAsync(string purpose, CancellationToken cancellationToken)
    {
        var settings = await services.GetRequiredService<SettingsManager>().GetAsync(cancellationToken);
        var connection = await ConnectAsync(settings, cancellationToken);
        return settings.SmlEnabled ? connection : throw new SmpPreconditionFailedException("SML Connection is not enabled hence " + purpose);
    }

    private async Task<SmlConnection> ConnectAsync(SmpSettings settings, CancellationToken cancellationToken)
    {
        var sml = await services.GetRequiredService<SmlInfoManager>().GetAsync(settings.SmlInfoId, cancellationToken)
            ?? throw new SmpPreconditionFailedException("Currently no SML is available. Please select it in the settings");
        var smlOptions = options.Value.Sml;
        return string.IsNullOrWhiteSpace(smlOptions.SmpId)
            ? throw new SmpPreconditionFailedException("The ID of this SMP in the SML is not configured (Smp:Sml:SmpId)")
            : new SmlConnection(new SmlClient(http, sml, smlOptions.RequestTimeout), smlOptions.SmpId.Trim());
    }

    private sealed class Slot(SemaphoreSlim slots) : IDisposable
    {
        private int _released;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _released, 1) == 0)
            {
                slots.Release();
            }
        }
    }
}

/// <summary>
/// Registers service groups in the SML when it is enabled in the settings, and removes them from it
/// (<c>RegistrationHookWriteToSML</c> and <c>RegistrationHookDoNothing</c> of phoss-SMP).
/// </summary>
public sealed partial class SmlRegistrationHook(SmlConnector connector, ILogger<SmlRegistrationHook> logger) : IRegistrationHook
{
    /// <inheritdoc/>
    public async Task<IRegistration?> PrepareAsync(CancellationToken cancellationToken = default)
    {
        var slot = await connector.EnterAsync(cancellationToken);
        Registration? registration = null;
        try
        {
            registration = await connector.TryConnectAsync(cancellationToken) is { } sml ? new Registration(this, sml, slot) : null;
            return registration;
        }
        catch (SmpPreconditionFailedException ex)
        {
            throw new RegistrationHookException(ex.Message, ex);
        }
        finally
        {
            if (registration is null)
            {
                slot.Dispose();
            }
        }
    }

    private async Task<Func<Task>> CallAsync(SmlConnection sml, ParticipantIdentifier participantId, bool create, bool isAlone, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(participantId);
        var id = participantId.UriEncoded;
        var message = create ? $"Could not create business {id} in SML" : $"Could not delete business {id} from SML";

        // the same SML, whatever the settings are by then, and without the database, which may be what fails
        Task UndoAsync() => SendAsync(sml, participantId, !create, CancellationToken.None);
        try
        {
            await SendAsync(sml, participantId, create, cancellationToken);
            return UndoAsync;
        }
        catch (SmlException ex)
        {
            LogFailed(ex, create ? "create" : "delete", id);
            var reason = ex.Kind switch
            {
                SmlErrorKind.Unauthorized => "Seems like this SMP is not registered to the SML, or you're providing invalid credentials!",
                SmlErrorKind.NotFound when !create => $"The business {id} was not present in the SML and hence could not be deleted.",
                _ => message,
            };

            // without an answer the SML may have done it, or may still do it. A creation is taken back; a deletion is not:
            // that could register a participant that was never there, and the call can go on without the SML
            var hint = ex.Kind == SmlErrorKind.Communication && isAlone
                ? ". It is not known whether the SML did it. Check the DNS later, or compare the service groups with the SML"
                : ex.Kind == SmlErrorKind.Communication && !(create && await TryTakeBackAsync(UndoAsync, id))
                ? $". It is not known whether the SML did it; if it did, repeat the call with '{(create ? "create" : "delete")}-in-sml=false'"
                : string.Empty;
            throw new RegistrationHookException(reason + " - " + ex.Message + hint, ex);
        }
    }

    private async Task SendAsync(SmlConnection sml, ParticipantIdentifier participantId, bool create, CancellationToken cancellationToken)
    {
        await (create
            ? sml.Client.CreateParticipantAsync(sml.SmpId, participantId, cancellationToken)
            : sml.Client.DeleteParticipantAsync(sml.SmpId, participantId, cancellationToken));
        LogDone(create ? "Created" : "Deleted", participantId.UriEncoded);
    }

    /// <summary>
    /// After a creation without an answer. Returns whether it is undone for sure: when the SML does not know the
    /// participant, it may still be working on the creation.
    /// </summary>
    private async Task<bool> TryTakeBackAsync(Func<Task> undo, string id)
    {
        try
        {
            await undo();
            return true;
        }
        catch (SmlException ex)
        {
            LogFailed(ex, "take back the creation of", id);
            return false;
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "{Done} the participant '{Participant}' in the SML")]
    private partial void LogDone(string done, string participant);

    [LoggerMessage(Level = LogLevel.Error, Message = "The SML call to {Operation} the participant '{Participant}' failed")]
    private partial void LogFailed(Exception exception, string operation, string participant);

    private sealed class Registration(SmlRegistrationHook hook, SmlConnection sml, IDisposable slot) : IRegistration
    {
        public Task<Func<Task>> CreateServiceGroupAsync(ParticipantIdentifier participantId, CancellationToken cancellationToken = default)
            => hook.CallAsync(sml, participantId, true, false, cancellationToken);

        public Task<Func<Task>> DeleteServiceGroupAsync(ParticipantIdentifier participantId, CancellationToken cancellationToken = default)
            => hook.CallAsync(sml, participantId, false, false, cancellationToken);

        public Task SetRegistrationAsync(ParticipantIdentifier participantId, bool register, CancellationToken cancellationToken = default)
            => hook.CallAsync(sml, participantId, register, true, cancellationToken);

        public void Dispose() => slot.Dispose();
    }
}
