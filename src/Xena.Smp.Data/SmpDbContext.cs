// Xena.Smp - .NET port of phoss-SMP (https://github.com/phax/phoss-smp). Copyright 2026 Jakub Vrbata.
// The tables follow the PostgreSQL schema of phoss-smp-backend-sql (Flyway V1-V42 and the Access Point migration of
// the fork), Copyright Philip Helger and contributors, licensed under the Apache License, Version 2.0 (see LICENSE).

using Microsoft.AspNetCore.DataProtection.EntityFrameworkCore;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Xena.Smp.Data.Entities;

namespace Xena.Smp.Data;

/// <summary>
/// The database of the SMP. The SMP tables keep the names, columns and keys of the PostgreSQL schema of phoss-SMP, so
/// that a database of phoss-SMP can be taken over; users, roles and two-factor logins are those of ASP.NET Core Identity.
/// </summary>
public sealed class SmpDbContext(DbContextOptions<SmpDbContext> options) : IdentityDbContext<SmpUser, SmpRole, string>(options), IDataProtectionKeyContext
{
    /// <summary>Service groups (<c>smp_service_group</c>).</summary>
    public DbSet<ServiceGroupRow> ServiceGroups => Set<ServiceGroupRow>();

    /// <summary>Owners of service groups (<c>smp_ownership</c>).</summary>
    public DbSet<OwnershipRow> Ownerships => Set<OwnershipRow>();

    /// <summary>Service information per document type (<c>smp_service_metadata</c>).</summary>
    public DbSet<ServiceMetadataRow> ServiceMetadata => Set<ServiceMetadataRow>();

    /// <summary>Processes (<c>smp_process</c>).</summary>
    public DbSet<ProcessRow> Processes => Set<ProcessRow>();

    /// <summary>Endpoints (<c>smp_endpoint</c>).</summary>
    public DbSet<EndpointRow> Endpoints => Set<EndpointRow>();

    /// <summary>Redirects (<c>smp_service_metadata_red</c>).</summary>
    public DbSet<RedirectRow> Redirects => Set<RedirectRow>();

    /// <summary>Business entities of business cards (<c>smp_bce</c>).</summary>
    public DbSet<BusinessEntityRow> BusinessEntities => Set<BusinessEntityRow>();

    /// <summary>Transport profiles (<c>smp_tprofile</c>).</summary>
    public DbSet<TransportProfileRow> TransportProfiles => Set<TransportProfileRow>();

    /// <summary>Access Points (<c>smp_access_point</c>).</summary>
    public DbSet<AccessPointRow> AccessPoints => Set<AccessPointRow>();

    /// <summary>Participant migrations (<c>smp_pmigration</c>).</summary>
    public DbSet<ParticipantMigrationRow> ParticipantMigrations => Set<ParticipantMigrationRow>();

    /// <summary>SML definitions (<c>smp_sml_info</c>).</summary>
    public DbSet<SmlInfoRow> SmlInfos => Set<SmlInfoRow>();

    /// <summary>Settings (<c>smp_settings</c>).</summary>
    public DbSet<SettingRow> Settings => Set<SettingRow>();

    /// <summary>Audit trail (<c>smp_audit</c>).</summary>
    public DbSet<AuditRow> AuditItems => Set<AuditRow>();

    /// <summary>The system message shown in the UI (<c>smp_sys_message</c>).</summary>
    public DbSet<SysMessageRow> SysMessages => Set<SysMessageRow>();

    /// <summary>Data migrations of the application that ran (<c>smp_sys_migration</c>).</summary>
    public DbSet<SysMigrationRow> SysMigrations => Set<SysMigrationRow>();

    /// <summary>Long running jobs (<c>smp_long_running_job</c>).</summary>
    public DbSet<LongRunningJobRow> LongRunningJobs => Set<LongRunningJobRow>();

    /// <summary>API tokens of users (<c>smp_api_token</c>).</summary>
    public DbSet<ApiTokenRow> ApiTokens => Set<ApiTokenRow>();

    /// <summary>
    /// The ASP.NET Core Data Protection keys (<c>smp_data_protection_key</c>), shared by all nodes so that cookies and
    /// two-factor logins made by one node are valid on every other node.
    /// </summary>
    public DbSet<DataProtectionKey> DataProtectionKeys => Set<DataProtectionKey>();

