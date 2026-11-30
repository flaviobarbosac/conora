using System;
using Conora.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Conora.Infrastructure.Persistence.Migrations
{
    [DbContext(typeof(AppDbContext))]
    [Migration("20261130124500_LifeProjectPatrimonyLink")]
    public partial class LifeProjectPatrimonyLink : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "LifeProjectId",
                table: "patrimony_items",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_patrimony_items_Usuario_LifeProject",
                table: "patrimony_items",
                columns: new[] { "UsuarioId", "LifeProjectId" },
                unique: true,
                filter: "\"DeletedAt\" IS NULL AND \"LifeProjectId\" IS NOT NULL");
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_patrimony_items_Usuario_LifeProject",
                table: "patrimony_items");

            migrationBuilder.DropColumn(
                name: "LifeProjectId",
                table: "patrimony_items");
        }
    }
}
