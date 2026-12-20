using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Pulse.Api.Data.Migrations;

/// <inheritdoc />
public partial class _20261220114119_AddUserTelegram : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "telegram_bot_token",
            table: "users",
            type: "text",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "telegram_chat_id",
            table: "users",
            type: "text",
            nullable: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "telegram_bot_token",
            table: "users");

        migrationBuilder.DropColumn(
            name: "telegram_chat_id",
            table: "users");
    }
}
