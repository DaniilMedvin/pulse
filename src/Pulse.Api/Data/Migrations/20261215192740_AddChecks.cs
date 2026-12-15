using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Pulse.Api.Data.Migrations;

/// <inheritdoc />
public partial class _20261215192740_AddChecks : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "checks",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                monitor_id = table.Column<int>(type: "integer", nullable: false),
                checked_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                is_up = table.Column<bool>(type: "boolean", nullable: false),
                status_code = table.Column<int>(type: "integer", nullable: true),
                response_time_ms = table.Column<int>(type: "integer", nullable: false),
                error = table.Column<string>(type: "text", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_checks", x => x.id);
                table.ForeignKey(
                    name: "fk_checks_monitors_monitor_id",
                    column: x => x.monitor_id,
                    principalTable: "monitors",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "ix_checks_monitor_id_checked_at",
            table: "checks",
            columns: new[] { "monitor_id", "checked_at" });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "checks");
    }
}
