using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace AvaBot.Infra.Migrations
{
    /// <inheritdoc />
    public partial class AgentSecuritySettings : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<short>(
                name: "connections_per_origin",
                table: "avabot_agents",
                type: "smallint",
                nullable: true);

            migrationBuilder.AddColumn<short>(
                name: "messages_per_minute_per_contact",
                table: "avabot_agents",
                type: "smallint",
                nullable: true);

            migrationBuilder.AddColumn<short>(
                name: "questions_per_minute",
                table: "avabot_agents",
                type: "smallint",
                nullable: true);

            migrationBuilder.AddColumn<short>(
                name: "questions_per_session",
                table: "avabot_agents",
                type: "smallint",
                nullable: true);

            migrationBuilder.AddColumn<short>(
                name: "sessions_per_hour_per_origin",
                table: "avabot_agents",
                type: "smallint",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "avabot_agent_security_changes",
                columns: table => new
                {
                    security_change_id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    agent_id = table.Column<long>(type: "bigint", nullable: false),
                    user_id = table.Column<long>(type: "bigint", nullable: false),
                    setting = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    old_value = table.Column<int>(type: "integer", nullable: true),
                    new_value = table.Column<int>(type: "integer", nullable: true),
                    created_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("avabot_agent_security_changes_pkey", x => x.security_change_id);
                    table.ForeignKey(
                        name: "avabot_fk_agents_security_changes",
                        column: x => x.agent_id,
                        principalTable: "avabot_agents",
                        principalColumn: "agent_id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_avabot_agent_security_changes_agent_created",
                table: "avabot_agent_security_changes",
                columns: new[] { "agent_id", "created_at" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "avabot_agent_security_changes");

            migrationBuilder.DropColumn(
                name: "connections_per_origin",
                table: "avabot_agents");

            migrationBuilder.DropColumn(
                name: "messages_per_minute_per_contact",
                table: "avabot_agents");

            migrationBuilder.DropColumn(
                name: "questions_per_minute",
                table: "avabot_agents");

            migrationBuilder.DropColumn(
                name: "questions_per_session",
                table: "avabot_agents");

            migrationBuilder.DropColumn(
                name: "sessions_per_hour_per_origin",
                table: "avabot_agents");
        }
    }
}
