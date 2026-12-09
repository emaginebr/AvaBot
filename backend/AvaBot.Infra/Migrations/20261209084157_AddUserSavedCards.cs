using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace AvaBot.Infra.Migrations
{
    /// <inheritdoc />
    public partial class AddUserSavedCards : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "paid_with_saved_card",
                table: "avabot_agent_purchases",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "saved_card_on_purchase",
                table: "avabot_agent_purchases",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateTable(
                name: "avabot_user_saved_cards",
                columns: table => new
                {
                    saved_card_id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                    user_id = table.Column<long>(type: "bigint", nullable: false),
                    asaas_customer_id = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    token_encrypted = table.Column<string>(type: "character varying(600)", maxLength: 600, nullable: false),
                    brand = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    last4 = table.Column<string>(type: "character varying(4)", maxLength: 4, nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    updated_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("avabot_user_saved_cards_pkey", x => x.saved_card_id);
                    table.ForeignKey(
                        name: "fk_user_saved_card",
                        column: x => x.user_id,
                        principalTable: "avabot_users",
                        principalColumn: "user_id");
                });

            migrationBuilder.CreateIndex(
                name: "ux_user_saved_cards_user",
                table: "avabot_user_saved_cards",
                column: "user_id",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "avabot_user_saved_cards");

            migrationBuilder.DropColumn(
                name: "paid_with_saved_card",
                table: "avabot_agent_purchases");

            migrationBuilder.DropColumn(
                name: "saved_card_on_purchase",
                table: "avabot_agent_purchases");
        }
    }
}
