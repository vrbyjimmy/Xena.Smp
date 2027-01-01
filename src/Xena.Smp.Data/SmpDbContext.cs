// Xena.Smp - .NET port of phoss-SMP (https://github.com/phax/phoss-smp). Copyright 2026-2027 Jakub Vrbata.
// The tables follow the PostgreSQL schema of phoss-smp-backend-sql (Flyway V1-V42 and the Access Point migration of
// the fork), Copyright Philip Helger and contributors, licensed under the Apache License, Version 2.0 (see LICENSE).

using Microsoft.AspNetCore.DataProtection.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Xena.Smp.Data.Entities;

namespace Xena.Smp.Data;

/// <summary>
/// The database of the SMP. The SMP tables keep the names, columns and keys of the PostgreSQL schema of phoss-SMP, so
/// that a database of phoss-SMP can be taken over; that includes users, roles, tokens and two-factor logins, which ASP.NET
/// Core Identity reaches through the stores in <see cref="Security"/>.
/// </summary>
public sealed class SmpDbContext(DbContextOptions<SmpDbContext> options, SmpTimeZone timeZone) : DbContext(options), IDataProtectionKeyContext
{
    /// <summary>The time zone of the times in the database.</summary>
    public SmpTimeZone TimeZone => timeZone;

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

    /// <summary>Users (<c>smp_secuser</c>), the deleted ones included.</summary>
    public DbSet<SmpUser> Users => Set<SmpUser>();

    /// <summary>Roles (<c>smp_secrole</c>), the deleted ones included.</summary>
    public DbSet<SmpRole> Roles => Set<SmpRole>();

    /// <summary>Groups of users (<c>smp_secusergroup</c>), the deleted ones included.</summary>
    public DbSet<UserGroupRow> UserGroups => Set<UserGroupRow>();

    /// <summary>API tokens of users (<c>smp_secusertoken</c>), the deleted ones included.</summary>
    public DbSet<UserTokenRow> UserTokens => Set<UserTokenRow>();

    /// <summary>Two-factor logins of users (<c>smp_sectotp</c>).</summary>
    public DbSet<UserTotpRow> UserTotps => Set<UserTotpRow>();

    /// <summary>Settings of users (<c>smp_secusersetting</c>).</summary>
    public DbSet<UserSettingRow> UserSettings => Set<UserSettingRow>();

    /// <summary>The logins of the administration.</summary>
    public DbSet<AdminSessionRow> AdminSessions => Set<AdminSessionRow>();

    /// <summary>The log levels set while the servers run.</summary>
    public DbSet<LogLevelRow> LogLevels => Set<LogLevelRow>();

    /// <summary>
    /// The ASP.NET Core Data Protection keys (<c>smp_data_protection_key</c>), shared by all nodes so that cookies and
    /// two-factor logins made by one node are valid on every other node.
    /// </summary>
    public DbSet<DataProtectionKey> DataProtectionKeys => Set<DataProtectionKey>();

