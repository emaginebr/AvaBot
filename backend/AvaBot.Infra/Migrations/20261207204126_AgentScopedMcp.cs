using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace AvaBot.Infra.Migrations
{
    /// <inheritdoc />
    public partial class AgentScopedMcp : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "avabot_mcp_access_keys");

            migrationBuilder.AddColumn<long>(
                name: "panel_user_id",
                table: "avabot_chat_sessions",
                type: "bigint",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "avabot_agent_mcp_tokens",
                columns: table => new
                {
                    agent_mcp_token_id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                    agent_id = table.Column<long>(type: "bigint", nullable: false),
                    name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    token_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    token_prefix = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: false),
                    created_by_user_id = table.Column<long>(type: "bigint", nullable: true),
                    status = table.Column<int>(type: "integer", nullable: false, defaultValue: 1),
                    created_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    last_used_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    revoked_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("avabot_agent_mcp_tokens_pkey", x => x.agent_mcp_token_id);
                    table.ForeignKey(
                        name: "fk_agent_mcp_token_agent",
                        column: x => x.agent_id,
                        principalTable: "avabot_agents",
                        principalColumn: "agent_id");
                    table.ForeignKey(
                        name: "fk_agent_mcp_token_user",
                        column: x => x.created_by_user_id,
                        principalTable: "avabot_users",
                        principalColumn: "user_id");
                });

            migrationBuilder.CreateTable(
                name: "avabot_agent_function_logs",
                columns: table => new
                {
                    agent_function_log_id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                    agent_id = table.Column<long>(type: "bigint", nullable: false),
                    function_name = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    source = table.Column<int>(type: "integer", nullable: false),
                    agent_mcp_token_id = table.Column<long>(type: "bigint", nullable: true),
                    user_id = table.Column<long>(type: "bigint", nullable: true),
                    success = table.Column<bool>(type: "boolean", nullable: false),
                    error_message = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    created_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("avabot_agent_function_logs_pkey", x => x.agent_function_log_id);
                    table.ForeignKey(
                        name: "fk_agent_function_log_agent",
                        column: x => x.agent_id,
                        principalTable: "avabot_agents",
                        principalColumn: "agent_id");
                    table.ForeignKey(
                        name: "fk_agent_function_log_token",
                        column: x => x.agent_mcp_token_id,
                        principalTable: "avabot_agent_mcp_tokens",
                        principalColumn: "agent_mcp_token_id");
                    table.ForeignKey(
                        name: "fk_agent_function_log_user",
                        column: x => x.user_id,
                        principalTable: "avabot_users",
                        principalColumn: "user_id");
                });

            migrationBuilder.CreateIndex(
                name: "IX_avabot_chat_sessions_panel_user_id",
                table: "avabot_chat_sessions",
                column: "panel_user_id");

            migrationBuilder.CreateIndex(
                name: "ix_agent_function_logs_agent_created",
                table: "avabot_agent_function_logs",
                columns: new[] { "agent_id", "created_at" });

            migrationBuilder.CreateIndex(
                name: "IX_avabot_agent_function_logs_agent_mcp_token_id",
                table: "avabot_agent_function_logs",
                column: "agent_mcp_token_id");

            migrationBuilder.CreateIndex(
                name: "IX_avabot_agent_function_logs_user_id",
                table: "avabot_agent_function_logs",
                column: "user_id");

            migrationBuilder.CreateIndex(
                name: "ix_agent_mcp_tokens_agent_status",
                table: "avabot_agent_mcp_tokens",
                columns: new[] { "agent_id", "status" });

            migrationBuilder.CreateIndex(
                name: "ix_agent_mcp_tokens_hash",
                table: "avabot_agent_mcp_tokens",
                column: "token_hash",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_avabot_agent_mcp_tokens_created_by_user_id",
                table: "avabot_agent_mcp_tokens",
                column: "created_by_user_id");

            migrationBuilder.AddForeignKey(
                name: "fk_chat_session_panel_user",
                table: "avabot_chat_sessions",
                column: "panel_user_id",
                principalTable: "avabot_users",
                principalColumn: "user_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_chat_session_panel_user",
                table: "avabot_chat_sessions");

            migrationBuilder.DropTable(
                name: "avabot_agent_function_logs");

            migrationBuilder.DropTable(
                name: "avabot_agent_mcp_tokens");

            migrationBuilder.DropIndex(
                name: "IX_avabot_chat_sessions_panel_user_id",
                table: "avabot_chat_sessions");

            migrationBuilder.DropColumn(
                name: "panel_user_id",
                table: "avabot_chat_sessions");

            migrationBuilder.CreateTable(
                name: "avabot_mcp_access_keys",
                columns: table => new
                {
                    mcp_access_key_id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                    user_id = table.Column<long>(type: "bigint", nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    key_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    key_prefix = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    last_used_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    revoked_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    status = table.Column<int>(type: "integer", nullable: false, defaultValue: 1)
                },
                constraints: table =>
                {
                    table.PrimaryKey("avabot_mcp_access_keys_pkey", x => x.mcp_access_key_id);
                    table.ForeignKey(
                        name: "avabot_fk_users_mcp_access_keys",
                        column: x => x.user_id,
                        principalTable: "avabot_users",
                        principalColumn: "user_id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "avabot_mcp_access_keys_key_hash_key",
                table: "avabot_mcp_access_keys",
                column: "key_hash",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_avabot_mcp_access_keys_user_id",
                table: "avabot_mcp_access_keys",
                column: "user_id");
        }
    }
}
