using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CentralPay.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Phase2IntegrationSyncStats : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "last_sync_imported",
                table: "integrations",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "last_sync_messages",
                table: "integrations",
                type: "integer",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "last_sync_imported",
                table: "integrations");

            migrationBuilder.DropColumn(
                name: "last_sync_messages",
                table: "integrations");
        }
    }
}
