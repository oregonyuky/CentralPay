using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CentralPay.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Phase3InvoiceProviders : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ux_integrations_owner_type",
                table: "integrations");

            migrationBuilder.AddColumn<string>(
                name: "provider_key",
                table: "integrations",
                type: "character varying(60)",
                maxLength: 60,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "ux_integrations_owner_type",
                table: "integrations",
                columns: new[] { "owner_user_id", "type", "provider_key" },
                unique: true)
                .Annotation("Npgsql:NullsDistinct", false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ux_integrations_owner_type",
                table: "integrations");

            migrationBuilder.DropColumn(
                name: "provider_key",
                table: "integrations");

            migrationBuilder.CreateIndex(
                name: "ux_integrations_owner_type",
                table: "integrations",
                columns: new[] { "owner_user_id", "type" },
                unique: true);
        }
    }
}
