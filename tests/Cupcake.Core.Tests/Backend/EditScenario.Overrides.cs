using Cupcake.Core.Browsing;
using Cupcake.Core.Editing;
using Cupcake.Core.Networking.Dtos;
using Cupcake.Core.Networking.Metadata;
using Cupcake.Core.Sync;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Cupcake.Core.Tests.Backend;

public sealed partial class EditScenario
{
    private const string Buffer = "comment[buffer]";
    private const string BrokenSchema = "Schema with a missing file";

    public static Task RunOverridesAsync(BackendContext backend) => RunAsync(backend, scenario => scenario.OverridesAsync());

    private async Task OverridesAsync()
    {
        await backend.PostAsync<CreateColumnTemplateRequest, MetadataColumnTemplateDto>(
            "column-templates/", new CreateColumnTemplateRequest { Name = Buffer, ColumnName = Buffer, ColumnType = "comment", DefaultValue = "PBS" });
        await backend.PostAsync<CreateMetadataTableTemplateRequest, MetadataTableTemplateDto>(
            "metadata-table-templates/", new CreateMetadataTableTemplateRequest { Name = "Override template" });
        var protocol = await backend.PostAsync<CreateProtocolRequest, ProtocolDto>(
            "protocols/", new CreateProtocolRequest { ProtocolTitle = "Overriding", Enabled = false });
        await sync.SyncAllAsync();
        await SignedInAsync(protocol.Owner);
        var job = Assert.IsType<RecordLink.Job>((await EditAsync(new RecordEdit.NewJob(), ("name", "Overrides"))).Opens);
        await SendAsync();
        var create = SectionOf(await RefreshAsync(job), "Metadata Table").Edits.Single().Edit;
        var template = Assert.IsType<ChoiceField>((await FormAsync(create)).Fields[1]).Options
            .Single(option => option.Label == "Override template (personal, 0 columns)");
        await EditAsync(create, ("samples", 4.0), ("template", template.Id));
        var link = Assert.IsType<RecordLink.MetadataTable>(Assert.IsType<LinkItem>(SectionOf(await RefreshAsync(job), "Metadata Table").Items[0]).Link);
        await EditAsync(SectionOf(await RefreshAsync(link), "Columns (0)").Edits.Single().Edit, ("column", Buffer));
        await EditAsync(new RecordEdit.EditSampleValues((await RefreshAsync(link)).Sheet!.Columns[0].Id), ("samples", "4"), ("value", "Tris"));
        await SendAsync();
        Assert.Equal(["PBS", "PBS", "PBS", "Tris"], await ValuesAsync());

        await OverrideAsync("short.tsv", $"{Buffer}\nHEPES\nHEPES\n");
        Assert.Equal(["HEPES", "HEPES", "PBS", "Tris"], await ValuesAsync());

        await OverrideAsync("defaults.tsv", $"{Buffer}\nMOPS\nMOPS\nMOPS\nMOPS\n", ("updatesSamples", false));
        Assert.Equal("MOPS · samples 1 to 2\nPBS · sample 3\nTris · sample 4", await TextAsync());

        await OverrideAsync("same.tsv", $"{Buffer}\nPBS\nPBS\nPBS\nPBS\n");
        Assert.Equal(["PBS", "PBS", "PBS", "PBS"], await ValuesAsync());
        await OverrideAsync("samples.tsv", $"{Buffer}\nMES\nMES\nMES\nPBS\n", ("updatesDefaults", false));
        Assert.Equal(["MES", "MES", "MES", "PBS"], await ValuesAsync());
        Assert.Equal("PBS", await DefaultAsync());

        await OverrideAsync("missing.tsv", $"{Buffer}\nPBS\nnot applicable\nPBS\nnot available\n");
        Assert.Equal(["PBS", "not applicable", "PBS", "not available"], await ValuesAsync());

        await OverrideAsync("quoted.csv", $"{Buffer},unused\n\"PBS, pH 7\",x\nTris,x\n\"PBS, pH 7\",x\nTris,x\n");
        Assert.Equal(["PBS, pH 7", "Tris", "PBS, pH 7", "Tris"], await ValuesAsync());

        await OverrideAsync("blank.tsv", $"{Buffer}\nMES\n\nMOPS\nMES\n");
        Assert.Equal(["MES", "Tris", "MOPS", "MES"], await ValuesAsync());

        var reorder = (await RefreshAsync(link)).Edits.Single(option => option.Label == "Reorder by Schema").Edit;
        var broken = Assert.IsType<ChecklistField>(Assert.Single((await FormAsync(reorder)).Fields)).Options.Single(option => option.Label == BrokenSchema);
        var failure = await Assert.ThrowsAsync<SyncException>(() => EditAsync(reorder, ("schemas", new RowList<string>([broken.Id]))));
        Assert.StartsWith("Column reordering failed", failure.Message, StringComparison.Ordinal);
        Assert.DoesNotContain((await RefreshAsync(link)).Badges, badge => badge.Text == "Reordering");

        async Task<IReadOnlyList<string>> ValuesAsync() =>
            [.. (await RefreshAsync(link)).Sheet!.Columns.Single(column => column.Title == Buffer).Cells.Select(cell => cell.Value)];

        async Task<string?> DefaultAsync()
        {
            using var context = notebook.CreateContext();
            return (await context.MetadataColumns.SingleAsync(column => column.Name == Buffer, backend.CancellationToken)).Value;
        }

        async Task<string> TextAsync() => Assert.IsType<EntryItem>(Assert.Single((await RefreshAsync(link)).Sections[1].Items)).Text;

        async Task OverrideAsync(string name, string text, params (string Key, object? Value)[] choices)
        {
            var path = Path.Combine(directory, name);
            await File.WriteAllTextAsync(path, text, backend.CancellationToken);
            var mapping = (await ChooseAsync(
                await RefreshAsync(link), "Override Columns from File", [("file", path), ("normalises", false), .. choices])).Next!;
            var values = mapping.CreateValues();
            var columns = values.Mapping("mapping");
            for (var index = 1; index < columns.Headers.Count; index++)
            {
                values["mapping"] = values.Mapping("mapping").With(index, new ColumnOverrideChoice.Ignore());
            }

            var preview = (await mapping.SubmitAsync(values, backend.CancellationToken)).Next!;
            await preview.SubmitAsync(preview.CreateValues(), backend.CancellationToken);
        }
    }
}
