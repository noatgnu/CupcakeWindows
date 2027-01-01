using Cupcake.Core.Editing;
using Cupcake.Core.Metadata.Sheets;

namespace Cupcake.Core.Browsing;

public sealed record DetailPage(string Title, RowList<DetailSection> Sections)
{
    public RowList<Badge> Badges { get; init; } = [];

    public RowList<DetailChoice> Choices { get; init; } = [];

    public RowList<EditOption> Edits { get; init; } = [];

    public string SearchHint { get; init; } = "";

    public SheetTable? Sheet { get; init; }

    public bool ShowsGrid { get; init; }
}

public sealed record DetailSection(string Title, RowList<DetailItem> Items)
{
    public string EmptyMessage { get; init; } = "";

    public RowList<EditOption> Edits { get; init; } = [];
}

public sealed record DetailChoice(string Key, string Label, RowList<string> Options, int Selected)
{
    public bool IsText { get; init; }

    public bool IsToggle => Options.Count == 0 && !IsText;
}

public sealed class DetailChoices : Dictionary<string, int>
{
    public string Search { get; set; } = "";

    public Dictionary<string, string> Texts { get; } = [];

    public string Text(string key) => Texts.TryGetValue(key, out var value) ? value.Trim() : "";

    public int Get(string key) => TryGetValue(key, out var value) ? value : 0;

    public bool IsOn(string key) => Get(key) != 0;
}
