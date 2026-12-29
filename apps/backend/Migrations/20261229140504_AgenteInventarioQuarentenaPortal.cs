using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace VisoHelp.Api.Migrations
{
    /// <inheritdoc />
    public partial class AgenteInventarioQuarentenaPortal : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "adoption_status",
                table: "devices",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "active");

            migrationBuilder.AddColumn<string>(
                name: "disk_summary",
                table: "devices",
                type: "character varying(300)",
                maxLength: 300,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "free_disk_gb",
                table: "devices",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "possible_duplicate_of_device_id",
                table: "devices",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "device_portal_tokens",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    device_id = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    token_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    used_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_device_portal_tokens", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_device_portal_tokens_device_id",
                table: "device_portal_tokens",
                column: "device_id");

            migrationBuilder.CreateIndex(
                name: "IX_device_portal_tokens_token_hash",
                table: "device_portal_tokens",
                column: "token_hash");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "device_portal_tokens");

            migrationBuilder.DropColumn(
                name: "adoption_status",
                table: "devices");

            migrationBuilder.DropColumn(
                name: "disk_summary",
                table: "devices");

            migrationBuilder.DropColumn(
                name: "free_disk_gb",
                table: "devices");

            migrationBuilder.DropColumn(
                name: "possible_duplicate_of_device_id",
                table: "devices");
        }
    }
}
