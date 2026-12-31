using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Xena.Smp.Data.Migrations;

/// <inheritdoc />
public partial class _20261231151324_InitialCreate : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "AspNetRoles",
            columns: table => new
            {
                Id = table.Column<string>(type: "text", nullable: false),
                Description = table.Column<string>(type: "text", nullable: true),
                Name = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                NormalizedName = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                ConcurrencyStamp = table.Column<string>(type: "text", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_AspNetRoles", x => x.Id);
            });

        migrationBuilder.CreateTable(
            name: "AspNetUsers",
            columns: table => new
            {
                Id = table.Column<string>(type: "text", nullable: false),
                FirstName = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                LastName = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                Description = table.Column<string>(type: "text", nullable: true),
                Locale = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                CreationDateTime = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                LastLoginDateTime = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                LoginCount = table.Column<int>(type: "integer", nullable: false),
                Disabled = table.Column<bool>(type: "boolean", nullable: false),
                UserName = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                NormalizedUserName = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                Email = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                NormalizedEmail = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                EmailConfirmed = table.Column<bool>(type: "boolean", nullable: false),
                PasswordHash = table.Column<string>(type: "text", nullable: true),
                SecurityStamp = table.Column<string>(type: "text", nullable: true),
                ConcurrencyStamp = table.Column<string>(type: "text", nullable: true),
                PhoneNumber = table.Column<string>(type: "text", nullable: true),
                PhoneNumberConfirmed = table.Column<bool>(type: "boolean", nullable: false),
                TwoFactorEnabled = table.Column<bool>(type: "boolean", nullable: false),
                LockoutEnd = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                LockoutEnabled = table.Column<bool>(type: "boolean", nullable: false),
                AccessFailedCount = table.Column<int>(type: "integer", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_AspNetUsers", x => x.Id);
            });

        migrationBuilder.CreateTable(
            name: "smp_access_point",
            columns: table => new
            {
                id = table.Column<string>(type: "character varying(45)", maxLength: 45, nullable: false),
                name = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                endpointreference = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                certificate = table.Column<string>(type: "text", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("smp_access_point_pkey", x => x.id);
            });

        migrationBuilder.CreateTable(
            name: "smp_audit",
            columns: table => new
            {
                id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.SerialColumn),
                dt = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                userid = table.Column<string>(type: "character varying(45)", maxLength: 45, nullable: false),
                actiontype = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                success = table.Column<bool>(type: "boolean", nullable: false),
                action = table.Column<string>(type: "text", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("smp_audit_pkey", x => x.id);
            });

        migrationBuilder.CreateTable(
            name: "smp_bce",
            columns: table => new
            {
                id = table.Column<string>(type: "character varying(45)", maxLength: 45, nullable: false),
                pid = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                name = table.Column<string>(type: "text", nullable: true),
                names = table.Column<string>(type: "text", nullable: true),
                country = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                geoinfo = table.Column<string>(type: "text", nullable: true),
                identifiers = table.Column<string>(type: "text", nullable: true),
                websites = table.Column<string>(type: "text", nullable: true),
                contacts = table.Column<string>(type: "text", nullable: true),
                addon = table.Column<string>(type: "text", nullable: true),
                regdate = table.Column<DateOnly>(type: "date", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("smp_bce_pkey", x => x.id);
            });

        migrationBuilder.CreateTable(
            name: "smp_long_running_job",
            columns: table => new
            {
                id = table.Column<string>(type: "character varying(45)", maxLength: 45, nullable: false),
                start_dt = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                job_data = table.Column<string>(type: "text", nullable: false),
                job_type = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("smp_long_running_job_pkey", x => x.id);
            });

        migrationBuilder.CreateTable(
            name: "smp_pmigration",
            columns: table => new
            {
                id = table.Column<string>(type: "character varying(45)", maxLength: 45, nullable: false),
                direction = table.Column<string>(type: "character varying(45)", maxLength: 45, nullable: false),
                state = table.Column<string>(type: "character varying(45)", maxLength: 45, nullable: false),
                pid = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                initdt = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                migkey = table.Column<string>(type: "character varying(45)", maxLength: 45, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("smp_pmigration_pkey", x => x.id);
            });

        migrationBuilder.CreateTable(
            name: "smp_service_group",
            columns: table => new
            {
                businessidentifierscheme = table.Column<string>(type: "character varying(25)", maxLength: 25, nullable: false),
                businessidentifier = table.Column<string>(type: "character varying(135)", maxLength: 135, nullable: false),
                extension = table.Column<string>(type: "text", nullable: true),
                customproperties = table.Column<string>(type: "text", nullable: true),
                lastmoddt = table.Column<DateTime>(type: "timestamp without time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("smp_service_group_pkey", x => new { x.businessidentifierscheme, x.businessidentifier });
            });

        migrationBuilder.CreateTable(
            name: "smp_settings",
            columns: table => new
            {
                id = table.Column<string>(type: "character varying(45)", maxLength: 45, nullable: false),
                value = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("smp_settings_pkey", x => x.id);
            });

        migrationBuilder.CreateTable(
            name: "smp_sml_info",
            columns: table => new
            {
                id = table.Column<string>(type: "character varying(45)", maxLength: 45, nullable: false),
                displayname = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                dnszone = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                serviceurl = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                managesmp = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                manageparticipant = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                clientcert = table.Column<bool>(type: "boolean", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("smp_sml_info_pkey", x => x.id);
            });

        migrationBuilder.CreateTable(
            name: "smp_sys_message",
            columns: table => new
            {
                id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.SerialColumn),
                messagetype = table.Column<string>(type: "character varying(1)", maxLength: 1, nullable: false),
                lastupdate = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                message = table.Column<string>(type: "text", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("smp_sys_message_pkey", x => x.id);
            });

        migrationBuilder.CreateTable(
            name: "smp_sys_migration",
            columns: table => new
            {
                id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.SerialColumn),
                migration_id = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                execution_dt = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                success = table.Column<bool>(type: "boolean", nullable: false),
                error_msg = table.Column<string>(type: "text", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("smp_sys_migration_pkey", x => x.id);
            });

        migrationBuilder.CreateTable(
            name: "smp_tprofile",
            columns: table => new
            {
                id = table.Column<string>(type: "character varying(45)", maxLength: 45, nullable: false),
                name = table.Column<string>(type: "text", nullable: false),
                deprecated = table.Column<bool>(type: "boolean", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("smp_tprofile_pkey", x => x.id);
            });

        migrationBuilder.CreateTable(
            name: "AspNetRoleClaims",
            columns: table => new
            {
                Id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                RoleId = table.Column<string>(type: "text", nullable: false),
                ClaimType = table.Column<string>(type: "text", nullable: true),
                ClaimValue = table.Column<string>(type: "text", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_AspNetRoleClaims", x => x.Id);
                table.ForeignKey(
                    name: "FK_AspNetRoleClaims_AspNetRoles_RoleId",
                    column: x => x.RoleId,
                    principalTable: "AspNetRoles",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "AspNetUserClaims",
            columns: table => new
            {
                Id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                UserId = table.Column<string>(type: "text", nullable: false),
                ClaimType = table.Column<string>(type: "text", nullable: true),
                ClaimValue = table.Column<string>(type: "text", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_AspNetUserClaims", x => x.Id);
                table.ForeignKey(
                    name: "FK_AspNetUserClaims_AspNetUsers_UserId",
                    column: x => x.UserId,
                    principalTable: "AspNetUsers",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "AspNetUserLogins",
            columns: table => new
            {
                LoginProvider = table.Column<string>(type: "text", nullable: false),
                ProviderKey = table.Column<string>(type: "text", nullable: false),
                ProviderDisplayName = table.Column<string>(type: "text", nullable: true),
                UserId = table.Column<string>(type: "text", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_AspNetUserLogins", x => new { x.LoginProvider, x.ProviderKey });
                table.ForeignKey(
                    name: "FK_AspNetUserLogins_AspNetUsers_UserId",
                    column: x => x.UserId,
                    principalTable: "AspNetUsers",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "AspNetUserRoles",
            columns: table => new
            {
                UserId = table.Column<string>(type: "text", nullable: false),
                RoleId = table.Column<string>(type: "text", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_AspNetUserRoles", x => new { x.UserId, x.RoleId });
                table.ForeignKey(
                    name: "FK_AspNetUserRoles_AspNetRoles_RoleId",
                    column: x => x.RoleId,
                    principalTable: "AspNetRoles",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_AspNetUserRoles_AspNetUsers_UserId",
                    column: x => x.UserId,
                    principalTable: "AspNetUsers",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "AspNetUserTokens",
            columns: table => new
            {
                UserId = table.Column<string>(type: "text", nullable: false),
                LoginProvider = table.Column<string>(type: "text", nullable: false),
                Name = table.Column<string>(type: "text", nullable: false),
                Value = table.Column<string>(type: "text", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_AspNetUserTokens", x => new { x.UserId, x.LoginProvider, x.Name });
                table.ForeignKey(
                    name: "FK_AspNetUserTokens_AspNetUsers_UserId",
                    column: x => x.UserId,
                    principalTable: "AspNetUsers",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "smp_api_token",
            columns: table => new
            {
                id = table.Column<string>(type: "character varying(45)", maxLength: 45, nullable: false),
                userid = table.Column<string>(type: "character varying(450)", maxLength: 450, nullable: false),
                tokenhash = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                description = table.Column<string>(type: "text", nullable: true),
                creationdt = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                expirationdt = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                lastusedt = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                revocationdt = table.Column<DateTime>(type: "timestamp without time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("smp_api_token_pkey", x => x.id);
                table.ForeignKey(
                    name: "fk_smp_api_token_userid",
                    column: x => x.userid,
                    principalTable: "AspNetUsers",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "smp_ownership",
            columns: table => new
            {
                businessidentifierscheme = table.Column<string>(type: "character varying(25)", maxLength: 25, nullable: false),
                businessidentifier = table.Column<string>(type: "character varying(135)", maxLength: 135, nullable: false),
                username = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("smp_ownership_pkey", x => new { x.businessidentifierscheme, x.businessidentifier, x.username });
                table.ForeignKey(
                    name: "fk_smp_ownership_id",
                    columns: x => new { x.businessidentifierscheme, x.businessidentifier },
                    principalTable: "smp_service_group",
                    principalColumns: new[] { "businessidentifierscheme", "businessidentifier" },
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "smp_service_metadata",
            columns: table => new
            {
                businessidentifierscheme = table.Column<string>(type: "character varying(25)", maxLength: 25, nullable: false),
                businessidentifier = table.Column<string>(type: "character varying(135)", maxLength: 135, nullable: false),
                documentidentifierscheme = table.Column<string>(type: "character varying(25)", maxLength: 25, nullable: false),
                documentidentifier = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                extension = table.Column<string>(type: "text", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("smp_service_metadata_pkey", x => new { x.businessidentifierscheme, x.businessidentifier, x.documentidentifierscheme, x.documentidentifier });
                table.ForeignKey(
                    name: "fk_smp_service_metadata_businessidentifier",
                    columns: x => new { x.businessidentifierscheme, x.businessidentifier },
                    principalTable: "smp_service_group",
                    principalColumns: new[] { "businessidentifierscheme", "businessidentifier" },
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "smp_service_metadata_red",
            columns: table => new
            {
                businessidentifierscheme = table.Column<string>(type: "character varying(25)", maxLength: 25, nullable: false),
                businessidentifier = table.Column<string>(type: "character varying(135)", maxLength: 135, nullable: false),
                documentidentifierscheme = table.Column<string>(type: "character varying(25)", maxLength: 25, nullable: false),
                documentidentifier = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                certificateuid = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                redirectionurl = table.Column<string>(type: "text", nullable: false),
                extension = table.Column<string>(type: "text", nullable: true),
                certificate = table.Column<string>(type: "text", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("smp_service_metadata_redirection_pkey", x => new { x.documentidentifierscheme, x.businessidentifier, x.businessidentifierscheme, x.documentidentifier });
                table.ForeignKey(
                    name: "fk_smp_redirect_businessidentifier",
                    columns: x => new { x.businessidentifierscheme, x.businessidentifier },
                    principalTable: "smp_service_group",
                    principalColumns: new[] { "businessidentifierscheme", "businessidentifier" },
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "smp_process",
            columns: table => new
            {
                businessidentifierscheme = table.Column<string>(type: "character varying(25)", maxLength: 25, nullable: false),
                businessidentifier = table.Column<string>(type: "character varying(135)", maxLength: 135, nullable: false),
                documentidentifierscheme = table.Column<string>(type: "character varying(25)", maxLength: 25, nullable: false),
                documentidentifier = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                processidentifiertype = table.Column<string>(type: "character varying(25)", maxLength: 25, nullable: false),
                processidentifier = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                extension = table.Column<string>(type: "text", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("smp_process_pkey", x => new { x.businessidentifierscheme, x.businessidentifier, x.documentidentifierscheme, x.documentidentifier, x.processidentifiertype, x.processidentifier });
                table.ForeignKey(
                    name: "fk_smp_process_documentidentifierscheme",
                    columns: x => new { x.businessidentifierscheme, x.businessidentifier, x.documentidentifierscheme, x.documentidentifier },
                    principalTable: "smp_service_metadata",
                    principalColumns: new[] { "businessidentifierscheme", "businessidentifier", "documentidentifierscheme", "documentidentifier" },
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "smp_endpoint",
            columns: table => new
            {
                id = table.Column<string>(type: "character varying(45)", maxLength: 45, nullable: false),
                businessidentifierscheme = table.Column<string>(type: "character varying(25)", maxLength: 25, nullable: false),
                businessidentifier = table.Column<string>(type: "character varying(135)", maxLength: 135, nullable: false),
                documentidentifierscheme = table.Column<string>(type: "character varying(25)", maxLength: 25, nullable: false),
                documentidentifier = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                processidentifiertype = table.Column<string>(type: "character varying(25)", maxLength: 25, nullable: false),
                processidentifier = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                certificate = table.Column<string>(type: "text", nullable: true),
                endpointreference = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                minimumauthenticationlevel = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                requirebusinesslevelsignature = table.Column<bool>(type: "boolean", nullable: false),
                serviceactivationdate = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                servicedescription = table.Column<string>(type: "text", nullable: false),
                serviceexpirationdate = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                technicalcontacturl = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                technicalinformationurl = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                transportprofile = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                extension = table.Column<string>(type: "text", nullable: true),
                accesspointid = table.Column<string>(type: "character varying(45)", maxLength: 45, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("smp_endpoint_pkey", x => x.id);
                table.ForeignKey(
                    name: "fk_smp_endpoint_accesspointid",
                    column: x => x.accesspointid,
                    principalTable: "smp_access_point",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_smp_endpoint_documentidentifierscheme",
                    columns: x => new { x.businessidentifierscheme, x.businessidentifier, x.documentidentifierscheme, x.documentidentifier, x.processidentifiertype, x.processidentifier },
                    principalTable: "smp_process",
                    principalColumns: new[] { "businessidentifierscheme", "businessidentifier", "documentidentifierscheme", "documentidentifier", "processidentifiertype", "processidentifier" },
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "IX_AspNetRoleClaims_RoleId",
            table: "AspNetRoleClaims",
            column: "RoleId");

        migrationBuilder.CreateIndex(
            name: "RoleNameIndex",
            table: "AspNetRoles",
            column: "NormalizedName",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_AspNetUserClaims_UserId",
            table: "AspNetUserClaims",
            column: "UserId");

        migrationBuilder.CreateIndex(
            name: "IX_AspNetUserLogins_UserId",
            table: "AspNetUserLogins",
            column: "UserId");

        migrationBuilder.CreateIndex(
            name: "IX_AspNetUserRoles_RoleId",
            table: "AspNetUserRoles",
            column: "RoleId");

        migrationBuilder.CreateIndex(
            name: "EmailIndex",
            table: "AspNetUsers",
            column: "NormalizedEmail");

        migrationBuilder.CreateIndex(
            name: "UserNameIndex",
            table: "AspNetUsers",
            column: "NormalizedUserName",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ux_smp_access_point_name",
            table: "smp_access_point",
            column: "name",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_smp_api_token_userid",
            table: "smp_api_token",
            column: "userid");

        migrationBuilder.CreateIndex(
            name: "ux_smp_api_token_tokenhash",
            table: "smp_api_token",
            column: "tokenhash",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_smp_audit_dt",
            table: "smp_audit",
            column: "dt");

        migrationBuilder.CreateIndex(
            name: "ix_smp_audit_userid",
            table: "smp_audit",
            column: "userid");

        migrationBuilder.CreateIndex(
            name: "ix_smp_bce_pid",
            table: "smp_bce",
            column: "pid");

        migrationBuilder.CreateIndex(
            name: "ix_smp_endpoint_accesspointid",
            table: "smp_endpoint",
            column: "accesspointid");

        migrationBuilder.CreateIndex(
            name: "ix_smp_endpoint_process",
            table: "smp_endpoint",
            columns: new[] { "businessidentifierscheme", "businessidentifier", "documentidentifierscheme", "documentidentifier", "processidentifiertype", "processidentifier" });

        migrationBuilder.CreateIndex(
            name: "ix_smp_endpoint_tprofile",
            table: "smp_endpoint",
            column: "transportprofile");

        migrationBuilder.CreateIndex(
            name: "ix_smp_long_running_job_jt",
            table: "smp_long_running_job",
            column: "job_type");

        migrationBuilder.CreateIndex(
            name: "ix_smp_ownership_username",
            table: "smp_ownership",
            column: "username");

        migrationBuilder.CreateIndex(
            name: "ix_smp_pmigration_dir_state",
            table: "smp_pmigration",
            columns: new[] { "direction", "state" });

        migrationBuilder.CreateIndex(
            name: "ix_smp_pmigration_pid",
            table: "smp_pmigration",
            column: "pid");

        migrationBuilder.CreateIndex(
            name: "ix_smp_smr_participant",
            table: "smp_service_metadata_red",
            columns: new[] { "businessidentifierscheme", "businessidentifier" });

        migrationBuilder.CreateIndex(
            name: "idx_smp_sys_migration_mid",
            table: "smp_sys_migration",
            column: "migration_id");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "AspNetRoleClaims");

        migrationBuilder.DropTable(
            name: "AspNetUserClaims");

        migrationBuilder.DropTable(
            name: "AspNetUserLogins");

        migrationBuilder.DropTable(
            name: "AspNetUserRoles");

        migrationBuilder.DropTable(
            name: "AspNetUserTokens");

        migrationBuilder.DropTable(
            name: "smp_api_token");

        migrationBuilder.DropTable(
            name: "smp_audit");

        migrationBuilder.DropTable(
            name: "smp_bce");

        migrationBuilder.DropTable(
            name: "smp_endpoint");

        migrationBuilder.DropTable(
            name: "smp_long_running_job");

        migrationBuilder.DropTable(
            name: "smp_ownership");

        migrationBuilder.DropTable(
            name: "smp_pmigration");

        migrationBuilder.DropTable(
            name: "smp_service_metadata_red");

        migrationBuilder.DropTable(
            name: "smp_settings");

        migrationBuilder.DropTable(
            name: "smp_sml_info");

        migrationBuilder.DropTable(
            name: "smp_sys_message");

        migrationBuilder.DropTable(
            name: "smp_sys_migration");

        migrationBuilder.DropTable(
            name: "smp_tprofile");

        migrationBuilder.DropTable(
            name: "AspNetRoles");

        migrationBuilder.DropTable(
            name: "AspNetUsers");

        migrationBuilder.DropTable(
            name: "smp_access_point");

        migrationBuilder.DropTable(
            name: "smp_process");

        migrationBuilder.DropTable(
            name: "smp_service_metadata");

        migrationBuilder.DropTable(
            name: "smp_service_group");
    }
}
