using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace VisoHelp.Api.Migrations
{
    /// <inheritdoc />
    public partial class BackendContratosChamados : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<long>(
                name: "protocol_number",
                table: "tickets",
                type: "bigint",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.AddColumn<Guid>(
                name: "requester_employee_id",
                table: "tickets",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "next_ticket_protocol",
                table: "tenants",
                type: "bigint",
                nullable: false,
                defaultValue: 1L);

            migrationBuilder.AddColumn<string>(
                name: "reply_to",
                table: "email_outbox",
                type: "character varying(320)",
                maxLength: 320,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "email_inbound",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    message_id = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    ticket_id = table.Column<Guid>(type: "uuid", nullable: true),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    reason = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_email_inbound", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "ticket_email_reply_tokens",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    ticket_id = table.Column<Guid>(type: "uuid", nullable: false),
                    requester_email = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    token_hash = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    revoked_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ticket_email_reply_tokens", x => x.id);
                    table.ForeignKey(
                        name: "FK_ticket_email_reply_tokens_tickets_ticket_id",
                        column: x => x.ticket_id,
                        principalTable: "tickets",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            // Backfill: protocolo sequencial por tenant na ordem de abertura
            // (antes do índice único) e contador do tenant no próximo número.
            migrationBuilder.Sql("""
                UPDATE tickets t SET protocol_number = ranked.rn
                FROM (
                    SELECT id, ROW_NUMBER() OVER (PARTITION BY tenant_id ORDER BY created_at, id) AS rn
                    FROM tickets
                ) ranked
                WHERE t.id = ranked.id;
                UPDATE tenants tn SET next_ticket_protocol = COALESCE(
                    (SELECT MAX(protocol_number) + 1 FROM tickets WHERE tenant_id = tn.id), 1);
                """);

            migrationBuilder.CreateIndex(
                name: "IX_tickets_requester_employee_id",
                table: "tickets",
                column: "requester_employee_id");

            migrationBuilder.CreateIndex(
                name: "IX_tickets_tenant_id_protocol_number",
                table: "tickets",
                columns: new[] { "tenant_id", "protocol_number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_email_inbound_message_id",
                table: "email_inbound",
                column: "message_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ticket_email_reply_tokens_ticket_id_requester_email",
                table: "ticket_email_reply_tokens",
                columns: new[] { "ticket_id", "requester_email" });

            migrationBuilder.CreateIndex(
                name: "IX_ticket_email_reply_tokens_token_hash",
                table: "ticket_email_reply_tokens",
                column: "token_hash",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "email_inbound");

            migrationBuilder.DropTable(
                name: "ticket_email_reply_tokens");

            migrationBuilder.DropIndex(
                name: "IX_tickets_requester_employee_id",
                table: "tickets");

            migrationBuilder.DropIndex(
                name: "IX_tickets_tenant_id_protocol_number",
                table: "tickets");

            migrationBuilder.DropColumn(
                name: "protocol_number",
                table: "tickets");

            migrationBuilder.DropColumn(
                name: "requester_employee_id",
                table: "tickets");

            migrationBuilder.DropColumn(
                name: "next_ticket_protocol",
                table: "tenants");

            migrationBuilder.DropColumn(
                name: "reply_to",
                table: "email_outbox");
        }
    }
}
