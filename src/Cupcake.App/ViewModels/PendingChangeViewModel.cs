using Cupcake.Core.Notebooks.Entities;
using Cupcake.Core.Sync;

namespace Cupcake.App.ViewModels;

public sealed class PendingChangeViewModel(OutboxEntry entry, string title)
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

    public bool CanRetry => !IsConflict;

    public bool NeedsAttention { get; } = entry.Status != OutboxEntryStatus.Pending;
}
