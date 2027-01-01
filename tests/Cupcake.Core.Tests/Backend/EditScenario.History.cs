using Cupcake.Core.Browsing;
using Cupcake.Core.Editing;
using Cupcake.Core.Networking.Dtos;
using Cupcake.Core.Networking.Metadata;
using Xunit;

namespace Cupcake.Core.Tests.Backend;

public sealed partial class EditScenario
{
    private const string Tissue = "characteristics[history tissue]";

    public static Task RunHistoryAsync(BackendContext backend) => RunAsync(backend, scenario => scenario.HistoryAsync());

    private async Task HistoryAsync()
    {
        await backend.PostAsync<CreateColumnTemplateRequest, MetadataColumnTemplateDto>(
            "column-templates/", new CreateColumnTemplateRequest { Name = Tissue, ColumnName = Tissue, ColumnType = "characteristics", DefaultValue = "" });
        await backend.PostAsync<CreateMetadataTableTemplateRequest, MetadataTableTemplateDto>(
            "metadata-table-templates/", new CreateMetadataTableTemplateRequest { Name = "History template" });
        var project = await backend.PostAsync<CreateProjectRequest, ProjectDto>("projects/", new CreateProjectRequest { ProjectName = "History" });
        var session = await backend.PostAsync<CreateSessionRequest, SessionDto>(
            "sessions/", new CreateSessionRequest { Name = "Dissection", Enabled = true, Protocols = [], Projects = [project.Id] });
        var note = await backend.PostAsync<CreateSessionTextAnnotationRequest, SessionAnnotationDto>(
            "session-annotations/",
            new CreateSessionTextAnnotationRequest
            {
                Session = session.Id, Order = 0,
                AnnotationData = new CreateSessionTextAnnotationRequest.TextAnnotationData { Annotation = "Liver", AnnotationType = "text", AutoTranscribe = false },
            });
        await backend.PostAsync<AddSessionAnnotationColumnRequest, SessionAnnotationColumnAddedResponse>(
            $"session-annotations/{note.Id}/add_metadata_column/", new AddSessionAnnotationColumnRequest { Name = Tissue, Value = "liver" });
        foreach (var name in new[] { "First", "Second" })
        {
            await backend.PostAsync<CreateInstrumentJobRequest, InstrumentJobDto>(
                "instrument-jobs/", new CreateInstrumentJobRequest { JobName = $"{name} history job", Project = project.Id });
        }

        var protocol = await backend.PostAsync<CreateProtocolRequest, ProtocolDto>(
            "protocols/", new CreateProtocolRequest { ProtocolTitle = "History", Enabled = false });
        await sync.SyncAllAsync();
        await SignedInAsync(protocol.Owner);

        var first = await HistoryColumnAsync("First history job");
        await EditAsync(new RecordEdit.EditColumnValue(first), ("value", "kidney"));
        await SendAsync();
        var second = await HistoryColumnAsync("Second history job");
        var field = Assert.Single((await FormAsync(new RecordEdit.EditColumnValue(second))).Fields.OfType<ProjectValuesField>());
        var values = await field.Load(backend.CancellationToken);
        Assert.Equal(["liver"], values.SessionNotes);
        Assert.Equal(["kidney"], values.History);
    }

    private async Task<long> HistoryColumnAsync(string name)
    {
        using var context = notebook.CreateContext();
        var job = new RecordLink.Job(context.InstrumentJobs.Single(row => row.JobName == name).ClientId);
        var create = SectionOf(await RefreshAsync(job), "Metadata Table").Edits.Single().Edit;
        var template = Assert.IsType<ChoiceField>((await FormAsync(create)).Fields[1]).Options
            .Single(option => option.Label == "History template (personal, 0 columns)");
        await EditAsync(create, ("samples", 2.0), ("template", template.Id));
        var link = Assert.IsType<RecordLink.MetadataTable>(Assert.IsType<LinkItem>(SectionOf(await RefreshAsync(job), "Metadata Table").Items[0]).Link);
        await EditAsync(SectionOf(await RefreshAsync(link), "Columns (0)").Edits.Single().Edit, ("column", Tissue));
        return (await RefreshAsync(link)).Sheet!.Columns[0].Id;
    }
}
