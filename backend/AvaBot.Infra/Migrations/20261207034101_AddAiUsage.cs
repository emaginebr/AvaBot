using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace AvaBot.Infra.Migrations
{
    /// <inheritdoc />
    public partial class AddAiUsage : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "avabot_ai_usage",
                columns: table => new
                {
                    ai_usage_id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                    agent_id = table.Column<long>(type: "bigint", nullable: false),
                    chat_session_id = table.Column<long>(type: "bigint", nullable: true),
                    usage_type = table.Column<int>(type: "integer", nullable: false),
                    channel = table.Column<int>(type: "integer", nullable: true),
                    provider = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    model = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    operation = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    input_tokens = table.Column<int>(type: "integer", nullable: true),
                    output_tokens = table.Column<int>(type: "integer", nullable: true),
                    cached_input_tokens = table.Column<int>(type: "integer", nullable: true),
                    reasoning_tokens = table.Column<int>(type: "integer", nullable: true),
                    duration_ms = table.Column<int>(type: "integer", nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("avabot_ai_usage_pkey", x => x.ai_usage_id);
                    table.ForeignKey(
                        name: "avabot_fk_agents_ai_usage",
                        column: x => x.agent_id,
                        principalTable: "avabot_agents",
                        principalColumn: "agent_id");
                    table.ForeignKey(
                        name: "avabot_fk_chat_sessions_ai_usage",
                        column: x => x.chat_session_id,
                        principalTable: "avabot_chat_sessions",
                        principalColumn: "chat_session_id");
                });

            migrationBuilder.CreateIndex(
                name: "ix_avabot_ai_usage_agent_created",
                table: "avabot_ai_usage",
                columns: new[] { "agent_id", "created_at" });

            migrationBuilder.CreateIndex(
                name: "ix_avabot_ai_usage_chat_session_id",
                table: "avabot_ai_usage",
                column: "chat_session_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "avabot_ai_usage");
        }
    }
}
