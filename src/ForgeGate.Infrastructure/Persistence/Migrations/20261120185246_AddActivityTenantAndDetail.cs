using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable
#pragma warning disable IDE0161 // Convert to file-scoped namespace

namespace ForgeGate.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddActivityTenantAndDetail : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "detail",
                table: "activity_events",
                type: "text",
                maxLength: 512,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "tenant_id",
                table: "activity_events",
                type: "text",
                maxLength: 256,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_activity_events_tenant_id_occurred_at",
                table: "activity_events",
                columns: new[] { "tenant_id", "occurred_at" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_activity_events_tenant_id_occurred_at",
                table: "activity_events");

            migrationBuilder.DropColumn(
                name: "detail",
                table: "activity_events");

            migrationBuilder.DropColumn(
                name: "tenant_id",
                table: "activity_events");
        }
    }
}
