using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable
#pragma warning disable IDE0161 // Convert to file-scoped namespace

namespace ForgeGate.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddTenantPolicies : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "tenant_policies",
                columns: table => new
                {
                    tenant_id = table.Column<string>(type: "text", maxLength: 256, nullable: false),
                    allowed_models = table.Column<string[]>(type: "text[]", nullable: true),
                    max_concurrent_requests = table.Column<int>(type: "integer", nullable: true),
                    requests_per_minute = table.Column<int>(type: "integer", nullable: true),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_tenant_policies", x => x.tenant_id);
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "tenant_policies");
        }
    }
}
