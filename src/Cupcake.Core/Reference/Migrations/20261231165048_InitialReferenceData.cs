using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Cupcake.Core.Reference.Migrations
{
    public partial class InitialReferenceData : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "ColumnTemplates",
                columns: table => new
                {
                    Id = table.Column<long>(type: "INTEGER", nullable: false),
                    Name = table.Column<string>(type: "TEXT", nullable: false),
                    ColumnName = table.Column<string>(type: "TEXT", nullable: false, collation: "NOCASE"),
                    ColumnType = table.Column<string>(type: "TEXT", nullable: false),
                    DefaultValue = table.Column<string>(type: "TEXT", nullable: true),
                    OntologyType = table.Column<string>(type: "TEXT", nullable: true),
                    OntologyOptions = table.Column<string>(type: "TEXT", nullable: true),
                    OntologyFilters = table.Column<string>(type: "TEXT", nullable: true),
                    InputType = table.Column<string>(type: "TEXT", nullable: true),
                    Units = table.Column<string>(type: "TEXT", nullable: true),
                    PossibleDefaultValues = table.Column<string>(type: "TEXT", nullable: true),
                    SourceSchema = table.Column<string>(type: "TEXT", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ColumnTemplates", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Imports",
                columns: table => new
                {
                    Database = table.Column<string>(type: "TEXT", nullable: false),
                    ImportedAt = table.Column<long>(type: "INTEGER", nullable: false),
                    RowCount = table.Column<int>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Imports", x => x.Database);
                });

            migrationBuilder.CreateTable(
                name: "Schemas",
                columns: table => new
                {
                    Name = table.Column<string>(type: "TEXT", nullable: false),
                    DisplayName = table.Column<string>(type: "TEXT", nullable: true),
                    Description = table.Column<string>(type: "TEXT", nullable: true),
                    Version = table.Column<string>(type: "TEXT", nullable: true),
                    ExtendsSchema = table.Column<string>(type: "TEXT", nullable: true),
                    UsableAlone = table.Column<bool>(type: "INTEGER", nullable: false),
                    Layer = table.Column<string>(type: "TEXT", nullable: true),
                    ColumnsJson = table.Column<string>(type: "TEXT", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Schemas", x => x.Name);
                });

            migrationBuilder.CreateTable(
                name: "Terms",
                columns: table => new
                {
                    Id = table.Column<long>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    Database = table.Column<string>(type: "TEXT", nullable: false),
                    Title = table.Column<string>(type: "TEXT", nullable: false, collation: "NOCASE"),
                    CommonName = table.Column<string>(type: "TEXT", nullable: true, collation: "NOCASE"),
                    Accession = table.Column<string>(type: "TEXT", nullable: true, collation: "NOCASE"),
                    Definition = table.Column<string>(type: "TEXT", nullable: true),
                    Synonyms = table.Column<string>(type: "TEXT", nullable: true),
                    RelatedTerms = table.Column<string>(type: "TEXT", nullable: true),
                    Kind = table.Column<string>(type: "TEXT", nullable: true),
                    Details = table.Column<string>(type: "TEXT", nullable: true),
                    SearchText = table.Column<string>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Terms", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ColumnTemplates_ColumnName",
                table: "ColumnTemplates",
                column: "ColumnName");

            migrationBuilder.CreateIndex(
                name: "IX_Terms_Accession_Database",
                table: "Terms",
                columns: new[] { "Accession", "Database" },
                filter: "\"Accession\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_Terms_CommonName_Database",
                table: "Terms",
                columns: new[] { "CommonName", "Database" },
                filter: "\"CommonName\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_Terms_Database",
                table: "Terms",
                column: "Database");

            migrationBuilder.CreateIndex(
                name: "IX_Terms_Title_Database",
                table: "Terms",
                columns: new[] { "Title", "Database" });
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ColumnTemplates");

            migrationBuilder.DropTable(
                name: "Imports");

            migrationBuilder.DropTable(
                name: "Schemas");

            migrationBuilder.DropTable(
                name: "Terms");
        }
    }
}
