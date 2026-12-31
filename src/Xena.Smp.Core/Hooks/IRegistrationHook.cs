// Xena.Smp - .NET port of phoss-SMP (https://github.com/phax/phoss-smp).
// Copyright (C) 2014-2026 Philip Helger and contributors; .NET port Copyright 2026 Jakub Vrbata.
// This Source Code Form is subject to the terms of the Mozilla Public License, v. 2.0. If a copy of the MPL
// was not distributed with this file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Xena.Smp.Identifiers;

namespace Xena.Smp.Hooks;

/// <summary>A failure of the registration of a participant in the SML.</summary>
public sealed class RegistrationHookException : Exception
{
    /// <summary>Creates the exception.</summary>
    public RegistrationHookException(string message, Exception? inner = null)
        : base(message, inner)
    {
    }
}

/// <summary>
/// Registers and unregisters participants in the SML when service groups are created and deleted. The default does
/// nothing; the SML integration replaces it.
/// </summary>
public interface IRegistrationHook
{
    /// <summary>Registers the participant.</summary>
    Task CreateServiceGroupAsync(ParticipantIdentifier participantId, CancellationToken cancellationToken = default);

    /// <summary>Undoes <see cref="CreateServiceGroupAsync"/> after the database failed.</summary>
    Task UndoCreateServiceGroupAsync(ParticipantIdentifier participantId, CancellationToken cancellationToken = default);

    /// <summary>Unregisters the participant.</summary>
    Task DeleteServiceGroupAsync(ParticipantIdentifier participantId, CancellationToken cancellationToken = default);

    /// <summary>Undoes <see cref="DeleteServiceGroupAsync"/> after the database failed.</summary>
    Task UndoDeleteServiceGroupAsync(ParticipantIdentifier participantId, CancellationToken cancellationToken = default);
}

/// <summary>A registration hook that does nothing (SML integration off).</summary>
public sealed class NullRegistrationHook : IRegistrationHook
{
    /// <summary>The instance.</summary>
    public static readonly NullRegistrationHook Instance = new();

    /// <inheritdoc/>
    public Task CreateServiceGroupAsync(ParticipantIdentifier participantId, CancellationToken cancellationToken = default) => Task.CompletedTask;

    /// <inheritdoc/>
    public Task UndoCreateServiceGroupAsync(ParticipantIdentifier participantId, CancellationToken cancellationToken = default) => Task.CompletedTask;

    /// <inheritdoc/>
    public Task DeleteServiceGroupAsync(ParticipantIdentifier participantId, CancellationToken cancellationToken = default) => Task.CompletedTask;

    /// <inheritdoc/>
    public Task UndoDeleteServiceGroupAsync(ParticipantIdentifier participantId, CancellationToken cancellationToken = default) => Task.CompletedTask;
}
