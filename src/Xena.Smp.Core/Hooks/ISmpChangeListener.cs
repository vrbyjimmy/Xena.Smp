// Xena.Smp - .NET port of phoss-SMP (https://github.com/phax/phoss-smp).
// Copyright (C) 2014-2026 Philip Helger and contributors; .NET port Copyright 2026-2027 Jakub Vrbata.
// This Source Code Form is subject to the terms of the Mozilla Public License, v. 2.0. If a copy of the MPL
// was not distributed with this file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Xena.Smp.Domain;
using Xena.Smp.Identifiers;

namespace Xena.Smp.Hooks;

/// <summary>
/// Is told of changes of the SMP data after they are committed. All registered listeners are called; an exception of
/// a listener is logged and does not undo the change.
/// </summary>
public interface ISmpChangeListener
{
    /// <summary>A service group was created.</summary>
    Task ServiceGroupCreatedAsync(SmpServiceGroup serviceGroup, bool createdInSml) => Task.CompletedTask;

    /// <summary>A service group was changed.</summary>
    Task ServiceGroupUpdatedAsync(ParticipantIdentifier participantId) => Task.CompletedTask;

    /// <summary>A service group was deleted with everything below it.</summary>
    Task ServiceGroupDeletedAsync(ParticipantIdentifier participantId, bool deletedInSml) => Task.CompletedTask;

    /// <summary>A service information was created or replaced.</summary>
    Task ServiceInformationSavedAsync(SmpServiceInformation serviceInformation, bool created) => Task.CompletedTask;

    /// <summary>A service information was deleted.</summary>
    Task ServiceInformationDeletedAsync(ParticipantIdentifier participantId, DocumentTypeIdentifier documentTypeId) => Task.CompletedTask;

    /// <summary>A redirect was created or changed.</summary>
    Task RedirectSavedAsync(SmpRedirect redirect, bool created) => Task.CompletedTask;

    /// <summary>A redirect was deleted.</summary>
    Task RedirectDeletedAsync(ParticipantIdentifier participantId, DocumentTypeIdentifier documentTypeId) => Task.CompletedTask;

    /// <summary>A business card was created or replaced.</summary>
    Task BusinessCardSavedAsync(SmpBusinessCard businessCard, bool syncToDirectory) => Task.CompletedTask;

    /// <summary>A business card was deleted.</summary>
    Task BusinessCardDeletedAsync(ParticipantIdentifier participantId, bool syncToDirectory) => Task.CompletedTask;

    /// <summary>
    /// The URL or certificate of endpoints of many service groups changed at once (an Access Point or a bulk change).
    /// </summary>
    Task EndpointsChangedAsync() => Task.CompletedTask;

    /// <summary>The runtime settings were changed.</summary>
    Task SettingsChangedAsync() => Task.CompletedTask;
}
