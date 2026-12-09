using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace AvaBot.Infra.Migrations
{
    /// <inheritdoc />
    public partial class PlanPeriodsAndTokenLots : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "extra_token_balance",
                table: "avabot_agents");

            migrationBuilder.CreateTable(
                name: "avabot_agent_token_lots",
                columns: table => new
                {
                    lot_id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                    agent_id = table.Column<long>(type: "bigint", nullable: false),
                    source = table.Column<int>(type: "integer", nullable: false),
                    agent_purchase_id = table.Column<long>(type: "bigint", nullable: true),
                    plan_key = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    plan_name = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: true),
                    tokens_granted = table.Column<long>(type: "bigint", nullable: false),
                    tokens_used = table.Column<long>(type: "bigint", nullable: false, defaultValue: 0L),
                    starts_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    expires_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    revoked_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    revoke_reason = table.Column<int>(type: "integer", nullable: true),
                    created_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("avabot_agent_token_lots_pkey", x => x.lot_id);
                    table.ForeignKey(
                        name: "fk_agent_purchase_token_lot",
                        column: x => x.agent_purchase_id,
                        principalTable: "avabot_agent_purchases",
                        principalColumn: "agent_purchase_id");
                    table.ForeignKey(
                        name: "fk_agent_token_lot",
                        column: x => x.agent_id,
                        principalTable: "avabot_agents",
                        principalColumn: "agent_id");
                });

            migrationBuilder.CreateIndex(
                name: "ix_agent_token_lots_agent_expires",
                table: "avabot_agent_token_lots",
                columns: new[] { "agent_id", "expires_at" });

            migrationBuilder.CreateIndex(
                name: "ix_agent_token_lots_agent_starts",
                table: "avabot_agent_token_lots",
                columns: new[] { "agent_id", "starts_at" },
                descending: new[] { false, true });

            migrationBuilder.CreateIndex(
                name: "ux_agent_token_lots_purchase_start",
                table: "avabot_agent_token_lots",
                columns: new[] { "agent_purchase_id", "starts_at" },
                unique: true,
                filter: "agent_purchase_id IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "avabot_agent_token_lots");

            migrationBuilder.AddColumn<long>(
                name: "extra_token_balance",
                table: "avabot_agents",
                type: "bigint",
                nullable: false,
                defaultValue: 0L);
        }
    }
}
