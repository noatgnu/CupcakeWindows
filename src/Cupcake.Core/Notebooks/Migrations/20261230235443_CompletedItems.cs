using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Cupcake.Core.Notebooks.Migrations
{
    public partial class CompletedItems : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "CompletedItems",
                columns: table => new
                {
                    SessionClientId = table.Column<Guid>(type: "TEXT", nullable: false),
                    ItemClientId = table.Column<Guid>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CompletedItems", x => new { x.SessionClientId, x.ItemClientId });
                });
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "CompletedItems");
        }
    }
}
