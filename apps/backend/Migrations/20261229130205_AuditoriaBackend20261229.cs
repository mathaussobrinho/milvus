using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace VisoHelp.Api.Migrations
{
    /// <inheritdoc />
    public partial class AuditoriaBackend20261229 : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_devices_agent_key",
                table: "devices");

            // AgentKey em claro -> hash SHA-256 (hex). O agente continua com a
            // chave local; o backend passa a conferir pelo hash. Irreversível:
            // o Down não recupera a chave em claro (rotacionar pelo painel).
            migrationBuilder.AddColumn<string>(
                name: "agent_key_hash",
                table: "devices",
                type: "character varying(64)",
                maxLength: 64,
                nullable: false,
                defaultValue: "");

            migrationBuilder.Sql(
                "UPDATE devices SET agent_key_hash = encode(sha256(convert_to(agent_key, 'UTF8')), 'hex')");

            migrationBuilder.DropColumn(
                name: "agent_key",
                table: "devices");

            migrationBuilder.AddColumn<uint>(
                name: "xmin",
                table: "tickets",
                type: "xid",
                rowVersion: true,
                nullable: false,
                defaultValue: 0u);

            migrationBuilder.AddColumn<string>(
                name: "actor_type",
                table: "ticket_events",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "analyst");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "email_verified_at",
                table: "tenants",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "terms_accepted_at",
                table: "tenants",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "terms_accepted_ip",
                table: "tenants",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "expires_at",
                table: "service_api_keys",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "updated_at",
                table: "devices",
                type: "timestamp with time zone",
                nullable: false,
                defaultValue: new DateTimeOffset(new DateTime(1, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)));

            migrationBuilder.Sql("UPDATE devices SET updated_at = last_seen_at");

            migrationBuilder.AddColumn<uint>(
                name: "xmin",
                table: "devices",
                type: "xid",
                rowVersion: true,
                nullable: false,
                defaultValue: 0u);

            migrationBuilder.AddColumn<uint>(
                name: "xmin",
                table: "clients",
                type: "xid",
                rowVersion: true,
                nullable: false,
                defaultValue: 0u);

            migrationBuilder.AddColumn<int>(
                name: "failed_login_count",
                table: "analysts",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "locked_until",
                table: "analysts",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "token_version",
                table: "analysts",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<uint>(
                name: "xmin",
                table: "analysts",
                type: "xid",
                rowVersion: true,
                nullable: false,
                defaultValue: 0u);

            migrationBuilder.CreateTable(
                name: "admin_audit_logs",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    actor_type = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: true),
                    actor_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    action = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    target_type = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    target_id = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    details = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    ip_address = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_admin_audit_logs", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "email_outbox",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    to_email = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    subject = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    body = table.Column<string>(type: "character varying(10000)", maxLength: 10000, nullable: false),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    attempts = table.Column<int>(type: "integer", nullable: false),
                    next_attempt_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    sent_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    last_error = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    dedupe_key = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_email_outbox", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "email_verification_tokens",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    analyst_id = table.Column<Guid>(type: "uuid", nullable: false),
                    token_hash = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_email_verification_tokens", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "idempotency_records",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    scope = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    key = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    request_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    resource_id = table.Column<Guid>(type: "uuid", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_idempotency_records", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_tickets_tenant_id_status",
                table: "tickets",
                columns: new[] { "tenant_id", "status" });

            migrationBuilder.CreateIndex(
                name: "IX_tickets_tenant_id_updated_at",
                table: "tickets",
                columns: new[] { "tenant_id", "updated_at" });

            migrationBuilder.CreateIndex(
                name: "IX_devices_agent_key_hash",
                table: "devices",
                column: "agent_key_hash",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_devices_tenant_id",
                table: "devices",
                column: "tenant_id");

            migrationBuilder.CreateIndex(
                name: "IX_client_employees_client_id_email",
                table: "client_employees",
                columns: new[] { "client_id", "email" });

            migrationBuilder.CreateIndex(
                name: "IX_admin_audit_logs_tenant_id_created_at",
                table: "admin_audit_logs",
                columns: new[] { "tenant_id", "created_at" });

            migrationBuilder.CreateIndex(
                name: "IX_email_outbox_dedupe_key",
                table: "email_outbox",
                column: "dedupe_key",
                unique: true,
                filter: "dedupe_key IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_email_outbox_status_next_attempt_at",
                table: "email_outbox",
                columns: new[] { "status", "next_attempt_at" });

            migrationBuilder.CreateIndex(
                name: "IX_email_verification_tokens_token_hash",
                table: "email_verification_tokens",
                column: "token_hash");

            migrationBuilder.CreateIndex(
                name: "IX_idempotency_records_scope_key",
                table: "idempotency_records",
                columns: new[] { "scope", "key" },
                unique: true);

            // Unicidade case-insensitive de e-mail do analista por tenant.
            // Se existirem duplicados só mudando a caixa, a migration falha
            // de propósito: limpar antes de aplicar.
            migrationBuilder.Sql(
                "CREATE UNIQUE INDEX IF NOT EXISTS ux_analysts_tenant_lower_email ON analysts (tenant_id, lower(email))");

            // Um único funcionário principal por cliente (dedupe mantém o mais antigo).
            migrationBuilder.Sql(@"
                UPDATE client_employees e SET is_primary = false
                WHERE e.is_primary AND EXISTS (
                    SELECT 1 FROM client_employees o
                    WHERE o.client_id = e.client_id AND o.is_primary
                      AND (o.created_at < e.created_at OR (o.created_at = e.created_at AND o.id < e.id)))");
            migrationBuilder.Sql(
                "CREATE UNIQUE INDEX IF NOT EXISTS ux_client_employees_one_primary ON client_employees (client_id) WHERE is_primary");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "admin_audit_logs");

            migrationBuilder.DropTable(
                name: "email_outbox");

            migrationBuilder.DropTable(
                name: "email_verification_tokens");

            migrationBuilder.DropTable(
                name: "idempotency_records");

            migrationBuilder.DropIndex(
                name: "IX_tickets_tenant_id_status",
                table: "tickets");

            migrationBuilder.DropIndex(
                name: "IX_tickets_tenant_id_updated_at",
                table: "tickets");

            migrationBuilder.DropIndex(
                name: "IX_devices_agent_key_hash",
                table: "devices");

            migrationBuilder.DropIndex(
                name: "IX_devices_tenant_id",
                table: "devices");

            migrationBuilder.DropIndex(
                name: "IX_client_employees_client_id_email",
                table: "client_employees");

            migrationBuilder.DropColumn(
                name: "xmin",
                table: "tickets");

            migrationBuilder.DropColumn(
                name: "actor_type",
                table: "ticket_events");

            migrationBuilder.DropColumn(
                name: "email_verified_at",
                table: "tenants");

            migrationBuilder.DropColumn(
                name: "terms_accepted_at",
                table: "tenants");

            migrationBuilder.DropColumn(
                name: "terms_accepted_ip",
                table: "tenants");

            migrationBuilder.DropColumn(
                name: "expires_at",
                table: "service_api_keys");

            migrationBuilder.DropColumn(
                name: "agent_key_hash",
                table: "devices");

            migrationBuilder.DropColumn(
                name: "updated_at",
                table: "devices");

            migrationBuilder.DropColumn(
                name: "xmin",
                table: "devices");

            migrationBuilder.DropColumn(
                name: "xmin",
                table: "clients");

            migrationBuilder.DropColumn(
                name: "failed_login_count",
                table: "analysts");

            migrationBuilder.DropColumn(
                name: "locked_until",
                table: "analysts");

            migrationBuilder.DropColumn(
                name: "token_version",
                table: "analysts");

            migrationBuilder.DropColumn(
                name: "xmin",
                table: "analysts");

            migrationBuilder.AddColumn<string>(
                name: "agent_key",
                table: "devices",
                type: "character varying(80)",
                maxLength: 80,
                nullable: false,
                defaultValue: "");

            migrationBuilder.CreateIndex(
                name: "IX_devices_agent_key",
                table: "devices",
                column: "agent_key",
                unique: true);
        }
    }
}
