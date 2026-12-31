// Xena.Smp - .NET port of phoss-SMP (https://github.com/phax/phoss-smp).
// Copyright (C) 2014-2026 Philip Helger and contributors; .NET port Copyright 2026 Jakub Vrbata.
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
public sealed class SmlConnector(IServiceProvider services, SmpOutboundHttp http, IOptions<SmpServerOptions> options)
{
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
}

/// <summary>
/// Registers service groups in the SML when it is enabled in the settings, and removes them from it
/// (<c>RegistrationHookWriteToSML</c> and <c>RegistrationHookDoNothing</c> of phoss-SMP).
/// </summary>
public sealed partial class SmlRegistrationHook(SmlConnector connector, ILogger<SmlRegistrationHook> logger) : IRegistrationHook
{
    /// <inheritdoc/>
    public Task CreateServiceGroupAsync(ParticipantIdentifier participantId, CancellationToken cancellationToken = default)
        => CallAsync(participantId, true, id => $"Could not create business {id} in SML", cancellationToken);

    /// <inheritdoc/>
    public Task UndoCreateServiceGroupAsync(ParticipantIdentifier participantId, CancellationToken cancellationToken = default)
        => CallAsync(participantId, false, id => $"Unable to rollback create business {id} in SML", cancellationToken);

    /// <inheritdoc/>
    public Task DeleteServiceGroupAsync(ParticipantIdentifier participantId, CancellationToken cancellationToken = default)
        => CallAsync(participantId, false, id => $"Could not delete business {id} from SML", cancellationToken);

    /// <inheritdoc/>
    public Task UndoDeleteServiceGroupAsync(ParticipantIdentifier participantId, CancellationToken cancellationToken = default)
        => CallAsync(participantId, true, id => $"Unable to rollback delete business {id} in SML", cancellationToken);

    private async Task CallAsync(ParticipantIdentifier participantId, bool create, Func<string, string> message, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(participantId);
        var id = participantId.UriEncoded;
        try
        {
            if (await connector.TryConnectAsync(cancellationToken) is not { } sml)
            {
                return;
            }

            await (create
                ? sml.Client.CreateParticipantAsync(sml.SmpId, participantId, cancellationToken)
                : sml.Client.DeleteParticipantAsync(sml.SmpId, participantId, cancellationToken));
            LogDone(create ? "Created" : "Deleted", id);
        }
        catch (SmpPreconditionFailedException ex)
        {
            throw new RegistrationHookException(message(id) + " - " + ex.Message, ex);
        }
        catch (SmlException ex)
        {
            LogFailed(ex, create ? "create" : "delete", id);
            var reason = ex.Kind switch
            {
                SmlErrorKind.Unauthorized => "Seems like this SMP is not registered to the SML, or you're providing invalid credentials!",
                SmlErrorKind.NotFound when !create => $"The business {id} was not present in the SML and hence could not be deleted.",
                _ => message(id),
            };
            throw new RegistrationHookException(reason + " - " + ex.Message, ex);
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "{Done} the participant '{Participant}' in the SML")]
    private partial void LogDone(string done, string participant);

    [LoggerMessage(Level = LogLevel.Error, Message = "The SML call to {Operation} the participant '{Participant}' failed")]
    private partial void LogFailed(Exception exception, string operation, string participant);
}
