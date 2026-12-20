using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Pulse.Api.Data.Migrations;

/// <inheritdoc />
public partial class _20261220113000_AddMonitorOwner : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        // Сначала null: у существующих мониторов владельца ещё нет, 0 нарушил бы внешний ключ
        migrationBuilder.AddColumn<int>(
            name: "user_id",
            table: "monitors",
            type: "integer",
            nullable: true);

        // Старые мониторы — владельцу; если его нет (свежая база без Owner:*), отдать некому — удаляем вместе с проверками
        migrationBuilder.Sql("UPDATE monitors SET user_id = (SELECT id FROM users WHERE is_owner LIMIT 1)");
        migrationBuilder.Sql("DELETE FROM monitors WHERE user_id IS NULL");

        migrationBuilder.AlterColumn<int>(
            name: "user_id",
            table: "monitors",
            type: "integer",
            nullable: false,
            oldClrType: typeof(int),
            oldType: "integer",
            oldNullable: true);

        migrationBuilder.CreateIndex(
            name: "ix_monitors_user_id",
            table: "monitors",
            column: "user_id");

        migrationBuilder.AddForeignKey(
            name: "fk_monitors_users_user_id",
            table: "monitors",
            column: "user_id",
            principalTable: "users",
            principalColumn: "id",
            onDelete: ReferentialAction.Cascade);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "fk_monitors_users_user_id",
            table: "monitors");

        migrationBuilder.DropIndex(
            name: "ix_monitors_user_id",
            table: "monitors");

        migrationBuilder.DropColumn(
            name: "user_id",
            table: "monitors");
    }
}
