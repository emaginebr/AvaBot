using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AvaBot.Infra.Migrations
{
    /// <inheritdoc />
    public partial class PlanChangeProration : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "apply_at",
                table: "avabot_agent_purchases",
                type: "timestamp without time zone",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "list_amount",
                table: "avabot_agent_purchases",
                type: "numeric(12,2)",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "proration_credit",
                table: "avabot_agent_purchases",
                type: "numeric(12,2)",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "ix_agent_purchases_apply_at",
                table: "avabot_agent_purchases",
                column: "apply_at",
                filter: "applied_at IS NULL AND apply_at IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_agent_purchases_apply_at",
                table: "avabot_agent_purchases");

            migrationBuilder.DropColumn(
                name: "apply_at",
                table: "avabot_agent_purchases");

            migrationBuilder.DropColumn(
                name: "list_amount",
                table: "avabot_agent_purchases");

            migrationBuilder.DropColumn(
                name: "proration_credit",
                table: "avabot_agent_purchases");
        }
    }
}
