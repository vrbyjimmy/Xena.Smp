// Xena.Smp - .NET port of phoss-SMP (https://github.com/phax/phoss-smp). Copyright 2026-2027 Jakub Vrbata.
// The tables follow the PostgreSQL schema of phoss-smp-backend-sql, Copyright Philip Helger and contributors,
// licensed under the Apache License, Version 2.0 (see LICENSE).

namespace Xena.Smp.Data.Entities;

#pragma warning disable CS1591 // The rows are plain mirrors of the tables; the tables are described in SmpDbContext.

public sealed class ServiceGroupRow
{
    public string ParticipantScheme { get; set; } = null!;
    public string ParticipantValue { get; set; } = null!;
    public string? Extension { get; set; }
    public string? CustomProperties { get; set; }
    public DateTimeOffset? LastModified { get; set; }
    public List<OwnershipRow> Ownerships { get; set; } = [];
}

public sealed class OwnershipRow
{
    public string ParticipantScheme { get; set; } = null!;
    public string ParticipantValue { get; set; } = null!;
    public string UserName { get; set; } = null!;
}

public sealed class ServiceMetadataRow
{
    public string ParticipantScheme { get; set; } = null!;
    public string ParticipantValue { get; set; } = null!;
    public string DocumentTypeScheme { get; set; } = null!;
    public string DocumentTypeValue { get; set; } = null!;
    public string? Extension { get; set; }
    public List<ProcessRow> Processes { get; set; } = [];
}

public sealed class ProcessRow
{
    public string ParticipantScheme { get; set; } = null!;
    public string ParticipantValue { get; set; } = null!;
    public string DocumentTypeScheme { get; set; } = null!;
    public string DocumentTypeValue { get; set; } = null!;
    public string ProcessScheme { get; set; } = null!;
    public string ProcessValue { get; set; } = null!;
    public string? Extension { get; set; }
    public List<EndpointRow> Endpoints { get; set; } = [];
}

public sealed class EndpointRow
{
    public string Id { get; set; } = null!;
    public string ParticipantScheme { get; set; } = null!;
    public string ParticipantValue { get; set; } = null!;
    public string DocumentTypeScheme { get; set; } = null!;
    public string DocumentTypeValue { get; set; } = null!;
    public string ProcessScheme { get; set; } = null!;
    public string ProcessValue { get; set; } = null!;
    public string? Certificate { get; set; }
    public string? EndpointReference { get; set; }
    public string? MinimumAuthenticationLevel { get; set; }
    public bool RequireBusinessLevelSignature { get; set; }
    public DateTimeOffset? ServiceActivation { get; set; }
    public string ServiceDescription { get; set; } = string.Empty;
    public DateTimeOffset? ServiceExpiration { get; set; }
    public string TechnicalContactUrl { get; set; } = string.Empty;
    public string? TechnicalInformationUrl { get; set; }
    public string TransportProfile { get; set; } = null!;
    public string? Extension { get; set; }
    public string? AccessPointId { get; set; }
    public AccessPointRow? AccessPoint { get; set; }
}

public sealed class RedirectRow
{
    public string ParticipantScheme { get; set; } = null!;
    public string ParticipantValue { get; set; } = null!;
    public string DocumentTypeScheme { get; set; } = null!;
    public string DocumentTypeValue { get; set; } = null!;
    public string? CertificateUid { get; set; }
    public string RedirectionUrl { get; set; } = null!;
    public string? Extension { get; set; }
    public string? Certificate { get; set; }
}

public sealed class BusinessEntityRow
{
    public string Id { get; set; } = null!;
    public string ParticipantId { get; set; } = null!;
    public string? Name { get; set; }
    public string? Names { get; set; }
    public string CountryCode { get; set; } = null!;
    public string? GeographicalInformation { get; set; }
    public string? Identifiers { get; set; }
    public string? WebsiteUris { get; set; }
    public string? Contacts { get; set; }
    public string? AdditionalInformation { get; set; }
    public DateOnly? RegistrationDate { get; set; }
}

public sealed class TransportProfileRow
{
    public string Id { get; set; } = null!;
    public string Name { get; set; } = null!;
    public bool IsDeprecated { get; set; }
}

public sealed class AccessPointRow
{
    public string Id { get; set; } = null!;
    public string Name { get; set; } = null!;
    public string? EndpointReference { get; set; }
    public string? Certificate { get; set; }
}

public sealed class ParticipantMigrationRow
{
    public string Id { get; set; } = null!;
    public string Direction { get; set; } = null!;
    public string State { get; set; } = null!;
    public string ParticipantId { get; set; } = null!;
    public DateTimeOffset InitiationDateTime { get; set; }
    public string MigrationKey { get; set; } = null!;
}

public sealed class SmlInfoRow
{
    public string Id { get; set; } = null!;
    public string DisplayName { get; set; } = null!;
    public string DnsZone { get; set; } = null!;
    public string ServiceUrl { get; set; } = null!;
    public string ManageSmp { get; set; } = null!;
    public string ManageParticipant { get; set; } = null!;
    public bool ClientCertificateRequired { get; set; }
}

public sealed class SettingRow
{
    public string Id { get; set; } = null!;
    public string? Value { get; set; }
}

public sealed class AuditRow
{
    public int Id { get; set; }
    public DateTimeOffset DateTime { get; set; }
    public string UserId { get; set; } = null!;
    public string ActionType { get; set; } = null!;
    public bool Success { get; set; }
    public string? Action { get; set; }
}