    /// <inheritdoc/>
    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        // the columns have no time zone; of another zone than UTC, OnModelCreating replaces the conversion
        configurationBuilder.Properties<DateTimeOffset>().HaveConversion<UtcTimestampConverter>().HaveColumnType("timestamp without time zone");
    }

    /// <inheritdoc/>
    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);
        ConfigureDataProtection(builder);
        ConfigureSecurity(builder);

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
            e.Property(x => x.Id).HasColumnName("id").HasMaxLength(45).HasDefaultValue(string.Empty).ValueGeneratedNever();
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

            // the fork has no foreign key here: AccessPointManager and the managers saving endpoints keep them consistent
            e.HasOne(x => x.AccessPoint).WithMany().HasForeignKey(x => x.AccessPointId)
                .OnDelete(DeleteBehavior.NoAction).ExcludeForeignKeyFromMigrations();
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

        if (!timeZone.IsUtc)
        {
            ConfigureTimeZone(builder);
        }
    }

    /// <inheritdoc/>
    protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder)
        => optionsBuilder.ReplaceService<IModelCacheKeyFactory, TimeZoneModelCacheKeyFactory>();

    /// <summary>phoss-SMP stores local times of its zone; only the last modification of a service group is always UTC.</summary>
    private void ConfigureTimeZone(ModelBuilder builder)
    {
        var zone = timeZone;
        var converter = new ValueConverter<DateTimeOffset, DateTime>(v => zone.ToLocal(v), v => zone.FromLocal(v));
        foreach (var property in builder.Model.GetEntityTypes().SelectMany(e => e.GetProperties())
            .Where(p => (Nullable.GetUnderlyingType(p.ClrType) ?? p.ClrType) == typeof(DateTimeOffset)
                && !(p.DeclaringType.ClrType == typeof(ServiceGroupRow) && p.Name == nameof(ServiceGroupRow.LastModified))))
        {
            property.SetValueConverter(converter);
        }
    }

    private static void ConfigureDataProtection(ModelBuilder builder)
        => builder.Entity<DataProtectionKey>(e =>
        {
            e.ToTable("smp_data_protection_key");
            e.HasKey(x => x.Id).HasName("smp_data_protection_key_pkey");
            e.Property(x => x.Id).HasColumnName("id");
            e.Property(x => x.FriendlyName).HasColumnName("friendlyname");
            e.Property(x => x.Xml).HasColumnName("xml");
        });

    private static void ConfigureSecurity(ModelBuilder builder)
    {
        builder.Entity<SmpUser>(e =>
        {
            SecurityObject(e, "smp_secuser");
            e.Property(x => x.UserName).HasColumnName("loginname").HasMaxLength(200);
            e.Property(x => x.Email).HasColumnName("email").HasMaxLength(200);
            e.Property(x => x.PasswordAlgorithm).HasColumnName("pwalgo").HasMaxLength(100);
            e.Property(x => x.PasswordSalt).HasColumnName("pwsalt");
            e.Property(x => x.PasswordHashValue).HasColumnName("pwhash");
            e.Property(x => x.FirstName).HasColumnName("firstname");
            e.Property(x => x.LastName).HasColumnName("lastname");
            e.Property(x => x.Description).HasColumnName("description");
            e.Property(x => x.Locale).HasColumnName("locale").HasMaxLength(20);
            e.Property(x => x.LastLoginDateTime).HasColumnName("lastlogindt");
            e.Property(x => x.LoginCount).HasColumnName("logincount");
            e.Property(x => x.FailedLogins).HasColumnName("failedlogins");
            e.Property(x => x.Disabled).HasColumnName("disabled");
            e.Ignore(x => x.PasswordHash);
            e.Ignore(x => x.SecurityStamp);
            e.Ignore(x => x.ConcurrencyStamp);
            e.Ignore(x => x.LockoutEnd);
            e.HasIndex(x => x.UserName).HasDatabaseName("ix_smp_secuser_loginname");
            e.HasIndex(x => x.Email).HasDatabaseName("ix_smp_secuser_email");
        });

        builder.Entity<SmpRole>(e =>
        {
            e.Ignore(x => x.ConcurrencyStamp);
            SecurityObject(e, "smp_secrole");
            e.Property(x => x.Name).HasColumnName("name").HasMaxLength(255);
            e.Property(x => x.Description).HasColumnName("description");
        });

        builder.Entity<UserGroupRow>(e =>
        {
            SecurityObject(e, "smp_secusergroup");
            e.Property(x => x.Name).HasColumnName("name").HasMaxLength(255);
            e.Property(x => x.Description).HasColumnName("description");
            e.Property(x => x.UserIds).HasColumnName("userids");
            e.Property(x => x.RoleIds).HasColumnName("roleids");
        });

        builder.Entity<UserTokenRow>(e =>
        {
            SecurityObject(e, "smp_secusertoken");
            e.Property(x => x.AccessTokens).HasColumnName("accesstokens");
            e.Property(x => x.UserId).HasColumnName("userid").HasMaxLength(45);
            e.Property(x => x.Description).HasColumnName("description");
            e.HasIndex(x => x.UserId).HasDatabaseName("ix_smp_secusertoken_userid");
        });

        builder.Entity<UserTotpRow>(e =>
        {
            e.ToTable("smp_sectotp");
            e.HasKey(x => x.UserId).HasName("smp_sectotp_pkey");
            e.Property(x => x.UserId).HasColumnName("userid").HasMaxLength(45);
            e.Property(x => x.Secret).HasColumnName("secret").HasMaxLength(128);
            e.Property(x => x.Enabled).HasColumnName("enabled");
            e.Property(x => x.RegistrationDateTime).HasColumnName("regdt");
            e.Property(x => x.LastUsedTimeSlot).HasColumnName("lastslot");
            e.Property(x => x.RecoveryCodes).HasColumnName("reccodes").HasMaxLength(4000);
            e.Property(x => x.ConfirmationDateTime).HasColumnName("confdt");
        });

        builder.Entity<UserSettingRow>(e =>
        {
            e.ToTable("smp_secusersetting");
            e.HasKey(x => new { x.UserId, x.Key }).HasName("smp_secusersetting_pkey");
            e.Property(x => x.UserId).HasColumnName("userid").HasMaxLength(45);
            e.Property(x => x.Key).HasColumnName("settingkey").HasMaxLength(255);
            e.Property(x => x.Value).HasColumnName("settingvalue");
            e.Property(x => x.LastModificationDateTime).HasColumnName("lastmoddt");
            e.Property(x => x.LastModificationUserId).HasColumnName("lastmoduserid").HasMaxLength(45);
        });

        builder.Entity<AdminSessionRow>(e =>
        {
            e.ToTable("smp_admin_session");
            e.HasKey(x => x.Id).HasName("smp_admin_session_pkey");
            e.Property(x => x.Id).HasColumnName("id").HasMaxLength(45);
            e.Property(x => x.UserId).HasColumnName("userid").HasMaxLength(45);
            e.Property(x => x.Stamp).HasColumnName("stamp").HasMaxLength(100);
            e.Property(x => x.LoginDateTime).HasColumnName("login_dt");
            e.Property(x => x.LastAccessDateTime).HasColumnName("lastaccess_dt");
            e.Property(x => x.Address).HasColumnName("address").HasMaxLength(64);
            e.Property(x => x.UserAgent).HasColumnName("useragent").HasMaxLength(255);
            e.HasIndex(x => x.UserId).HasDatabaseName("ix_smp_admin_session_userid");
        });

        builder.Entity<LogLevelRow>(e =>
        {
            e.ToTable("smp_log_level");
            e.HasKey(x => x.Category).HasName("smp_log_level_pkey");
            e.Property(x => x.Category).HasColumnName("category").HasMaxLength(255);
            e.Property(x => x.Level).HasColumnName("level").HasMaxLength(20);
        });

        builder.Entity<TomcatSessionRow>(e =>
        {
            e.ToTable("tomcat_sessions");
            e.HasKey(x => x.SessionId).HasName("tomcat_sessions_pkey");
            e.Property(x => x.SessionId).HasColumnName("session_id").HasMaxLength(100);
            e.Property(x => x.ValidSession).HasColumnName("valid_session").HasColumnType("character(1)").HasDefaultValue("1");
            e.Property(x => x.MaxInactive).HasColumnName("max_inactive");
            e.Property(x => x.LastAccess).HasColumnName("last_access");
            e.Property(x => x.AppName).HasColumnName("app_name").HasMaxLength(255);
            e.Property(x => x.SessionData).HasColumnName("session_data");
            e.HasIndex(x => x.AppName).HasDatabaseName("idx_app_name");
        });
    }

    private static void SecurityObject<T>(EntityTypeBuilder<T> e, string table)
        where T : SecurityRow
    {
        e.ToTable(table);
        e.HasKey(x => x.Id).HasName(table + "_pkey");
        e.Property(x => x.Id).HasColumnName("id").HasMaxLength(45).ValueGeneratedNever();
        e.Property(x => x.CreationDateTime).HasColumnName("creationdt");
        e.Property(x => x.CreationUserId).HasColumnName("creationuserid").HasMaxLength(45);
        e.Property(x => x.LastModificationDateTime).HasColumnName("lastmoddt");
        e.Property(x => x.LastModificationUserId).HasColumnName("lastmoduserid").HasMaxLength(45);
        e.Property(x => x.DeletionDateTime).HasColumnName("deletedt");
        e.Property(x => x.DeletionUserId).HasColumnName("deleteuserid").HasMaxLength(45);
        e.Property(x => x.Attributes).HasColumnName("attrs");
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

    /// <summary>A model per time zone: the conversion of the times is a part of it.</summary>
    private sealed class TimeZoneModelCacheKeyFactory : IModelCacheKeyFactory
    {
        public object Create(DbContext context, bool designTime) => (context.GetType(), ((SmpDbContext)context).TimeZone.Id, designTime);
    }

    /// <summary>Stores a <see cref="DateTimeOffset"/> as its UTC time in a column without time zone, and reads it back as UTC.</summary>
    private sealed class UtcTimestampConverter() : ValueConverter<DateTimeOffset, DateTime>(
        v => DateTime.SpecifyKind(v.UtcDateTime, DateTimeKind.Unspecified),
        v => new DateTimeOffset(DateTime.SpecifyKind(v, DateTimeKind.Utc)));
}
