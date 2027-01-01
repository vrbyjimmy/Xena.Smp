// Xena.Smp - .NET port of phoss-SMP (https://github.com/phax/phoss-smp).
// Copyright (C) 2014-2026 Philip Helger and contributors; .NET port Copyright 2026-2027 Jakub Vrbata.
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
    /// <summary>
    /// Gets ready for a change, before the transaction of the database begins: what follows must not need another
    /// connection to it, or many changes at once would wait for each other's. Returns <c>null</c> when participants are
    /// not registered anywhere.
    /// </summary>
    /// <exception cref="RegistrationHookException">The registration is not configured.</exception>
    Task<IRegistration?> PrepareAsync(CancellationToken cancellationToken = default);
}

/// <summary>A registration that is ready for one change; its end lets the next change begin.</summary>
public interface IRegistration : IDisposable
{
    /// <summary>Registers the participant. Returns what takes that back after the database failed; it must not need the database.</summary>
    Task<Func<Task>> CreateServiceGroupAsync(ParticipantIdentifier participantId, CancellationToken cancellationToken = default);

    /// <summary>Unregisters the participant. Returns what takes that back after the database failed; it must not need the database.</summary>
    Task<Func<Task>> DeleteServiceGroupAsync(ParticipantIdentifier participantId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Registers or unregisters the participant of a service group that exists and stays. Nothing is taken back, not even
    /// without an answer: the participant may have been registered before.
    /// </summary>
    Task SetRegistrationAsync(ParticipantIdentifier participantId, bool register, CancellationToken cancellationToken = default);
}

/// <summary>A registration hook that does nothing (SML integration off).</summary>
public sealed class NullRegistrationHook : IRegistrationHook
{
    /// <summary>The instance.</summary>
    public static readonly NullRegistrationHook Instance = new();

    /// <inheritdoc/>
    public Task<IRegistration?> PrepareAsync(CancellationToken cancellationToken = default) => Task.FromResult<IRegistration?>(null);
}
