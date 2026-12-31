using System.Drawing;
using System.Drawing.Imaging;
using Cupcake.Core.Networking;
using Cupcake.Core.Notebooks;
using Cupcake.Core.Notebooks.Entities;
using Cupcake.Core.Storage;

namespace Cupcake.App.UITests;

public static class SampleNotebook
{
    public const string Protocol = "Phosphopeptide enrichment";
    public const string Session = "Kinase inhibitor time course";
    public const string Job = "Time course, 12 samples";
    public const string Project = "LRRK2 signalling";
    public const string Instrument = "Orbitrap Astral";
    public const string Reagent = "Urea";
    public const string Freezer = "Freezer 2";
    public const string Shelf = "Top shelf";

    public static async Task FillAsync(NotebookContext context, NotebookPaths paths)
    {
        var now = DateTimeOffset.UtcNow;
        var protocol = new CachedProtocol
        {
            ProtocolTitle = Protocol,
            ProtocolDescription = "<p>Enrich phosphopeptides with <b>TiO<sub>2</sub></b> beads before LC-MS.</p>",
            Enabled = true,
            CreatedAt = now.AddDays(-3),
        };
        var lysis = Section(protocol, 0, "Lysis", 1800);
        var enrichment = Section(protocol, 1, "Enrichment", 3600);
        var urea = new CachedReagent { Name = Reagent, Unit = "g" };
        var beads = new CachedReagent { Name = "TiO2 beads", Unit = "mg" };
        var addUrea = Step(lysis, 0, "", 60);
        var useUrea = Use(addUrea, urea, 4.8, 1);
        addUrea.StepDescription =
            $"<p>Dissolve %{useUrea.ClientId}.quantity% %{useUrea.ClientId}.unit% of %{useUrea.ClientId}.name% in 10 mL lysis buffer.</p>";
        var sonicate = Step(lysis, 1, "<p>Sonicate on ice:</p><ul><li>10 s on</li><li>20 s off</li></ul>", 300);
        var load = Step(enrichment, 0, "", 600);
        var useBeads = Use(load, beads, 2, 1.5);
        load.StepDescription =
            $"<p>Load %{useBeads.ClientId}.scaled_quantity% %{useBeads.ClientId}.unit% of %{useBeads.ClientId}.name% and rotate.</p>";
        context.AddRange(protocol, urea, beads, useUrea, useBeads);
        context.Add(new CachedProtocol { ProtocolTitle = "Tryptic digest", Enabled = true, CreatedAt = now.AddDays(-20) });

        var session = new CachedSession
        {
            Name = Session, Enabled = true, Status = "in_progress", ProtocolClientIds = [protocol.ClientId], CreatedAt = now.AddHours(-5),
        };
        context.Add(session);
        context.Add(new CachedStepAnnotation
        {
            SessionClientId = session.ClientId, StepClientId = addUrea.ClientId, AnnotationText = "Lysate turned slightly cloudy.",
            CreatedAt = ApiDate.Format(now.AddHours(-4)),
        });
        context.Add(new CachedStepAnnotation
        {
            SessionClientId = session.ClientId, StepClientId = sonicate.ClientId, AnnotationType = "calculator",
            AnnotationText =
                """[{"inputPromptFirstValue": 12, "inputPromptSecondValue": 0.5, "operation": "*", "result": 6, "timestamp": "2027-01-01T00:00:00Z"}]""",
            CreatedAt = ApiDate.Format(now.AddHours(-3)),
        });
        context.Add(new CachedTimeKeeper
        {
            SessionClientId = session.ClientId, StepClientId = sonicate.ClientId, CurrentDuration = 245, OriginalDuration = 300,
        });
        context.Add(new CachedSessionAnnotation
        {
            SessionClientId = session.ClientId, AnnotationText = "Gel after enrichment", AnnotationType = "image", PendingFileName = "gel.png",
            CreatedAt = ApiDate.Format(now.AddHours(-1)),
        });
        context.Add(new CachedSessionAnnotation
        {
            SessionClientId = session.ClientId, AnnotationText = "Used the wrong buffer", Scratched = true,
            CreatedAt = ApiDate.Format(now.AddHours(-2)),
        });
        context.Add(new CachedSessionAnnotation
        {
            SessionClientId = session.ClientId, AnnotationText = "Plate layout", AnnotationType = "sketch", PendingFileName = "layout.json",
            CreatedAt = ApiDate.Format(now.AddHours(-3)),
        });
        Directory.CreateDirectory(paths.AttachmentsDirectory);
        DrawGel(Path.Combine(paths.AttachmentsDirectory, "gel.png"));
        await File.WriteAllTextAsync(
            Path.Combine(paths.AttachmentsDirectory, "layout.json"),
            """
            {"width": 320, "height": 160, "backgroundColor": "#ffffff", "strokes": [
              {"color": "#0f6cbd", "width": 4, "points": [{"x": 20, "y": 20}, {"x": 300, "y": 20}, {"x": 300, "y": 140}, {"x": 20, "y": 140}, {"x": 20, "y": 20}]},
              {"color": "#c50f1f", "width": 4, "points": [{"x": 160, "y": 20}, {"x": 160, "y": 140}]}]}
            """);

        var project = new CachedProject { ProjectName = Project, ProjectDescription = "Rab phosphorylation after LRRK2 inhibition." };
        var job = new CachedInstrumentJob
        {
            JobName = Job, Status = "submitted", ProjectClientId = project.ClientId, InstrumentServerId = 1, Funder = "MRC", CostCenter = "K-104",
            MetadataTableServerId = 1, CreatedAt = now.AddDays(-1),
        };
        context.AddRange(project, job);
        context.Add(new CachedInstrumentJobNote { InstrumentJobClientId = job.ClientId, AnnotationText = "Please run the pools first." });
        context.Add(new CachedMetadataTable { ServerId = 1, Name = "Time course samples", SampleCount = 12, CanEdit = true });
        context.Add(new CachedMetadataColumn
        {
            ServerId = 1, MetadataTableServerId = 1, Name = "characteristics[organism]", Type = "characteristics", Mandatory = true, Value = "homo sapiens",
            ColumnPosition = 1,
        });
        context.Add(new CachedMetadataColumn
        {
            ServerId = 2, MetadataTableServerId = 1, Name = "source name", Type = "source name", Modifiers = [new("1", "sample 01")],
        });
        context.Add(new CachedInstrument
        {
            ServerId = 1, InstrumentName = Instrument, InstrumentDescription = "Main proteomics instrument", Enabled = true, AcceptsBookings = true,
            AllowOverlappingBookings = false, MaintenanceOverdue = true,
        });
        context.Add(new CachedInstrumentUsage
        {
            InstrumentServerId = 1, InstrumentName = Instrument, TimeStarted = "2027-03-01T09:00:00Z", TimeEnded = "2027-03-01T17:00:00Z",
            UsageDescription = "Time course", Approved = true, Maintenance = false,
        });

        context.Add(new CachedStorageObject { ServerId = 1, ObjectType = "freezer", ObjectName = Freezer });
        context.Add(new CachedStorageObject { ServerId = 2, ObjectType = "shelf", ObjectName = Shelf, StoredAtServerId = 1 });
        context.Add(new CachedStoredReagent
        {
            ReagentClientId = urea.ClientId, StorageObjectServerId = 2, Quantity = 500, CurrentQuantity = 40, LowStockThreshold = 50,
            MolecularWeight = 60.06, Barcode = "UREA-0012", ExpirationDate = "2027-11-30",
        });
    }

