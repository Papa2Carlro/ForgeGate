using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ForgeGate.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddLogicalModelsAndProviderModels : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "logical_models",
                columns: table => new
                {
                    logical_model_id = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    canonical_name = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_logical_models", x => x.logical_model_id);
                });

            migrationBuilder.CreateTable(
                name: "provider_models",
                columns: table => new
                {
                    provider_model_id = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    provider_id = table.Column<string>(type: "text", maxLength: 256, nullable: false),
                    provider_native_model_id = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: false),
                    logical_model_id = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_provider_models", x => x.provider_model_id);
                    table.ForeignKey(
                        name: "FK_provider_models_logical_models_logical_model_id",
                        column: x => x.logical_model_id,
                        principalTable: "logical_models",
                        principalColumn: "logical_model_id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_provider_models_providers_provider_id",
                        column: x => x.provider_id,
                        principalTable: "providers",
                        principalColumn: "provider_id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_provider_models_logical_model_id",
                table: "provider_models",
                column: "logical_model_id");

            migrationBuilder.CreateIndex(
                name: "IX_provider_models_provider_id_provider_native_model_id",
                table: "provider_models",
                columns: new[] { "provider_id", "provider_native_model_id" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "provider_models");

            migrationBuilder.DropTable(
                name: "logical_models");
        }
    }
}
