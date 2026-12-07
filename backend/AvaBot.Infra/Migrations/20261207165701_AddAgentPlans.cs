using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace AvaBot.Infra.Migrations
{
    /// <inheritdoc />
    public partial class AddAgentPlans : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "billing_cycle",
                table: "avabot_agents",
                type: "integer",
                nullable: false,
                defaultValue: 1);

            migrationBuilder.AddColumn<long>(
                name: "extra_token_balance",
                table: "avabot_agents",
                type: "bigint",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.AddColumn<string>(
                name: "plan_key",
                table: "avabot_agents",
                type: "character varying(40)",
                maxLength: 40,
                nullable: false,
                defaultValue: "max");

            migrationBuilder.AddColumn<DateTime>(
                name: "plan_renews_at",
                table: "avabot_agents",
                type: "timestamp without time zone",
                nullable: false,
                defaultValue: new DateTime(1, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified));

            migrationBuilder.AddColumn<DateTime>(
                name: "plan_started_at",
                table: "avabot_agents",
                type: "timestamp without time zone",
                nullable: false,
                defaultValue: new DateTime(1, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified));

            migrationBuilder.CreateTable(
                name: "avabot_agent_images",
                columns: table => new
                {
                    agent_id = table.Column<long>(type: "bigint", nullable: false),
                    content = table.Column<byte[]>(type: "bytea", nullable: false),
                    content_type = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    size_bytes = table.Column<int>(type: "integer", nullable: false),
                    sha256 = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    updated_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("avabot_agent_images_pkey", x => x.agent_id);
                    table.ForeignKey(
                        name: "fk_agent_image",
                        column: x => x.agent_id,
                        principalTable: "avabot_agents",
                        principalColumn: "agent_id");
                });

            migrationBuilder.CreateTable(
                name: "avabot_agent_plan_changes",
                columns: table => new
                {
                    agent_plan_change_id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                    agent_id = table.Column<long>(type: "bigint", nullable: false),
                    from_plan_key = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    to_plan_key = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    billing_cycle = table.Column<int>(type: "integer", nullable: false),
                    changed_by_user_id = table.Column<long>(type: "bigint", nullable: true),
                    reason = table.Column<int>(type: "integer", nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("avabot_agent_plan_changes_pkey", x => x.agent_plan_change_id);
                    table.ForeignKey(
                        name: "fk_agent_plan_change",
                        column: x => x.agent_id,
                        principalTable: "avabot_agents",
                        principalColumn: "agent_id");
                    table.ForeignKey(
                        name: "fk_user_agent_plan_change",
                        column: x => x.changed_by_user_id,
                        principalTable: "avabot_users",
                        principalColumn: "user_id");
                });

            migrationBuilder.CreateTable(
                name: "avabot_agent_token_packs",
                columns: table => new
                {
                    agent_token_pack_id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                    agent_id = table.Column<long>(type: "bigint", nullable: false),
                    tokens = table.Column<long>(type: "bigint", nullable: false),
                    added_by_user_id = table.Column<long>(type: "bigint", nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("avabot_agent_token_packs_pkey", x => x.agent_token_pack_id);
                    table.ForeignKey(
                        name: "fk_agent_token_pack",
                        column: x => x.agent_id,
                        principalTable: "avabot_agents",
                        principalColumn: "agent_id");
                    table.ForeignKey(
                        name: "fk_user_agent_token_pack",
                        column: x => x.added_by_user_id,
                        principalTable: "avabot_users",
                        principalColumn: "user_id");
                });

            migrationBuilder.CreateIndex(
                name: "ix_avabot_agent_plan_changes_agent_id_created_at",
                table: "avabot_agent_plan_changes",
                columns: new[] { "agent_id", "created_at" });

            migrationBuilder.CreateIndex(
                name: "IX_avabot_agent_plan_changes_changed_by_user_id",
                table: "avabot_agent_plan_changes",
                column: "changed_by_user_id");

            migrationBuilder.CreateIndex(
                name: "IX_avabot_agent_token_packs_added_by_user_id",
                table: "avabot_agent_token_packs",
                column: "added_by_user_id");

            migrationBuilder.CreateIndex(
                name: "ix_avabot_agent_token_packs_agent_id_created_at",
                table: "avabot_agent_token_packs",
                columns: new[] { "agent_id", "created_at" });

            // Carga (feature 028, research R9): todos os agentes existentes no Max, ciclo mensal, com
            // renovacao um mes apos a implantacao e uma linha de historico "migracao" (sem usuario).
            migrationBuilder.Sql(@"
                UPDATE avabot_agents
                   SET plan_key = 'max',
                       billing_cycle = 1,
                       plan_started_at = (now() AT TIME ZONE 'UTC'),
                       plan_renews_at = (now() AT TIME ZONE 'UTC') + interval '1 month';");

            migrationBuilder.Sql(@"
                INSERT INTO avabot_agent_plan_changes (agent_id, from_plan_key, to_plan_key, billing_cycle, changed_by_user_id, reason, created_at)
                SELECT agent_id, NULL, 'max', 1, NULL, 3, (now() AT TIME ZONE 'UTC')
                  FROM avabot_agents;");

            // A cota do mes corrente (mes do horario de Brasilia, UTC-3) passa a ser a do Max; o consumo
            // do mes fica, entao o saldo e 10 milhoes menos o que ja foi usado (FR-024).
            migrationBuilder.Sql(@"
                UPDATE avabot_agent_token_balances
                   SET quota_tokens = 10000000,
                       updated_at = (now() AT TIME ZONE 'UTC')
                 WHERE period_start = date_trunc('month', (now() AT TIME ZONE 'UTC') - interval '3 hours')::date;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "avabot_agent_images");

            migrationBuilder.DropTable(
                name: "avabot_agent_plan_changes");

            migrationBuilder.DropTable(
                name: "avabot_agent_token_packs");

            migrationBuilder.DropColumn(
                name: "billing_cycle",
                table: "avabot_agents");

            migrationBuilder.DropColumn(
                name: "extra_token_balance",
                table: "avabot_agents");

            migrationBuilder.DropColumn(
                name: "plan_key",
                table: "avabot_agents");

            migrationBuilder.DropColumn(
                name: "plan_renews_at",
                table: "avabot_agents");

            migrationBuilder.DropColumn(
                name: "plan_started_at",
                table: "avabot_agents");
        }
    }
}
