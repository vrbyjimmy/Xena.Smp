// Xena.Smp - .NET port of phoss-SMP (https://github.com/phax/phoss-smp).
// Copyright (C) 2014-2026 Philip Helger and contributors; .NET port Copyright 2026-2027 Jakub Vrbata.
// This Source Code Form is subject to the terms of the Mozilla Public License, v. 2.0. If a copy of the MPL
// was not distributed with this file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Xena.Smp.Extensions;
using Xena.Smp.Identifiers;

namespace Xena.Smp.Domain;

/// <summary>A service group: one participant registered in this SMP, with its owner.</summary>
public sealed class SmpServiceGroup
{
    /// <summary>Creates a service group.</summary>
    public SmpServiceGroup(string ownerId, ParticipantIdentifier participantId, string? extension = null, SgCustomPropertyList? customProperties = null)
    {
        ArgumentException.ThrowIfNullOrEmpty(ownerId);
        ArgumentNullException.ThrowIfNull(participantId);
        OwnerId = ownerId;
        ParticipantId = participantId;
        Extensions = SmpExtensionList.Of(extension);
        CustomProperties = customProperties;
    }

    /// <summary>The ID: the URI form of the participant identifier.</summary>
    public string Id => ParticipantId.UriEncoded;

    /// <summary>The participant identifier.</summary>
    public ParticipantIdentifier ParticipantId { get; }

    /// <summary>The ID of the owning user.</summary>
    public string OwnerId { get; set; }

    /// <summary>The extensions.</summary>
    public SmpExtensionList Extensions { get; }

    /// <summary>The custom properties, or <c>null</c> when there are none.</summary>
    public SgCustomPropertyList? CustomProperties { get; set; }

    /// <summary>The last change of the service group or anything below it (UTC), if known.</summary>
    public DateTimeOffset? LastModified { get; set; }
}
