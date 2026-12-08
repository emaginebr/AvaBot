using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace AvaBot.Infra.Migrations
{
    /// <inheritdoc />
    public partial class AddAsaasPayments : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "asaas_customer_id",
                table: "avabot_users",
                type: "character varying(40)",
                maxLength: 40,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "cpf_cnpj",
                table: "avabot_users",
                type: "character varying(14)",
                maxLength: 14,
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "agent_subscription_id",
                table: "avabot_agent_purchases",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "applied_at",
                table: "avabot_agent_purchases",
                type: "timestamp without time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "asaas_payment_id",
                table: "avabot_agent_purchases",
                type: "character varying(40)",
                maxLength: 40,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "card_brand",
                table: "avabot_agent_purchases",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "card_last4",
                table: "avabot_agent_purchases",
                type: "character varying(4)",
                maxLength: 4,
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "due_date",
                table: "avabot_agent_purchases",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "paid_at",
                table: "avabot_agent_purchases",
                type: "timestamp without time zone",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "payment_method",
                table: "avabot_agent_purchases",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "status_checked_at",
                table: "avabot_agent_purchases",
                type: "timestamp without time zone",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "avabot_agent_subscriptions",
                columns: table => new
                {
                    agent_subscription_id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                    agent_id = table.Column<long>(type: "bigint", nullable: false),
                    asaas_subscription_id = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    plan_key = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    billing_cycle = table.Column<int>(type: "integer", nullable: false),
                    value = table.Column<decimal>(type: "numeric(12,2)", nullable: false),
                    payment_method = table.Column<int>(type: "integer", nullable: false),
                    status = table.Column<int>(type: "integer", nullable: false, defaultValue: 1),
                    scheduled_plan_key = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    scheduled_billing_cycle = table.Column<int>(type: "integer", nullable: true),
                    card_brand = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    card_last4 = table.Column<string>(type: "character varying(4)", maxLength: 4, nullable: true),
                    next_due_date = table.Column<DateOnly>(type: "date", nullable: true),
                    overdue_since = table.Column<DateOnly>(type: "date", nullable: true),
                    overdue_notices = table.Column<int>(type: "integer", nullable: false, defaultValue: 0),
                    ends_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    canceled_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    created_by_user_id = table.Column<long>(type: "bigint", nullable: true),
                    created_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    updated_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("avabot_agent_subscriptions_pkey", x => x.agent_subscription_id);
                    table.ForeignKey(
                        name: "fk_agent_subscription_agent",
                        column: x => x.agent_id,
                        principalTable: "avabot_agents",
                        principalColumn: "agent_id");
                    table.ForeignKey(
                        name: "fk_agent_subscription_user",
                        column: x => x.created_by_user_id,
                        principalTable: "avabot_users",
                        principalColumn: "user_id");
                });

            migrationBuilder.CreateTable(
                name: "avabot_payment_events",
                columns: table => new
                {
                    payment_event_id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                    asaas_event_id = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    @event = table.Column<string>(name: "event", type: "character varying(60)", maxLength: 60, nullable: false),
                    asaas_payment_id = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    outcome = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    received_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("avabot_payment_events_pkey", x => x.payment_event_id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_agent_purchases_subscription",
                table: "avabot_agent_purchases",
                column: "agent_subscription_id");

            migrationBuilder.CreateIndex(
                name: "ux_agent_purchases_asaas_payment",
                table: "avabot_agent_purchases",
                column: "asaas_payment_id",
                unique: true,
                filter: "asaas_payment_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_agent_subscriptions_agent",
                table: "avabot_agent_subscriptions",
                columns: new[] { "agent_id", "status" });

            migrationBuilder.CreateIndex(
                name: "ix_agent_subscriptions_created_by",
                table: "avabot_agent_subscriptions",
                column: "created_by_user_id");

            migrationBuilder.CreateIndex(
                name: "ux_agent_subscriptions_agent_active",
                table: "avabot_agent_subscriptions",
                column: "agent_id",
                unique: true,
                filter: "status IN (2,3)");

            migrationBuilder.CreateIndex(
                name: "ux_agent_subscriptions_asaas",
                table: "avabot_agent_subscriptions",
                column: "asaas_subscription_id",
                unique: true,
                filter: "asaas_subscription_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ux_payment_events_event",
                table: "avabot_payment_events",
                column: "asaas_event_id",
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "fk_agent_purchase_subscription",
                table: "avabot_agent_purchases",
                column: "agent_subscription_id",
                principalTable: "avabot_agent_subscriptions",
                principalColumn: "agent_subscription_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_agent_purchase_subscription",
                table: "avabot_agent_purchases");

            migrationBuilder.DropTable(
                name: "avabot_agent_subscriptions");

            migrationBuilder.DropTable(
                name: "avabot_payment_events");

            migrationBuilder.DropIndex(
                name: "ix_agent_purchases_subscription",
                table: "avabot_agent_purchases");

            migrationBuilder.DropIndex(
                name: "ux_agent_purchases_asaas_payment",
                table: "avabot_agent_purchases");

            migrationBuilder.DropColumn(
                name: "asaas_customer_id",
                table: "avabot_users");

            migrationBuilder.DropColumn(
                name: "cpf_cnpj",
                table: "avabot_users");

            migrationBuilder.DropColumn(
                name: "agent_subscription_id",
                table: "avabot_agent_purchases");

            migrationBuilder.DropColumn(
                name: "applied_at",
                table: "avabot_agent_purchases");

            migrationBuilder.DropColumn(
                name: "asaas_payment_id",
                table: "avabot_agent_purchases");

            migrationBuilder.DropColumn(
                name: "card_brand",
                table: "avabot_agent_purchases");

            migrationBuilder.DropColumn(
                name: "card_last4",
                table: "avabot_agent_purchases");

            migrationBuilder.DropColumn(
                name: "due_date",
                table: "avabot_agent_purchases");

            migrationBuilder.DropColumn(
                name: "paid_at",
                table: "avabot_agent_purchases");

            migrationBuilder.DropColumn(
                name: "payment_method",
                table: "avabot_agent_purchases");

            migrationBuilder.DropColumn(
                name: "status_checked_at",
                table: "avabot_agent_purchases");
        }
    }
}
