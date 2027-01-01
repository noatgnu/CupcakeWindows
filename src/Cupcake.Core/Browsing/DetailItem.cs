using Cupcake.Core.Browsing.Text;
using Cupcake.Core.Editing;
using Cupcake.Core.Networking;
using Cupcake.Core.Notebooks.Entities;
using Cupcake.Core.Sync;

namespace Cupcake.Core.Browsing;

public abstract record DetailItem
{
    public RowList<EditOption> Edits { get; init; } = [];
}

public sealed record StepLine(string Text)
{
    public bool IsDone { get; init; }

    public EditOption? Edit { get; init; }

    public RowList<EditOption> Edits { get; init; } = [];

    public override string ToString() => Text;
}

public sealed record FieldItem(string Label, string Value, BadgeTone Tone = BadgeTone.Neutral) : DetailItem;

public sealed record TextItem(RichText Text) : DetailItem;

public sealed record NoticeItem(string Text, BadgeTone Tone) : DetailItem;

public sealed record ProgressItem(double Percent, string Text) : DetailItem;

public sealed record ImageItem(string PngBase64, string Description) : DetailItem;

public sealed record LinkItem(string Title, RecordLink Link) : DetailItem
{
    public string Detail { get; init; } = "";

    public RowList<Badge> Badges { get; init; } = [];
}

public sealed record EntryItem(string Title, string Detail) : DetailItem
{
    public string Text { get; init; } = "";

    public RowList<Badge> Badges { get; init; } = [];
}

public sealed record StepItem(int Number, RichText Text) : DetailItem
{
    public string Duration { get; init; } = "";

    public RowList<StepLine> Reagents { get; init; } = [];

    public RowList<StepLine> Variations { get; init; } = [];

    public bool IsDone { get; init; }

    public bool IsLastViewed { get; init; }

    public StepTimer? Timer { get; init; }

    public RecordLink? Window { get; init; }

    public bool HasMissingReagents => StepText.HasMissingReagents(Text);
}

public sealed record StepTimer(bool IsRunning, DateTimeOffset? StartedAt, int Seconds)
{
    internal static StepTimer From(CachedTimeKeeper row) => new(row.Started, ApiDate.Parse(row.StartTime), row.CurrentDuration);

    public int RemainingAt(DateTimeOffset now) =>
        IsRunning && StartedAt is { } start ? (int)Math.Clamp(Seconds - (now - start).TotalSeconds, 0, int.MaxValue) : Seconds;
}

public enum NoteMedia
{
    None,
    Image,
    Audio,
    Video,
    Sketch,
}

public sealed record NoteFile(NoteKind Kind, Guid ClientId, NoteMedia Media);

public sealed record NoteItem(string Label, string Time) : DetailItem
{
    public string Author { get; init; } = "";

    public RichText Text { get; init; } = RichText.Empty;

    public string Transcript { get; init; } = "";

    public string Translation { get; init; } = "";

    public string Language { get; init; } = "";

    public RowList<Calculation> Calculations { get; init; } = [];

    public RowList<Badge> Badges { get; init; } = [];

    public NoteFile? File { get; init; }

    public bool Scratched { get; init; }

    public bool BelongsToStep { get; init; }
}
