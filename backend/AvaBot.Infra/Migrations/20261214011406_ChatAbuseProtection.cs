using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AvaBot.Infra.Migrations
{
    /// <inheritdoc />
    public partial class ChatAbuseProtection : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "client_ip",
                table: "avabot_chat_sessions",
                type: "character varying(45)",
                maxLength: 45,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "origin_site",
                table: "avabot_chat_sessions",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "user_agent",
                table: "avabot_chat_sessions",
                type: "character varying(300)",
                maxLength: 300,
                nullable: true);

            migrationBuilder.AddColumn<short>(
                name: "daily_public_cap_percent",
                table: "avabot_agents",
                type: "smallint",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "whatsapp_webhook_secret",
                table: "avabot_agents",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "avabot_agent_daily_usage",
                columns: table => new
                {
                    agent_id = table.Column<long>(type: "bigint", nullable: false),
                    day = table.Column<DateOnly>(type: "date", nullable: false),
                    public_tokens = table.Column<long>(type: "bigint", nullable: false, defaultValue: 0L),
                    low_balance_notified_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    exhausted_notified_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    daily_cap_notified_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("avabot_agent_daily_usage_pkey", x => new { x.agent_id, x.day });
                    table.ForeignKey(
                        name: "avabot_fk_agents_daily_usage",
                        column: x => x.agent_id,
                        principalTable: "avabot_agents",
                        principalColumn: "agent_id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "avabot_chat_blocks",
                columns: table => new
                {
                    agent_id = table.Column<long>(type: "bigint", nullable: false),
                    day = table.Column<DateOnly>(type: "date", nullable: false),
                    channel = table.Column<int>(type: "integer", nullable: false),
                    reason = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    blocked_count = table.Column<int>(type: "integer", nullable: false, defaultValue: 0)
                },
                constraints: table =>
                {
                    table.PrimaryKey("avabot_chat_blocks_pkey", x => new { x.agent_id, x.day, x.channel, x.reason });
                    table.ForeignKey(
                        name: "avabot_fk_agents_chat_blocks",
                        column: x => x.agent_id,
                        principalTable: "avabot_agents",
                        principalColumn: "agent_id",
                        onDelete: ReferentialAction.Cascade);
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "avabot_agent_daily_usage");

            migrationBuilder.DropTable(
                name: "avabot_chat_blocks");

            migrationBuilder.DropColumn(
                name: "client_ip",
                table: "avabot_chat_sessions");

            migrationBuilder.DropColumn(
                name: "origin_site",
                table: "avabot_chat_sessions");

            migrationBuilder.DropColumn(
                name: "user_agent",
                table: "avabot_chat_sessions");

            migrationBuilder.DropColumn(
                name: "daily_public_cap_percent",
                table: "avabot_agents");

            migrationBuilder.DropColumn(
                name: "whatsapp_webhook_secret",
                table: "avabot_agents");
        }
    }
}
