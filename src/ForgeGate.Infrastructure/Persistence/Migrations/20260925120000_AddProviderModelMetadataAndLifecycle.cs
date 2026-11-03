using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ForgeGate.Infrastructure.Persistence.Migrations;

public partial class AddProviderModelMetadataAndLifecycle : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "display_name",
                table: "provider_models",
                type: "character varying(512)",
                maxLength: 512,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "access_tier",
                table: "provider_models",
                type: "text",
                maxLength: 256,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<int>(
                name: "capabilities",
                table: "provider_models",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "lifecycle_status",
                table: "provider_models",
                type: "integer",
                nullable: false,
                defaultValue: 0);
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "display_name",
                table: "provider_models");

            migrationBuilder.DropColumn(
                name: "access_tier",
                table: "provider_models");

            migrationBuilder.DropColumn(
                name: "capabilities",
                table: "provider_models");

            migrationBuilder.DropColumn(
                name: "lifecycle_status",
                table: "provider_models");
        }
    }