    private static CachedProtocolSection Section(CachedProtocol protocol, int order, string title, int duration)
    {
        var section = new CachedProtocolSection
        {
            Order = order, SectionDescription = title, SectionDuration = duration, ProtocolClientId = protocol.ClientId,
        };
        protocol.Sections.Add(section);
        return section;
    }

    private static CachedProtocolStep Step(CachedProtocolSection section, int order, string description, int duration)
    {
        var step = new CachedProtocolStep
        {
            Order = order, StepDescription = description, StepDuration = duration, SectionClientId = section.ClientId,
        };
        section.Steps.Add(step);
        return step;
    }

    private static CachedStepReagent Use(CachedProtocolStep step, CachedReagent reagent, double quantity, double factor) => new()
    {
        StepClientId = step.ClientId, ReagentClientId = reagent.ClientId, Quantity = quantity, Scalable = factor != 1, ScalableFactor = factor,
    };

    private static void DrawGel(string file)
    {
        using var gel = new Bitmap(360, 200);
        using (var graphics = Graphics.FromImage(gel))
        {
            graphics.Clear(Color.FromArgb(232, 234, 240));
            for (var lane = 0; lane < 6; lane++)
            {
                for (var band = 0; band < 4; band++)
                {
                    using var brush = new SolidBrush(Color.FromArgb(60 + (lane * 30), 25, 30, 70));
                    graphics.FillRectangle(brush, 20 + (lane * 56), 25 + (band * 42), 38, 8 + band);
                }
            }
        }

        gel.Save(file, ImageFormat.Png);
    }
}
