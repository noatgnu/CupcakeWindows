using Cupcake.Core.Reference;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

#nullable disable

namespace Cupcake.Core.Reference.Migrations
{
    [DbContext(typeof(ReferenceContext))]
    [Migration("20261231165048_InitialReferenceData")]
    partial class InitialReferenceData
    {
        protected override void BuildTargetModel(ModelBuilder modelBuilder)
        {
#pragma warning disable 612, 618
            modelBuilder.HasAnnotation("ProductVersion", "10.0.16");

            modelBuilder.Entity("Cupcake.Core.Reference.OfflineColumnTemplate", b =>
                {
                    b.Property<long>("Id")
                        .HasColumnType("INTEGER");

                    b.Property<string>("ColumnName")
                        .IsRequired()
                        .HasColumnType("TEXT")
                        .UseCollation("NOCASE");

                    b.Property<string>("ColumnType")
                        .IsRequired()
                        .HasColumnType("TEXT");

                    b.Property<string>("DefaultValue")
                        .HasColumnType("TEXT");

                    b.Property<string>("InputType")
                        .HasColumnType("TEXT");

                    b.Property<string>("Name")
                        .IsRequired()
                        .HasColumnType("TEXT");

                    b.Property<string>("OntologyFilters")
                        .HasColumnType("TEXT");

                    b.Property<string>("OntologyOptions")
                        .HasColumnType("TEXT");

                    b.Property<string>("OntologyType")
                        .HasColumnType("TEXT");

                    b.Property<string>("PossibleDefaultValues")
                        .HasColumnType("TEXT");

                    b.Property<string>("SourceSchema")
                        .HasColumnType("TEXT");

                    b.Property<string>("Units")
                        .HasColumnType("TEXT");

                    b.HasKey("Id");

                    b.HasIndex("ColumnName");

                    b.ToTable("ColumnTemplates");
                });

            modelBuilder.Entity("Cupcake.Core.Reference.OfflineSchema", b =>
                {
                    b.Property<string>("Name")
                        .HasColumnType("TEXT");

                    b.Property<string>("ColumnsJson")
                        .HasColumnType("TEXT");

                    b.Property<string>("Description")
                        .HasColumnType("TEXT");

                    b.Property<string>("DisplayName")
                        .HasColumnType("TEXT");

                    b.Property<string>("ExtendsSchema")
                        .HasColumnType("TEXT");

                    b.Property<string>("Layer")
                        .HasColumnType("TEXT");

                    b.Property<bool>("UsableAlone")
                        .HasColumnType("INTEGER");

                    b.Property<string>("Version")
                        .HasColumnType("TEXT");

                    b.HasKey("Name");

                    b.ToTable("Schemas");
                });

            modelBuilder.Entity("Cupcake.Core.Reference.OntologyTerm", b =>
                {
                    b.Property<long>("Id")
                        .ValueGeneratedOnAdd()
                        .HasColumnType("INTEGER");

                    b.Property<string>("Accession")
                        .HasColumnType("TEXT")
                        .UseCollation("NOCASE");

                    b.Property<string>("CommonName")
                        .HasColumnType("TEXT")
                        .UseCollation("NOCASE");

                    b.Property<string>("Database")
                        .IsRequired()
                        .HasColumnType("TEXT");

                    b.Property<string>("Definition")
                        .HasColumnType("TEXT");

                    b.Property<string>("Details")
                        .HasColumnType("TEXT");

                    b.Property<string>("Kind")
                        .HasColumnType("TEXT");

                    b.Property<string>("RelatedTerms")
                        .HasColumnType("TEXT");

                    b.Property<string>("SearchText")
                        .IsRequired()
                        .HasColumnType("TEXT");

                    b.Property<string>("Synonyms")
                        .HasColumnType("TEXT");

                    b.Property<string>("Title")
                        .IsRequired()
                        .HasColumnType("TEXT")
                        .UseCollation("NOCASE");

                    b.HasKey("Id");

                    b.HasIndex("Database");

                    b.HasIndex("Accession", "Database")
                        .HasFilter("\"Accession\" IS NOT NULL");

                    b.HasIndex("CommonName", "Database")
                        .HasFilter("\"CommonName\" IS NOT NULL");

                    b.HasIndex("Title", "Database");

                    b.ToTable("Terms");
                });

            modelBuilder.Entity("Cupcake.Core.Reference.ReferenceImport", b =>
                {
                    b.Property<string>("Database")
                        .HasColumnType("TEXT");

                    b.Property<long>("ImportedAt")
                        .HasColumnType("INTEGER");

                    b.Property<int>("RowCount")
                        .HasColumnType("INTEGER");

                    b.HasKey("Database");

                    b.ToTable("Imports");
                });
#pragma warning restore 612, 618
        }
    }
}
