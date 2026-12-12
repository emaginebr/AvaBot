using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AvaBot.Infra.Migrations
{
    /// <inheritdoc />
    public partial class AddAgentWidgetAppearance : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "widget_allow_close",
                table: "avabot_agents",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<short>(
                name: "widget_avatar_style",
                table: "avabot_agents",
                type: "smallint",
                nullable: false,
                defaultValue: (short)1);

            migrationBuilder.AddColumn<string>(
                name: "widget_color",
                table: "avabot_agents",
                type: "character varying(7)",
                maxLength: 7,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "widget_greeting",
                table: "avabot_agents",
                type: "character varying(120)",
                maxLength: 120,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "widget_allow_close",
                table: "avabot_agents");

            migrationBuilder.DropColumn(
                name: "widget_avatar_style",
                table: "avabot_agents");

            migrationBuilder.DropColumn(
                name: "widget_color",
                table: "avabot_agents");

            migrationBuilder.DropColumn(
                name: "widget_greeting",
                table: "avabot_agents");
        }
    }
}