    /// <inheritdoc/>
    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        // phoss-SMP keeps UTC in "timestamp without time zone" columns
        configurationBuilder.Properties<DateTimeOffset>().HaveConversion<UtcTimestampConverter>().HaveColumnType("timestamp without time zone");
    }

    /// <inheritdoc/>
    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);
        ConfigureIdentity(builder);

        builder.Entity<ServiceGroupRow>(e =>
        {
            e.ToTable("smp_service_group");
            e.HasKey(x => new { x.ParticipantScheme, x.ParticipantValue }).HasName("smp_service_group_pkey");
            Participant(e.Property(x => x.ParticipantScheme), e.Property(x => x.ParticipantValue));
            e.Property(x => x.Extension).HasColumnName("extension");
            e.Property(x => x.CustomProperties).HasColumnName("customproperties");
            e.Property(x => x.LastModified).HasColumnName("lastmoddt");
            e.HasMany(x => x.Ownerships).WithOne().HasForeignKey(x => new { x.ParticipantScheme, x.ParticipantValue })
                .HasConstraintName("fk_smp_ownership_id").OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<OwnershipRow>(e =>
        {
            e.ToTable("smp_ownership");
            e.HasKey(x => new { x.ParticipantScheme, x.ParticipantValue, x.UserName }).HasName("smp_ownership_pkey");
            Participant(e.Property(x => x.ParticipantScheme), e.Property(x => x.ParticipantValue));
            e.Property(x => x.UserName).HasColumnName("username").HasMaxLength(256);
            e.HasIndex(x => x.UserName).HasDatabaseName("ix_smp_ownership_username");
        });

        builder.Entity<ServiceMetadataRow>(e =>
        {
            e.ToTable("smp_service_metadata");
            e.HasKey(x => new { x.ParticipantScheme, x.ParticipantValue, x.DocumentTypeScheme, x.DocumentTypeValue }).HasName("smp_service_metadata_pkey");
            Participant(e.Property(x => x.ParticipantScheme), e.Property(x => x.ParticipantValue));
            DocumentType(e.Property(x => x.DocumentTypeScheme), e.Property(x => x.DocumentTypeValue));
            e.Property(x => x.Extension).HasColumnName("extension");
            e.HasOne<ServiceGroupRow>().WithMany().HasForeignKey(x => new { x.ParticipantScheme, x.ParticipantValue })
                .HasConstraintName("fk_smp_service_metadata_businessidentifier").OnDelete(DeleteBehavior.Cascade);
            e.HasMany(x => x.Processes).WithOne()
                .HasForeignKey(x => new { x.ParticipantScheme, x.ParticipantValue, x.DocumentTypeScheme, x.DocumentTypeValue })
                .HasConstraintName("fk_smp_process_documentidentifierscheme").OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<ProcessRow>(e =>
        {
            e.ToTable("smp_process");
            e.HasKey(x => new { x.ParticipantScheme, x.ParticipantValue, x.DocumentTypeScheme, x.DocumentTypeValue, x.ProcessScheme, x.ProcessValue })
                .HasName("smp_process_pkey");
            Participant(e.Property(x => x.ParticipantScheme), e.Property(x => x.ParticipantValue));
            DocumentType(e.Property(x => x.DocumentTypeScheme), e.Property(x => x.DocumentTypeValue));
            Process(e.Property(x => x.ProcessScheme), e.Property(x => x.ProcessValue));
            e.Property(x => x.Extension).HasColumnName("extension");
            e.HasMany(x => x.Endpoints).WithOne()
                .HasForeignKey(x => new { x.ParticipantScheme, x.ParticipantValue, x.DocumentTypeScheme, x.DocumentTypeValue, x.ProcessScheme, x.ProcessValue })
                .HasConstraintName("fk_smp_endpoint_documentidentifierscheme").OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<EndpointRow>(e =>
        {
            e.ToTable("smp_endpoint");
            e.HasKey(x => x.Id).HasName("smp_endpoint_pkey");
            e.Property(x => x.Id).HasColumnName("id").HasMaxLength(45);
            Participant(e.Property(x => x.ParticipantScheme), e.Property(x => x.ParticipantValue));
            DocumentType(e.Property(x => x.DocumentTypeScheme), e.Property(x => x.DocumentTypeValue));
            Process(e.Property(x => x.ProcessScheme), e.Property(x => x.ProcessValue));
            e.Property(x => x.Certificate).HasColumnName("certificate");
            e.Property(x => x.EndpointReference).HasColumnName("endpointreference").HasMaxLength(256);
            e.Property(x => x.MinimumAuthenticationLevel).HasColumnName("minimumauthenticationlevel").HasMaxLength(256);
            e.Property(x => x.RequireBusinessLevelSignature).HasColumnName("requirebusinesslevelsignature");
            e.Property(x => x.ServiceActivation).HasColumnName("serviceactivationdate");
            e.Property(x => x.ServiceDescription).HasColumnName("servicedescription");
            e.Property(x => x.ServiceExpiration).HasColumnName("serviceexpirationdate");
            e.Property(x => x.TechnicalContactUrl).HasColumnName("technicalcontacturl").HasMaxLength(256);
            e.Property(x => x.TechnicalInformationUrl).HasColumnName("technicalinformationurl").HasMaxLength(256);
            e.Property(x => x.TransportProfile).HasColumnName("transportprofile").HasMaxLength(256);
            e.Property(x => x.Extension).HasColumnName("extension");
            e.Property(x => x.AccessPointId).HasColumnName("accesspointid").HasMaxLength(45);
            e.HasIndex(x => new { x.ParticipantScheme, x.ParticipantValue, x.DocumentTypeScheme, x.DocumentTypeValue, x.ProcessScheme, x.ProcessValue })
                .HasDatabaseName("ix_smp_endpoint_process");
            e.HasIndex(x => x.TransportProfile).HasDatabaseName("ix_smp_endpoint_tprofile");
            e.HasIndex(x => x.AccessPointId).HasDatabaseName("ix_smp_endpoint_accesspointid");
            e.HasOne(x => x.AccessPoint).WithMany().HasForeignKey(x => x.AccessPointId)
                .HasConstraintName("fk_smp_endpoint_accesspointid").OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<RedirectRow>(e =>
        {
            e.ToTable("smp_service_metadata_red");
            e.HasKey(x => new { x.DocumentTypeScheme, x.ParticipantValue, x.ParticipantScheme, x.DocumentTypeValue }).HasName("smp_service_metadata_redirection_pkey");
            Participant(e.Property(x => x.ParticipantScheme), e.Property(x => x.ParticipantValue));
            DocumentType(e.Property(x => x.DocumentTypeScheme), e.Property(x => x.DocumentTypeValue));
            e.Property(x => x.CertificateUid).HasColumnName("certificateuid").HasMaxLength(256);
            e.Property(x => x.RedirectionUrl).HasColumnName("redirectionurl");
            e.Property(x => x.Extension).HasColumnName("extension");
            e.Property(x => x.Certificate).HasColumnName("certificate");
            e.HasIndex(x => new { x.ParticipantScheme, x.ParticipantValue }).HasDatabaseName("ix_smp_smr_participant");
            e.HasOne<ServiceGroupRow>().WithMany().HasForeignKey(x => new { x.ParticipantScheme, x.ParticipantValue })
                .HasConstraintName("fk_smp_redirect_businessidentifier").OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<BusinessEntityRow>(e =>
        {
            e.ToTable("smp_bce");
            e.HasKey(x => x.Id).HasName("smp_bce_pkey");
            e.Property(x => x.Id).HasColumnName("id").HasMaxLength(45);
            e.Property(x => x.ParticipantId).HasColumnName("pid").HasMaxLength(255);
            e.Property(x => x.Name).HasColumnName("name");
            e.Property(x => x.Names).HasColumnName("names");
            e.Property(x => x.CountryCode).HasColumnName("country").HasMaxLength(3);
            e.Property(x => x.GeographicalInformation).HasColumnName("geoinfo");
            e.Property(x => x.Identifiers).HasColumnName("identifiers");
            e.Property(x => x.WebsiteUris).HasColumnName("websites");
            e.Property(x => x.Contacts).HasColumnName("contacts");
            e.Property(x => x.AdditionalInformation).HasColumnName("addon");
            e.Property(x => x.RegistrationDate).HasColumnName("regdate");
            e.HasIndex(x => x.ParticipantId).HasDatabaseName("ix_smp_bce_pid");
        });

        builder.Entity<TransportProfileRow>(e =>
        {
            e.ToTable("smp_tprofile");
            e.HasKey(x => x.Id).HasName("smp_tprofile_pkey");
            e.Property(x => x.Id).HasColumnName("id").HasMaxLength(45);
            e.Property(x => x.Name).HasColumnName("name");
            e.Property(x => x.IsDeprecated).HasColumnName("deprecated");
        });

        builder.Entity<AccessPointRow>(e =>
        {
            e.ToTable("smp_access_point");
            e.HasKey(x => x.Id).HasName("smp_access_point_pkey");
            e.Property(x => x.Id).HasColumnName("id").HasMaxLength(45);
            e.Property(x => x.Name).HasColumnName("name").HasMaxLength(64);
            e.Property(x => x.EndpointReference).HasColumnName("endpointreference").HasMaxLength(256);
            e.Property(x => x.Certificate).HasColumnName("certificate");
            e.HasIndex(x => x.Name).IsUnique().HasDatabaseName("ux_smp_access_point_name");
        });

        builder.Entity<ParticipantMigrationRow>(e =>
        {
            e.ToTable("smp_pmigration");
            e.HasKey(x => x.Id).HasName("smp_pmigration_pkey");
            e.Property(x => x.Id).HasColumnName("id").HasMaxLength(45);
            e.Property(x => x.Direction).HasColumnName("direction").HasMaxLength(45);
            e.Property(x => x.State).HasColumnName("state").HasMaxLength(45);
            e.Property(x => x.ParticipantId).HasColumnName("pid").HasMaxLength(255);
            e.Property(x => x.InitiationDateTime).HasColumnName("initdt");
            e.Property(x => x.MigrationKey).HasColumnName("migkey").HasMaxLength(45);
            e.HasIndex(x => new { x.Direction, x.State }).HasDatabaseName("ix_smp_pmigration_dir_state");
            e.HasIndex(x => x.ParticipantId).HasDatabaseName("ix_smp_pmigration_pid");
        });

        builder.Entity<SmlInfoRow>(e =>
        {
            e.ToTable("smp_sml_info");
            e.HasKey(x => x.Id).HasName("smp_sml_info_pkey");
            e.Property(x => x.Id).HasColumnName("id").HasMaxLength(45);
            e.Property(x => x.DisplayName).HasColumnName("displayname").HasMaxLength(256);
            e.Property(x => x.DnsZone).HasColumnName("dnszone").HasMaxLength(256);
            e.Property(x => x.ServiceUrl).HasColumnName("serviceurl").HasMaxLength(500);
            e.Property(x => x.ManageSmp).HasColumnName("managesmp").HasMaxLength(256);
            e.Property(x => x.ManageParticipant).HasColumnName("manageparticipant").HasMaxLength(256);
            e.Property(x => x.ClientCertificateRequired).HasColumnName("clientcert");
        });

        builder.Entity<SettingRow>(e =>
        {
            e.ToTable("smp_settings");
            e.HasKey(x => x.Id).HasName("smp_settings_pkey");
            e.Property(x => x.Id).HasColumnName("id").HasMaxLength(45);
            e.Property(x => x.Value).HasColumnName("value").HasMaxLength(500);
        });

        builder.Entity<AuditRow>(e =>
        {
            e.ToTable("smp_audit");
            e.HasKey(x => x.Id).HasName("smp_audit_pkey");
            e.Property(x => x.Id).HasColumnName("id").UseSerialColumn();
            e.Property(x => x.DateTime).HasColumnName("dt");
            e.Property(x => x.UserId).HasColumnName("userid").HasMaxLength(45);
            e.Property(x => x.ActionType).HasColumnName("actiontype").HasMaxLength(10);
            e.Property(x => x.Success).HasColumnName("success");
            e.Property(x => x.Action).HasColumnName("action");
            e.HasIndex(x => x.DateTime).HasDatabaseName("ix_smp_audit_dt");
            e.HasIndex(x => x.UserId).HasDatabaseName("ix_smp_audit_userid");
        });

        builder.Entity<SysMessageRow>(e =>
        {
            e.ToTable("smp_sys_message");
            e.HasKey(x => x.Id).HasName("smp_sys_message_pkey");
            e.Property(x => x.Id).HasColumnName("id").UseSerialColumn();
            e.Property(x => x.MessageType).HasColumnName("messagetype").HasMaxLength(1);
            e.Property(x => x.LastUpdate).HasColumnName("lastupdate");
            e.Property(x => x.Message).HasColumnName("message");
        });

        builder.Entity<SysMigrationRow>(e =>
        {
            e.ToTable("smp_sys_migration");
            e.HasKey(x => x.Id).HasName("smp_sys_migration_pkey");
            e.Property(x => x.Id).HasColumnName("id").UseSerialColumn();
            e.Property(x => x.MigrationId).HasColumnName("migration_id").HasMaxLength(256);
            e.Property(x => x.ExecutionDateTime).HasColumnName("execution_dt");
            e.Property(x => x.Success).HasColumnName("success");
            e.Property(x => x.ErrorMessage).HasColumnName("error_msg");
            e.HasIndex(x => x.MigrationId).HasDatabaseName("idx_smp_sys_migration_mid");
        });

        builder.Entity<LongRunningJobRow>(e =>
        {
            e.ToTable("smp_long_running_job");
            e.HasKey(x => x.Id).HasName("smp_long_running_job_pkey");
            e.Property(x => x.Id).HasColumnName("id").HasMaxLength(45);
            e.Property(x => x.StartDateTime).HasColumnName("start_dt");
            e.Property(x => x.JobData).HasColumnName("job_data");
            e.Property(x => x.JobType).HasColumnName("job_type").HasMaxLength(100);
            e.HasIndex(x => x.JobType).HasDatabaseName("ix_smp_long_running_job_jt");
        });

        builder.Entity<ApiTokenRow>(e =>
        {
            e.ToTable("smp_api_token");
            e.HasKey(x => x.Id).HasName("smp_api_token_pkey");
            e.Property(x => x.Id).HasColumnName("id").HasMaxLength(45);
            e.Property(x => x.UserId).HasColumnName("userid").HasMaxLength(450);
            e.Property(x => x.TokenHash).HasColumnName("tokenhash").HasMaxLength(128);
            e.Property(x => x.Description).HasColumnName("description");
            e.Property(x => x.CreationDateTime).HasColumnName("creationdt");
            e.Property(x => x.ExpirationDateTime).HasColumnName("expirationdt");
            e.Property(x => x.LastUsedDateTime).HasColumnName("lastusedt");
            e.Property(x => x.RevocationDateTime).HasColumnName("revocationdt");
            e.HasIndex(x => x.TokenHash).IsUnique().HasDatabaseName("ux_smp_api_token_tokenhash");
            e.HasIndex(x => x.UserId).HasDatabaseName("ix_smp_api_token_userid");
            e.HasOne(x => x.User).WithMany(x => x.ApiTokens).HasForeignKey(x => x.UserId)
                .HasConstraintName("fk_smp_api_token_userid").OnDelete(DeleteBehavior.Cascade);
        });
    }

    private static void ConfigureIdentity(ModelBuilder builder)
    {
        builder.Entity<DataProtectionKey>(e =>
        {
            e.ToTable("smp_data_protection_key");
            e.Property(x => x.Id).HasColumnName("id");
            e.Property(x => x.FriendlyName).HasColumnName("friendlyname");
            e.Property(x => x.Xml).HasColumnName("xml");
        });

        builder.Entity<SmpUser>(e =>
        {
            e.Property(x => x.FirstName).HasMaxLength(256);
            e.Property(x => x.LastName).HasMaxLength(256);
            e.Property(x => x.Locale).HasMaxLength(20);
        });
    }

    private static void Participant(PropertyBuilder<string> scheme, PropertyBuilder<string> value)
    {
        scheme.HasColumnName("businessidentifierscheme").HasMaxLength(25);
        value.HasColumnName("businessidentifier").HasMaxLength(135);
    }

    private static void DocumentType(PropertyBuilder<string> scheme, PropertyBuilder<string> value)
    {
        scheme.HasColumnName("documentidentifierscheme").HasMaxLength(25);
        value.HasColumnName("documentidentifier").HasMaxLength(500);
    }

    private static void Process(PropertyBuilder<string> scheme, PropertyBuilder<string> value)
    {
        scheme.HasColumnName("processidentifiertype").HasMaxLength(25);
        value.HasColumnName("processidentifier").HasMaxLength(200);
    }

    /// <summary>Stores a <see cref="DateTimeOffset"/> as its UTC time in a column without time zone, and reads it back as UTC.</summary>
    private sealed class UtcTimestampConverter() : ValueConverter<DateTimeOffset, DateTime>(
        v => DateTime.SpecifyKind(v.UtcDateTime, DateTimeKind.Unspecified),
        v => new DateTimeOffset(DateTime.SpecifyKind(v, DateTimeKind.Utc)));
}
