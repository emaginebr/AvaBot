using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AvaBot.Infra.Migrations
{
    /// <summary>
    /// Feature 038 (data-model): nomes neutros nas colunas e indices de pagamento. So renomeia: nenhum dado e copiado
    /// e os indices unicos nao sao recriados. O PostgreSQL atualiza o filtro dos indices parciais no RENAME COLUMN,
    /// entao o DropIndex/CreateIndex que o EF gera pela mudanca do filtro foi trocado por RenameIndex (research R3).
    /// </summary>
    public partial class NeutralPaymentGatewayNames : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.RenameColumn(
                name: "asaas_customer_id",
                table: "avabot_users",
                newName: "gateway_customer_id");

            migrationBuilder.RenameColumn(
                name: "asaas_customer_id",
                table: "avabot_user_saved_cards",
                newName: "gateway_customer_id");

            migrationBuilder.RenameColumn(
                name: "asaas_payment_id",
                table: "avabot_agent_purchases",
                newName: "gateway_payment_id");

            migrationBuilder.RenameColumn(
                name: "asaas_subscription_id",
                table: "avabot_agent_subscriptions",
                newName: "gateway_subscription_id");

            migrationBuilder.RenameColumn(
                name: "asaas_event_id",
                table: "avabot_payment_events",
                newName: "gateway_event_id");

            migrationBuilder.RenameColumn(
                name: "asaas_payment_id",
                table: "avabot_payment_events",
                newName: "gateway_payment_id");

            migrationBuilder.RenameIndex(
                name: "ux_agent_purchases_asaas_payment",
                table: "avabot_agent_purchases",
                newName: "ux_agent_purchases_gateway_payment");

            migrationBuilder.RenameIndex(
                name: "ux_agent_subscriptions_asaas",
                table: "avabot_agent_subscriptions",
                newName: "ux_agent_subscriptions_gateway");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.RenameIndex(
                name: "ux_agent_subscriptions_gateway",
                table: "avabot_agent_subscriptions",
                newName: "ux_agent_subscriptions_asaas");

            migrationBuilder.RenameIndex(
                name: "ux_agent_purchases_gateway_payment",
                table: "avabot_agent_purchases",
                newName: "ux_agent_purchases_asaas_payment");

            migrationBuilder.RenameColumn(
                name: "gateway_payment_id",
                table: "avabot_payment_events",
                newName: "asaas_payment_id");

            migrationBuilder.RenameColumn(
                name: "gateway_event_id",
                table: "avabot_payment_events",
                newName: "asaas_event_id");

            migrationBuilder.RenameColumn(
                name: "gateway_subscription_id",
                table: "avabot_agent_subscriptions",
                newName: "asaas_subscription_id");

            migrationBuilder.RenameColumn(
                name: "gateway_payment_id",
                table: "avabot_agent_purchases",
                newName: "asaas_payment_id");

            migrationBuilder.RenameColumn(
                name: "gateway_customer_id",
                table: "avabot_user_saved_cards",
                newName: "asaas_customer_id");

            migrationBuilder.RenameColumn(
                name: "gateway_customer_id",
                table: "avabot_users",
                newName: "asaas_customer_id");
        }
    }
}
