// Xena.Smp - .NET port of phoss-SMP (https://github.com/phax/phoss-smp).
// Copyright (C) 2014-2026 Philip Helger and contributors; .NET port Copyright 2026-2027 Jakub Vrbata.
// This Source Code Form is subject to the terms of the Mozilla Public License, v. 2.0. If a copy of the MPL
// was not distributed with this file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Xena.Smp.Identifiers;

namespace Xena.Smp.Domain;

/// <summary>A transport profile that endpoints may use.</summary>
public sealed record SmpTransportProfile(string Id, string Name, bool IsDeprecated);

/// <summary>The SML (Service Metadata Locator) an SMP is registered in.</summary>
public sealed record SmlInfo(
    string Id,
    string DisplayName,
    string DnsZone,
    string ManagementServiceUrl,
    string UrlSuffixManageSmp,
    string UrlSuffixManageParticipant,
    bool ClientCertificateRequired)
{
    /// <summary>The full URL of the service managing SMPs.</summary>
    public string ManageServiceMetaDataEndpointAddress => ManagementServiceUrl + UrlSuffixManageSmp;

    /// <summary>The full URL of the service managing participants.</summary>
    public string ManageParticipantIdentifierEndpointAddress => ManagementServiceUrl + UrlSuffixManageParticipant;
}

/// <summary>Direction of a participant migration.</summary>
public enum ParticipantMigrationDirection
{
    /// <summary>From this SMP to another one (ID <c>outbound</c>).</summary>
    Outbound,

    /// <summary>From another SMP to this one (ID <c>inbound</c>).</summary>
    Inbound,
}

/// <summary>State of a participant migration.</summary>
public enum ParticipantMigrationState
{
    /// <summary>Started, not finished (ID <c>inprogress</c>).</summary>
    InProgress,

    /// <summary>Cancelled (ID <c>cancelled</c>).</summary>
    Cancelled,

    /// <summary>Done (ID <c>migrated</c>).</summary>
    Migrated,
}

/// <summary>IDs of the migration enums, as stored in the database.</summary>
public static class ParticipantMigrationIds
{
    /// <summary>The ID of a direction.</summary>
    public static string GetId(this ParticipantMigrationDirection direction) => direction == ParticipantMigrationDirection.Inbound ? "inbound" : "outbound";

    /// <summary>The ID of a state.</summary>
    public static string GetId(this ParticipantMigrationState state) => state switch
    {
        ParticipantMigrationState.Cancelled => "cancelled",
        ParticipantMigrationState.Migrated => "migrated",
        _ => "inprogress",
    };

    /// <summary>The direction of an ID, or <c>null</c>.</summary>
    public static ParticipantMigrationDirection? DirectionFromId(string? id) => id switch
    {
        "outbound" => ParticipantMigrationDirection.Outbound,
        "inbound" => ParticipantMigrationDirection.Inbound,
        _ => null,
    };

    /// <summary>The state of an ID, or <c>null</c>.</summary>
    public static ParticipantMigrationState? StateFromId(string? id) => id switch
    {
        "inprogress" => ParticipantMigrationState.InProgress,
        "cancelled" => ParticipantMigrationState.Cancelled,
        "migrated" => ParticipantMigrationState.Migrated,
        _ => null,
    };

    /// <summary>Whether the state keeps a new migration of the participant from starting.</summary>
    public static bool PreventsNewMigration(this ParticipantMigrationState state) => state == ParticipantMigrationState.InProgress;
}

/// <summary>A migration of a participant between SMPs.</summary>
public sealed record SmpParticipantMigration(
    string Id,
    ParticipantMigrationDirection Direction,
    ParticipantMigrationState State,
    ParticipantIdentifier ParticipantId,
    DateTimeOffset InitiationDateTime,
    string MigrationKey);
