using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Xena.Smp.Data.Migrations;

/// <inheritdoc />
public partial class _20270101085709_LoginsAndLogLevels : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "smp_admin_session",
            columns: table => new
            {
                id = table.Column<string>(type: "character varying(45)", maxLength: 45, nullable: false),
                userid = table.Column<string>(type: "character varying(45)", maxLength: 45, nullable: false),
                stamp = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                login_dt = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                lastaccess_dt = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                address = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                useragent = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("smp_admin_session_pkey", x => x.id);
            });

        migrationBuilder.CreateTable(
            name: "smp_log_level",
            columns: table => new
            {
                category = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                level = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("smp_log_level_pkey", x => x.category);
            });

        migrationBuilder.CreateIndex(
            name: "ix_smp_admin_session_userid",
            table: "smp_admin_session",
            column: "userid");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "smp_admin_session");

        migrationBuilder.DropTable(
            name: "smp_log_level");
    }
}
