// Xena.Smp - .NET port of phoss-SMP (https://github.com/phax/phoss-smp). Copyright 2026 Jakub Vrbata.
// The tables follow the PostgreSQL schema of phoss-smp-backend-sql, Copyright Philip Helger and contributors,
// licensed under the Apache License, Version 2.0 (see LICENSE).

using Microsoft.AspNetCore.Identity;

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

/// <summary>An API token of a user for the writable REST API (<c>Authorization: Bearer</c>).</summary>
public sealed class ApiTokenRow
{
    public string Id { get; set; } = null!;
    public string UserId { get; set; } = null!;
    public SmpUser User { get; set; } = null!;
    public string TokenHash { get; set; } = null!;
    public string? Description { get; set; }
    public DateTimeOffset CreationDateTime { get; set; }
    public DateTimeOffset? ExpirationDateTime { get; set; }
    public DateTimeOffset? LastUsedDateTime { get; set; }
    public DateTimeOffset? RevocationDateTime { get; set; }
}

/// <summary>A user of the SMP (ASP.NET Core Identity).</summary>
public sealed class SmpUser : IdentityUser
{
    public string? FirstName { get; set; }
    public string? LastName { get; set; }
    public string? Description { get; set; }
    public string? Locale { get; set; }
    public DateTimeOffset CreationDateTime { get; set; }
    public DateTimeOffset? LastLoginDateTime { get; set; }
    public int LoginCount { get; set; }
    public bool Disabled { get; set; }
    public List<ApiTokenRow> ApiTokens { get; set; } = [];
}

/// <summary>A role of the SMP (ASP.NET Core Identity).</summary>
public sealed class SmpRole : IdentityRole
{
    public SmpRole()
    {
    }

    public SmpRole(string roleName)
        : base(roleName)
    {
    }

    public string? Description { get; set; }
}