public sealed class SysMessageRow
{
    public int Id { get; set; }
    public string MessageType { get; set; } = null!;
    public DateTimeOffset? LastUpdate { get; set; }
    public string? Message { get; set; }
}

public sealed class SysMigrationRow
{
    public int Id { get; set; }
    public string MigrationId { get; set; } = null!;
    public DateTimeOffset ExecutionDateTime { get; set; }
    public bool Success { get; set; }
    public string? ErrorMessage { get; set; }
}

public sealed class LongRunningJobRow
{
    public string Id { get; set; } = null!;
    public DateTimeOffset StartDateTime { get; set; }
    public string JobData { get; set; } = null!;
    public string? JobType { get; set; }
}

/// <summary>What <c>smp_secuser</c>, <c>smp_secrole</c>, <c>smp_secusergroup</c> and <c>smp_secusertoken</c> have in common.</summary>
public abstract class SecurityRow
{
    public string Id { get; set; } = Guid.NewGuid().ToString();
    public DateTimeOffset? CreationDateTime { get; set; }
    public string? CreationUserId { get; set; }
    public DateTimeOffset? LastModificationDateTime { get; set; }
    public string? LastModificationUserId { get; set; }

    /// <summary>Set for a deleted object, which stays in the table.</summary>
    public DateTimeOffset? DeletionDateTime { get; set; }
    public string? DeletionUserId { get; set; }

    /// <summary>Further attributes: a JSON object with text values, see <see cref="Security.SmpAttributes"/>.</summary>
    public string? Attributes { get; set; }
}

/// <summary>A group of users (<c>smp_secusergroup</c>). A user has the roles of its groups.</summary>
public sealed class UserGroupRow : SecurityRow
{
    public string Name { get; set; } = null!;
    public string? Description { get; set; }

    /// <summary>The IDs of the users: a JSON array.</summary>
    public string? UserIds { get; set; }

    /// <summary>The IDs of the roles: a JSON array.</summary>
    public string? RoleIds { get; set; }
}

/// <summary>An API token of a user for the writable REST API (<c>smp_secusertoken</c>).</summary>
public sealed class UserTokenRow : SecurityRow
{
    /// <summary>The access tokens, the last one is the current one: a JSON array, see <see cref="Security.SmpAccessTokens"/>.</summary>
    public string? AccessTokens { get; set; }
    public string UserId { get; set; } = null!;
    public string? Description { get; set; }
}

/// <summary>The two-factor login of a user (<c>smp_sectotp</c>).</summary>
public sealed class UserTotpRow
{
    public string UserId { get; set; } = null!;

    /// <summary>The shared secret in Base32.</summary>
    public string Secret { get; set; } = null!;

    /// <summary>Whether the user has confirmed it; before that it is not asked for.</summary>
    public bool Enabled { get; set; }
    public DateTimeOffset RegistrationDateTime { get; set; }

    /// <summary>The time slot of the last code used: this code and older ones are refused.</summary>
    public long? LastUsedTimeSlot { get; set; }

    /// <summary>The hashes of the unused recovery codes, one per line.</summary>
    public string? RecoveryCodes { get; set; }
    public DateTimeOffset? ConfirmationDateTime { get; set; }
}

/// <summary>A setting of a user (<c>smp_secusersetting</c>).</summary>
public sealed class UserSettingRow
{
    public string UserId { get; set; } = null!;
    public string Key { get; set; } = null!;
    public string? Value { get; set; }
    public DateTimeOffset? LastModificationDateTime { get; set; }
    public string? LastModificationUserId { get; set; }
}

/// <summary>A session of Tomcat (<c>tomcat_sessions</c>): only part of the structure of phoss-SMP, never used.</summary>
public sealed class TomcatSessionRow
{
    public string SessionId { get; set; } = null!;
    public string ValidSession { get; set; } = "1";
    public int MaxInactive { get; set; }
    public long LastAccess { get; set; }
    public string? AppName { get; set; }
    public byte[]? SessionData { get; set; }
}

/// <summary>A login of the administration (<c>smp_admin_session</c>; not a table of phoss-SMP, which keeps its logins in memory).</summary>
public sealed class AdminSessionRow
{
    /// <summary>The ID, which the cookie of the login has too.</summary>
    public string Id { get; set; } = null!;

    /// <summary>The user.</summary>
    public string UserId { get; set; } = null!;

    /// <summary>The security stamp of the user: when it has changed, the login has ended.</summary>
    public string Stamp { get; set; } = null!;

    /// <summary>When the user logged in.</summary>
    public DateTimeOffset LoginDateTime { get; set; }

    /// <summary>When the last call was made, to the minute.</summary>
    public DateTimeOffset LastAccessDateTime { get; set; }

    /// <summary>The address of the client.</summary>
    public string? Address { get; set; }

    /// <summary>The browser as it names itself.</summary>
    public string? UserAgent { get; set; }
}

/// <summary>A log level set while the servers run (<c>smp_log_level</c>; not a table of phoss-SMP, where it lasts until the restart).</summary>
public sealed class LogLevelRow
{
    /// <summary>The start of the names of the loggers; empty = all that have no level of their own.</summary>
    public string Category { get; set; } = null!;

    /// <summary>The name of the level.</summary>
    public string Level { get; set; } = null!;
}
