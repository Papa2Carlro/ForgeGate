using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ForgeGate.Infrastructure.Persistence.Migrations
{
    public partial class AddActivityEventPersistence : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "activity_events",
                columns: table => new
                {
                    id = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    occurred_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    activity_type = table.Column<int>(type: "integer", nullable: false),
                    provider_id = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    provider_model_id = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    correlation_id = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    success = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_activity_events", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_activity_events_occurred_at",
                table: "activity_events",
                column: "occurred_at");
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(name: "activity_events");
        }
    }
}
