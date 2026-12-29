using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace VisoHelp.Api.Migrations
{
    /// <inheritdoc />
    public partial class Fase1_2MultiTenantSlaEmail : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_clients_tenant_id_public_code",
                table: "clients");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "first_response_at",
                table: "tickets",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "resolved_at",
                table: "tickets",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "sla_first_response_alert_sent_at",
                table: "tickets",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "sla_first_response_due_at",
                table: "tickets",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "sla_resolution_alert_sent_at",
                table: "tickets",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "sla_resolution_due_at",
                table: "tickets",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "tenant_id",
                table: "password_reset_tokens",
                type: "character varying(100)",
                maxLength: 100,
                nullable: false,
                defaultValue: "default");

            migrationBuilder.AddColumn<string>(
                name: "tenant_id",
                table: "device_alerts",
                type: "character varying(100)",
                maxLength: 100,
                nullable: false,
                defaultValue: "default");

            migrationBuilder.AlterColumn<string>(
                name: "public_code",
                table: "clients",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "character varying(5)",
                oldMaxLength: 5,
                oldNullable: true);

            migrationBuilder.AddColumn<string>(
                name: "role",
                table: "analysts",
                type: "character varying(30)",
                maxLength: 30,
                nullable: false,
                defaultValue: "Analista");

            migrationBuilder.AddColumn<string>(
                name: "tenant_id",
                table: "analyst_teams",
                type: "character varying(100)",
                maxLength: 100,
                nullable: false,
                defaultValue: "default");

            migrationBuilder.CreateTable(
                name: "requester_access_tokens",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    client_id = table.Column<Guid>(type: "uuid", nullable: false),
                    email = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    token_hash = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_requester_access_tokens", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "service_api_keys",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    prefix = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    key_hash = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    scopes = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    created_by_analyst_id = table.Column<Guid>(type: "uuid", nullable: true),
                    last_used_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    revoked_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_service_api_keys", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "sla_policies",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    priority = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    first_response_minutes = table.Column<int>(type: "integer", nullable: false),
                    resolution_minutes = table.Column<int>(type: "integer", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_sla_policies", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "tenants",
                columns: table => new
                {
                    id = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    status = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    plan = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    trial_ends_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    time_zone_id = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    business_start_hour = table.Column<int>(type: "integer", nullable: false),
                    business_end_hour = table.Column<int>(type: "integer", nullable: false),
                    business_days = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_tenants", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "ticket_events",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    ticket_id = table.Column<Guid>(type: "uuid", nullable: false),
                    type = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    actor_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    actor_analyst_id = table.Column<Guid>(type: "uuid", nullable: true),
                    details = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ticket_events", x => x.id);
                    table.ForeignKey(
                        name: "FK_ticket_events_tickets_ticket_id",
                        column: x => x.ticket_id,
                        principalTable: "tickets",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_clients_public_code",
                table: "clients",
                column: "public_code",
                unique: true,
                filter: "public_code IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_requester_access_tokens_client_id_email",
                table: "requester_access_tokens",
                columns: new[] { "client_id", "email" });

            migrationBuilder.CreateIndex(
                name: "IX_requester_access_tokens_token_hash",
                table: "requester_access_tokens",
                column: "token_hash");

            migrationBuilder.CreateIndex(
                name: "IX_service_api_keys_key_hash",
                table: "service_api_keys",
                column: "key_hash",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_sla_policies_tenant_id_priority",
                table: "sla_policies",
                columns: new[] { "tenant_id", "priority" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ticket_events_ticket_id_created_at",
                table: "ticket_events",
                columns: new[] { "ticket_id", "created_at" });

            // Dados legados viram o primeiro tenant real ("default"), sem perda.
            migrationBuilder.Sql(@"
                INSERT INTO tenants (id, name, status, plan, trial_ends_at, time_zone_id,
                    business_start_hour, business_end_hour, business_days, created_at, updated_at)
                VALUES ('default', 'SYSMATH', 'active', 'internal', NULL, 'America/Sao_Paulo',
                    8, 18, '1,2,3,4,5', now(), now())
                ON CONFLICT (id) DO NOTHING;

                INSERT INTO sla_policies (id, tenant_id, priority, first_response_minutes, resolution_minutes, created_at, updated_at)
                SELECT gen_random_uuid(), 'default', v.priority, v.fr, v.res, now(), now()
                FROM (VALUES ('critical', 30, 240), ('high', 60, 480), ('medium', 240, 1440), ('low', 480, 2880))
                     AS v(priority, fr, res)
                ON CONFLICT (tenant_id, priority) DO NOTHING;

                UPDATE analysts SET role = 'Admin' WHERE is_master = true;
                UPDATE analyst_teams at SET tenant_id = a.tenant_id
                    FROM analysts a WHERE a.id = at.analyst_id;
                UPDATE device_alerts da SET tenant_id = d.tenant_id
                    FROM devices d WHERE d.id = da.device_id;
                UPDATE password_reset_tokens prt SET tenant_id = a.tenant_id
                    FROM analysts a WHERE a.id = prt.analyst_id;
            ");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "requester_access_tokens");

            migrationBuilder.DropTable(
                name: "service_api_keys");

            migrationBuilder.DropTable(
                name: "sla_policies");

            migrationBuilder.DropTable(
                name: "tenants");

            migrationBuilder.DropTable(
                name: "ticket_events");

            migrationBuilder.DropIndex(
                name: "IX_clients_public_code",
                table: "clients");

            migrationBuilder.DropColumn(
                name: "first_response_at",
                table: "tickets");

            migrationBuilder.DropColumn(
                name: "resolved_at",
                table: "tickets");

            migrationBuilder.DropColumn(
                name: "sla_first_response_alert_sent_at",
                table: "tickets");

            migrationBuilder.DropColumn(
                name: "sla_first_response_due_at",
                table: "tickets");

            migrationBuilder.DropColumn(
                name: "sla_resolution_alert_sent_at",
                table: "tickets");

            migrationBuilder.DropColumn(
                name: "sla_resolution_due_at",
                table: "tickets");

            migrationBuilder.DropColumn(
                name: "tenant_id",
                table: "password_reset_tokens");

            migrationBuilder.DropColumn(
                name: "tenant_id",
                table: "device_alerts");

            migrationBuilder.DropColumn(
                name: "role",
                table: "analysts");

            migrationBuilder.DropColumn(
                name: "tenant_id",
                table: "analyst_teams");

            migrationBuilder.AlterColumn<string>(
                name: "public_code",
                table: "clients",
                type: "character varying(5)",
                maxLength: 5,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "character varying(20)",
                oldMaxLength: 20,
                oldNullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_clients_tenant_id_public_code",
                table: "clients",
                columns: new[] { "tenant_id", "public_code" },
                unique: true,
                filter: "public_code IS NOT NULL");
        }
    }
}
