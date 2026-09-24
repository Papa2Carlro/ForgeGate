using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ForgeGate.Infrastructure.Persistence.Migrations;

/// <inheritdoc />
public partial class InitialProvider : Migration
{
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "providers",
                columns: table => new
                {
                    provider_id = table.Column<string>(type: "text", maxLength: 256, nullable: false),
                    name = table.Column<string>(type: "text", maxLength: 512, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_providers", x => x.provider_id);
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "providers");
        }
    }
