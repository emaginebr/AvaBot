using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace AvaBot.Infra.Migrations
{
    /// <inheritdoc />
    public partial class AddAgentPurchases : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "avabot_agent_purchases",
                columns: table => new
                {
                    agent_purchase_id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                    agent_id = table.Column<long>(type: "bigint", nullable: false),
                    type = table.Column<int>(type: "integer", nullable: false),
                    from_plan_key = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    from_plan_name = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: true),
                    to_plan_key = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    to_plan_name = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: true),
                    billing_cycle = table.Column<int>(type: "integer", nullable: true),
                    tokens = table.Column<long>(type: "bigint", nullable: true),
                    amount = table.Column<decimal>(type: "numeric(12,2)", nullable: true),
                    currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    payment_status = table.Column<int>(type: "integer", nullable: false),
                    user_id = table.Column<long>(type: "bigint", nullable: true),
                    created_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("avabot_agent_purchases_pkey", x => x.agent_purchase_id);
                    table.ForeignKey(
                        name: "fk_agent_purchase_agent",
                        column: x => x.agent_id,
                        principalTable: "avabot_agents",
                        principalColumn: "agent_id");
                    table.ForeignKey(
                        name: "fk_agent_purchase_user",
                        column: x => x.user_id,
                        principalTable: "avabot_users",
                        principalColumn: "user_id");
                });

            migrationBuilder.CreateIndex(
                name: "ix_agent_purchases_agent_created",
                table: "avabot_agent_purchases",
                columns: new[] { "agent_id", "created_at" },
                descending: new[] { false, true });

            migrationBuilder.CreateIndex(
                name: "IX_avabot_agent_purchases_user_id",
                table: "avabot_agent_purchases",
                column: "user_id");

            // Carga inicial (feature 031, research R2): trocas de plano ja feitas (reason = 2, Changed) e
            // pacotes de tokens. Valor nulo ("—") e situacao NotCharged (1). Criacao e migracao nao entram.
            migrationBuilder.Sql(@"
INSERT INTO avabot_agent_purchases
    (agent_id, type, from_plan_key, from_plan_name, to_plan_key, to_plan_name, billing_cycle, tokens,
     amount, currency, payment_status, user_id, created_at)
SELECT c.agent_id,
       CASE
           WHEN o.to_order > o.from_order THEN 1
           WHEN o.to_order < o.from_order THEN 2
           ELSE 3
       END,
       c.from_plan_key,
       CASE c.from_plan_key
           WHEN 'free' THEN 'Gratuito' WHEN 'basic' THEN 'Basic' WHEN 'pro' THEN 'Pro'
           WHEN 'business' THEN 'Business' WHEN 'business_bi' THEN 'Business + BI' WHEN 'max' THEN 'Max'
           ELSE c.from_plan_key
       END,
       c.to_plan_key,
       CASE c.to_plan_key
           WHEN 'free' THEN 'Gratuito' WHEN 'basic' THEN 'Basic' WHEN 'pro' THEN 'Pro'
           WHEN 'business' THEN 'Business' WHEN 'business_bi' THEN 'Business + BI' WHEN 'max' THEN 'Max'
           ELSE c.to_plan_key
       END,
       c.billing_cycle,
       NULL,
       NULL,
       'BRL',
       1,
       c.changed_by_user_id,
       c.created_at
FROM avabot_agent_plan_changes c
CROSS JOIN LATERAL (
    SELECT
        CASE c.from_plan_key
            WHEN 'free' THEN 1 WHEN 'basic' THEN 2 WHEN 'pro' THEN 3
            WHEN 'business' THEN 4 WHEN 'business_bi' THEN 5 WHEN 'max' THEN 6 ELSE 0
        END AS from_order,
        CASE c.to_plan_key
            WHEN 'free' THEN 1 WHEN 'basic' THEN 2 WHEN 'pro' THEN 3
            WHEN 'business' THEN 4 WHEN 'business_bi' THEN 5 WHEN 'max' THEN 6 ELSE 0
        END AS to_order
) o
WHERE c.reason = 2
ORDER BY c.created_at, c.agent_plan_change_id;");

            migrationBuilder.Sql(@"
INSERT INTO avabot_agent_purchases
    (agent_id, type, from_plan_key, from_plan_name, to_plan_key, to_plan_name, billing_cycle, tokens,
     amount, currency, payment_status, user_id, created_at)
SELECT p.agent_id, 4, NULL, NULL, NULL, NULL, NULL, p.tokens,
       NULL, 'BRL', 1, p.added_by_user_id, p.created_at
FROM avabot_agent_token_packs p
ORDER BY p.created_at, p.agent_token_pack_id;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "avabot_agent_purchases");
        }
    }
}
