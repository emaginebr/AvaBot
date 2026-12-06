using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace AvaBot.Infra.Migrations
{
    /// <inheritdoc />
    public partial class AddAgentMembersAndInvites : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "avabot_agent_invites",
                columns: table => new
                {
                    agent_invite_id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                    agent_id = table.Column<long>(type: "bigint", nullable: false),
                    email = table.Column<string>(type: "character varying(260)", maxLength: 260, nullable: false),
                    invited_by_user_id = table.Column<long>(type: "bigint", nullable: false),
                    token_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    token_encrypted = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: true),
                    status = table.Column<int>(type: "integer", nullable: false, defaultValue: 1),
                    expires_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    accepted_by_user_id = table.Column<long>(type: "bigint", nullable: true),
                    accepted_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    created_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    updated_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("avabot_agent_invites_pkey", x => x.agent_invite_id);
                    table.ForeignKey(
                        name: "avabot_fk_accepters_agent_invites",
                        column: x => x.accepted_by_user_id,
                        principalTable: "avabot_users",
                        principalColumn: "user_id");
                    table.ForeignKey(
                        name: "avabot_fk_agents_agent_invites",
                        column: x => x.agent_id,
                        principalTable: "avabot_agents",
                        principalColumn: "agent_id");
                    table.ForeignKey(
                        name: "avabot_fk_inviters_agent_invites",
                        column: x => x.invited_by_user_id,
                        principalTable: "avabot_users",
                        principalColumn: "user_id");
                });

            migrationBuilder.CreateTable(
                name: "avabot_agent_members",
                columns: table => new
                {
                    agent_id = table.Column<long>(type: "bigint", nullable: false),
                    user_id = table.Column<long>(type: "bigint", nullable: false),
                    invited_by_user_id = table.Column<long>(type: "bigint", nullable: true),
                    created_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("avabot_agent_members_pkey", x => new { x.agent_id, x.user_id });
                    table.ForeignKey(
                        name: "avabot_fk_agents_agent_members",
                        column: x => x.agent_id,
                        principalTable: "avabot_agents",
                        principalColumn: "agent_id");
                    table.ForeignKey(
                        name: "avabot_fk_inviters_agent_members",
                        column: x => x.invited_by_user_id,
                        principalTable: "avabot_users",
                        principalColumn: "user_id");
                    table.ForeignKey(
                        name: "avabot_fk_users_agent_members",
                        column: x => x.user_id,
                        principalTable: "avabot_users",
                        principalColumn: "user_id");
                });

            migrationBuilder.CreateIndex(
                name: "avabot_agent_invites_token_hash_key",
                table: "avabot_agent_invites",
                column: "token_hash",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_avabot_agent_invites_accepted_by_user_id",
                table: "avabot_agent_invites",
                column: "accepted_by_user_id");

            migrationBuilder.CreateIndex(
                name: "IX_avabot_agent_invites_invited_by_user_id",
                table: "avabot_agent_invites",
                column: "invited_by_user_id");

            migrationBuilder.CreateIndex(
                name: "ix_avabot_agent_invites_pending_email",
                table: "avabot_agent_invites",
                columns: new[] { "agent_id", "email" },
                unique: true,
                filter: "status = 1");

            migrationBuilder.CreateIndex(
                name: "IX_avabot_agent_members_invited_by_user_id",
                table: "avabot_agent_members",
                column: "invited_by_user_id");

            migrationBuilder.CreateIndex(
                name: "ix_avabot_agent_members_user_id",
                table: "avabot_agent_members",
                column: "user_id");

            // Carga inicial (feature 023): o dono atual de cada agente vira o unico membro,
            // sem mudar quem acessa o que.
            migrationBuilder.Sql(@"
                INSERT INTO avabot_agent_members (agent_id, user_id, created_at)
                SELECT agent_id, owner_user_id, (now() at time zone 'utc')
                FROM avabot_agents
                WHERE owner_user_id IS NOT NULL;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "avabot_agent_invites");

            migrationBuilder.DropTable(
                name: "avabot_agent_members");
        }
    }
}
