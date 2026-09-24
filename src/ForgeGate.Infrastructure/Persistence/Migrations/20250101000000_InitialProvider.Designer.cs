using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using ForgeGate.Infrastructure.Persistence;

#nullable disable

namespace ForgeGate.Infrastructure.Persistence.Migrations
{
    [DbContext(typeof(ForgeGateDbContext))]
    [Migration("20250101000000_InitialProvider")]
    partial class InitialProvider
    {
        /// <inheritdoc />
        protected override void BuildTargetModel(ModelBuilder modelBuilder)
        {
            modelBuilder
                .HasAnnotation("ProductVersion", "9.0.0")
                .HasAnnotation("Relational:MaxIdentifierLength", 63);

            modelBuilder.Entity("ForgeGate.Infrastructure.Persistence.Entities.ProviderEntity", b =>
            {
                b.Property<string>("Id")
                    .HasMaxLength(256)
                    .HasColumnType("text")
                    .HasColumnName("provider_id");

                b.Property<string>("Name")
                    .IsRequired()
                    .HasMaxLength(512)
                    .HasColumnType("text")
                    .HasColumnName("name");

                b.HasKey("Id");

                b.ToTable("providers", (string)null);
            });
        }
    }
}
