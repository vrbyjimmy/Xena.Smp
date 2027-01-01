// Xena.Smp - .NET port of phoss-SMP. Copyright 2026-2027 Jakub Vrbata.
// Ports the audit model of ph-oton (https://github.com/phax/ph-oton), Copyright Philip Helger.
// Licensed under the Apache License, Version 2.0 (see LICENSE).

namespace Xena.Smp.Audit;

/// <summary>The kind of an audited action; the ID is stored in <c>smp_audit.actiontype</c>.</summary>
public enum AuditActionType
{
    /// <summary>An object was created (<c>create</c>).</summary>
    Create,

    /// <summary>An object was changed (<c>modify</c>).</summary>
    Modify,

    /// <summary>An object was deleted (<c>delete</c>).</summary>
    Delete,

    /// <summary>A deleted object was restored (<c>undelete</c>).</summary>
    Undelete,

    /// <summary>An action was run (<c>execute</c>).</summary>
    Execute,
}

/// <summary>Object types of the audit, as phoss-SMP names them.</summary>
public static class AuditObjectTypes
{
    /// <summary>Service group.</summary>
    public const string ServiceGroup = "smpservicegroup";

    /// <summary>Service information.</summary>
    public const string ServiceInformation = "smpserviceinformation";

    /// <summary>Redirect.</summary>
    public const string Redirect = "smpredirect";

    /// <summary>Business card.</summary>
    public const string BusinessCard = "smpbusinesscard";

    /// <summary>Participant migration.</summary>
    public const string ParticipantMigration = "SmpParticipantMigration";

    /// <summary>Access Point.</summary>
    public const string AccessPoint = "smpaccesspoint";

    /// <summary>Transport profile.</summary>
    public const string TransportProfile = "smp.transport.profile";

    /// <summary>SML information.</summary>
    public const string SmlInfo = "sml.info";

    /// <summary>Settings.</summary>
    public const string Settings = "smp-settings";

    /// <summary>API token of a user.</summary>
    public const string ApiToken = "usertoken";

    /// <summary>User.</summary>
    public const string User = "user";

    /// <summary>User group.</summary>
    public const string UserGroup = "usergroup";

    /// <summary>Role.</summary>
    public const string Role = "role";

    /// <summary>Two-factor login of a user.</summary>
    public const string UserTotp = "SmpUserTotp";
}

/// <summary>Writes the audit trail.</summary>
public interface ISmpAuditor
{
    /// <summary>Records an action of the current user.</summary>
    /// <param name="type">The kind of action.</param>
    /// <param name="success">Whether it succeeded.</param>
    /// <param name="objectType">The object type or action name, see <see cref="AuditObjectTypes"/>.</param>
    /// <param name="args">The arguments; written as a JSON array.</param>
    /// <returns>A task done when the entry is written. A failure to write is logged, never thrown.</returns>
    Task AuditAsync(AuditActionType type, bool success, string objectType, params object?[] args);
}

/// <summary>An auditor that records nothing.</summary>
public sealed class NullSmpAuditor : ISmpAuditor
{
    /// <summary>The instance.</summary>
    public static readonly NullSmpAuditor Instance = new();

    /// <inheritdoc/>
    public Task AuditAsync(AuditActionType type, bool success, string objectType, params object?[] args) => Task.CompletedTask;
}
