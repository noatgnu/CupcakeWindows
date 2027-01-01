using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Cupcake.Core.Notebooks.Migrations
{
    public partial class ColumnSchemas : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<long>(
                name: "TemplateServerId",
                table: "MetadataColumns",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "ColumnTemplateSchemas",
                columns: table => new
                {
                    TemplateServerId = table.Column<long>(type: "INTEGER", nullable: false),
                    SchemaName = table.Column<string>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ColumnTemplateSchemas", x => x.TemplateServerId);
                });
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ColumnTemplateSchemas");

            migrationBuilder.DropColumn(
                name: "TemplateServerId",
                table: "MetadataColumns");
        }
    }
}
