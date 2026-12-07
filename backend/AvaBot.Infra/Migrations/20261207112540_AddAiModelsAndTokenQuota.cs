using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AvaBot.Infra.Migrations
{
    /// <inheritdoc />
    public partial class AddAiModelsAndTokenQuota : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.RenameColumn(
                name: "openai_api_key_encrypted",
                table: "avabot_agents",
                newName: "ai_api_key_encrypted");

            migrationBuilder.AddColumn<int>(
                name: "channel",
                table: "avabot_chat_sessions",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ai_mode",
                table: "avabot_ai_usage",
                type: "integer",
                nullable: false,
                defaultValue: 2);

            migrationBuilder.AddColumn<int>(
                name: "ai_api_format",
                table: "avabot_agents",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ai_base_url",
                table: "avabot_agents",
                type: "character varying(300)",
                maxLength: 300,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ai_mode",
                table: "avabot_agents",
                type: "integer",
                nullable: false,
                defaultValue: 1);

            migrationBuilder.AddColumn<int>(
                name: "ai_provider",
                table: "avabot_agents",
                type: "integer",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "avabot_agent_token_balances",
                columns: table => new
                {
                    agent_id = table.Column<long>(type: "bigint", nullable: false),
                    period_start = table.Column<DateOnly>(type: "date", nullable: false),
                    quota_tokens = table.Column<long>(type: "bigint", nullable: false),
                    used_tokens = table.Column<long>(type: "bigint", nullable: false, defaultValue: 0L),
                    blocked_messages = table.Column<int>(type: "integer", nullable: false, defaultValue: 0),
                    updated_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("avabot_agent_token_balances_pkey", x => new { x.agent_id, x.period_start });
                    table.ForeignKey(
                        name: "avabot_fk_agents_token_balances",
                        column: x => x.agent_id,
                        principalTable: "avabot_agents",
                        principalColumn: "agent_id",
                        onDelete: ReferentialAction.Cascade);
                });

            // Feature 027 (data-model, "Migracao"): quem ja tinha chave OpenAI continua nos modelos
            // proprios com a OpenAI, sem mudar de comportamento; os demais vao para os modelos da AvaBot
            // (o default da coluna). Nenhum agente para de responder.
            migrationBuilder.Sql(@"
                UPDATE avabot_agents
                SET ai_mode = 2, ai_provider = 1
                WHERE ai_api_key_encrypted IS NOT NULL AND ai_api_key_encrypted <> '';");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "avabot_agent_token_balances");

            migrationBuilder.DropColumn(
                name: "channel",
                table: "avabot_chat_sessions");

            migrationBuilder.DropColumn(
                name: "ai_mode",
                table: "avabot_ai_usage");

            migrationBuilder.DropColumn(
                name: "ai_api_format",
                table: "avabot_agents");

            migrationBuilder.DropColumn(
                name: "ai_base_url",
                table: "avabot_agents");

            migrationBuilder.DropColumn(
                name: "ai_mode",
                table: "avabot_agents");

            migrationBuilder.DropColumn(
                name: "ai_provider",
                table: "avabot_agents");

            migrationBuilder.RenameColumn(
                name: "ai_api_key_encrypted",
                table: "avabot_agents",
                newName: "openai_api_key_encrypted");
        }
    }
}
