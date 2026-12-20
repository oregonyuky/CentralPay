using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CentralPay.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Phase2Integrations : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "external_received_at",
                table: "imports",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "external_sender",
                table: "imports",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "integration_id",
                table: "imports",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "integrations",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    type = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    status = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    account_reference = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    encrypted_tokens = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                    scopes = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    consent_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    disconnected_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    last_sync_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    synced_through = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    last_error_code = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    sync_enabled = table.Column<bool>(type: "boolean", nullable: false),
                    initial_days = table.Column<int>(type: "integer", nullable: false),
                    pending_state_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    pending_verifier = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    pending_expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    owner_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_integrations", x => x.id);
                    table.UniqueConstraint("ak_integrations_id_owner_user_id", x => new { x.id, x.owner_user_id });
                    table.ForeignKey(
                        name: "fk_integrations_asp_net_users_owner_user_id",
                        column: x => x.owner_user_id,
                        principalTable: "asp_net_users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "integration_rules",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    integration_id = table.Column<Guid>(type: "uuid", nullable: false),
                    sender_pattern = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    subject_terms = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    supplier_id = table.Column<Guid>(type: "uuid", nullable: false),
                    active = table.Column<bool>(type: "boolean", nullable: false),
                    owner_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_integration_rules", x => x.id);
                    table.UniqueConstraint("ak_integration_rules_id_owner_user_id", x => new { x.id, x.owner_user_id });
                    table.ForeignKey(
                        name: "fk_integration_rules_asp_net_users_owner_user_id",
                        column: x => x.owner_user_id,
                        principalTable: "asp_net_users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_integration_rules_integration_same_owner",
                        columns: x => new { x.integration_id, x.owner_user_id },
                        principalTable: "integrations",
                        principalColumns: new[] { "id", "owner_user_id" },
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_integration_rules_supplier_same_owner",
                        columns: x => new { x.supplier_id, x.owner_user_id },
                        principalTable: "suppliers",
                        principalColumns: new[] { "id", "owner_user_id" });
                });

            migrationBuilder.CreateIndex(
                name: "ix_imports_integration_id_owner_user_id",
                table: "imports",
                columns: new[] { "integration_id", "owner_user_id" });

            migrationBuilder.CreateIndex(
                name: "ix_integration_rules_integration_id_owner_user_id",
                table: "integration_rules",
                columns: new[] { "integration_id", "owner_user_id" });

            migrationBuilder.CreateIndex(
                name: "ix_integration_rules_owner_user_id",
                table: "integration_rules",
                column: "owner_user_id");

            migrationBuilder.CreateIndex(
                name: "ix_integration_rules_supplier_id_owner_user_id",
                table: "integration_rules",
                columns: new[] { "supplier_id", "owner_user_id" });

            migrationBuilder.CreateIndex(
                name: "ux_integration_rules_sender",
                table: "integration_rules",
                columns: new[] { "integration_id", "sender_pattern", "subject_terms" },
                unique: true)
                .Annotation("Npgsql:NullsDistinct", false);

            migrationBuilder.CreateIndex(
                name: "ix_integrations_owner_user_id",
                table: "integrations",
                column: "owner_user_id");

            migrationBuilder.CreateIndex(
                name: "ix_integrations_pending_state_hash",
                table: "integrations",
                column: "pending_state_hash",
                unique: true,
                filter: "pending_state_hash IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ux_integrations_owner_type",
                table: "integrations",
                columns: new[] { "owner_user_id", "type" },
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "fk_imports_integration_same_owner",
                table: "imports",
                columns: new[] { "integration_id", "owner_user_id" },
                principalTable: "integrations",
                principalColumns: new[] { "id", "owner_user_id" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_imports_integration_same_owner",
                table: "imports");

            migrationBuilder.DropTable(
                name: "integration_rules");

            migrationBuilder.DropTable(
                name: "integrations");

            migrationBuilder.DropIndex(
                name: "ix_imports_integration_id_owner_user_id",
                table: "imports");

            migrationBuilder.DropColumn(
                name: "external_received_at",
                table: "imports");

            migrationBuilder.DropColumn(
                name: "external_sender",
                table: "imports");

            migrationBuilder.DropColumn(
                name: "integration_id",
                table: "imports");
        }
    }
}
