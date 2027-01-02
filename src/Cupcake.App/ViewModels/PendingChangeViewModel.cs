using CommunityToolkit.Mvvm.ComponentModel;
using Cupcake.Core.Notebooks.Entities;
using Cupcake.Core.Sync;

namespace Cupcake.App.ViewModels;

public sealed partial class PendingChangeViewModel(OutboxEntry entry, string title) : ObservableObject
{
    public Guid Id { get; } = entry.Id;

    public string Title { get; } = title;

    public string Status { get; } = entry.RetryCount switch
    {
        0 => entry.StatusText(),
        1 => $"{entry.StatusText()} (tried once)",
        var count => $"{entry.StatusText()} (tried {count} times)",
    };

    public string Error { get; } = entry.LastError ?? "";

    public bool HasError => Error.Length > 0;

    public bool IsConflict { get; } = entry.Status == OutboxEntryStatus.Conflict;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ComparedText))]
    [NotifyPropertyChangedFor(nameof(HasComparison))]
    public partial ConflictComparison? Comparison { get; set; }

    public string ComparedText => Comparison is null
        ? ""
        : string.Join('\n', new[] { Comparison.Column, Comparison.Mine, Comparison.Server }.Where(line => line.Length > 0));

    public bool HasComparison => Comparison is not null;

    public bool CanRetry => !IsConflict;

    public bool NeedsAttention { get; } = entry.Status != OutboxEntryStatus.Pending;
}
