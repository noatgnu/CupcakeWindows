using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Cupcake.Core.Reference;
using Cupcake.Core.Sync;
using Microsoft.UI.Dispatching;

namespace Cupcake.App.ViewModels;

public sealed partial class ReferenceDataViewModel : ObservableObject
{
    private readonly ReferenceLoader loader;
    private readonly DispatcherQueue dispatcher = DispatcherQueue.GetForCurrentThread();

    public ReferenceDataViewModel(ReferenceLoader loader)
    {
        this.loader = loader;
        loader.Changed += () => dispatcher.TryEnqueue(ShowProgress);
        loader.Store.Changed += () => dispatcher.TryEnqueue(async () => await ShowImportsAsync());
    }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanImportAll))]
    public partial IReadOnlyList<ReferenceRowViewModel> Rows { get; private set; } = [];

    [ObservableProperty]
    public partial bool IsLoading { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasError))]
    public partial string ErrorMessage { get; set; } = "";

    public bool HasError
    {
        get => ErrorMessage.Length > 0;
        set
        {
            if (!value)
            {
                ErrorMessage = "";
            }
        }
    }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasPreloadError))]
    public partial string PreloadError { get; private set; } = "";

    public bool HasPreloadError
    {
        get => PreloadError.Length > 0;
        set
        {
            if (!value)
            {
                PreloadError = "";
            }
        }
    }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanImportAll))]
    public partial bool IsRunning { get; private set; }

    [ObservableProperty]
    public partial string Overall { get; private set; } = "";

    [ObservableProperty]
    public partial string Current { get; private set; } = "";

    public bool CanImportAll => !IsRunning && Rows.Any(row => !row.IsImported);

    public async Task LoadAsync()
    {
        IsLoading = Rows.Count == 0;
        ErrorMessage = "";
        try
        {
            var tables = await Task.Run(() => loader.TablesAsync());
            Rows = [.. tables.Select(table => new ReferenceRowViewModel(table, this))];
            await ShowImportsAsync();
            ShowProgress();
        }
        catch (SyncException exception)
        {
            ErrorMessage = exception.Message;
        }

        IsLoading = false;
    }

    public async Task PreloadAsync()
    {
        PreloadError = "";
        PreloadError = await RunAsync(null);
    }

    public async Task ImportAsync(params ReferenceRowViewModel[] rows)
    {
        ErrorMessage = "";
        ErrorMessage = await RunAsync([.. rows.Select(row => row.Table)]);
    }

    [RelayCommand]
    private Task ImportAllAsync() => ImportAsync([.. Rows.Where(row => !row.IsImported)]);

    [RelayCommand]
    private void Cancel() => loader.Cancel();

    private async Task<string> RunAsync(IReadOnlyList<ReferenceTable>? tables)
    {
        try
        {
            return string.Join('\n', await Task.Run(() => loader.RunAsync(tables)));
        }
        catch (SyncException exception)
        {
            return exception.Message;
        }
    }

    private void ShowProgress()
    {
        var progress = loader.Progress;
        IsRunning = progress is not null;
        Overall = progress?.Overall ?? "";
        Current = progress is null ? "" : progress.Table is { } table ? $"{table.Title} \u00B7 {progress.Current}" : progress.Current;
        foreach (var row in Rows)
        {
            row.Show(progress);
        }
    }

    private async Task ShowImportsAsync()
    {
        try
        {
            var imports = await loader.Store.ImportsAsync();
            foreach (var row in Rows)
            {
                row.ImportedAt = imports.TryGetValue(row.Table.Name, out var time) ? time : null;
            }
        }
        catch (SyncException exception)
        {
            ErrorMessage = exception.Message;
        }

        OnPropertyChanged(nameof(CanImportAll));
    }
}

public sealed partial class ReferenceRowViewModel(ReferenceTable table, ReferenceDataViewModel owner) : ObservableObject
{
    public ReferenceTable Table => table;

    public string Title => table.Title;

    public string Detail => string.Create(CultureInfo.CurrentCulture, $"{table.RowCount:N0} rows \u00B7 {FileSizes.Text(table.CompressedBytes)}");

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsImported), nameof(Action), nameof(ActionName), nameof(Status))]
    public partial DateTimeOffset? ImportedAt { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Status), nameof(ShowsProgress))]
    public partial string Progress { get; private set; } = "";

    [ObservableProperty]
    public partial double Percent { get; private set; }

    [ObservableProperty]
    public partial bool CanImport { get; private set; } = true;

    public bool ShowsProgress => Progress.Length > 0;

    public bool IsImported => ImportedAt is not null;

    public string Action => IsImported ? "Re-import" : "Import";

    public string ActionName => $"{Action} {Title}";

    public string Status => Progress.Length > 0 ? Progress
        : ImportedAt is { } time ? $"Imported {time.ToLocalTime().ToString("g", CultureInfo.CurrentCulture)}"
        : "";

    public Task ImportAsync() => owner.ImportAsync(this);

    public void Show(ReferenceProgress? progress)
    {
        CanImport = progress is null;
        var isCurrent = progress?.Table?.Name == table.Name;
        Percent = isCurrent && progress!.Of > 0 ? 100.0 * Math.Min(progress.Done, progress.Of) / progress.Of : 0;
        Progress = isCurrent ? progress!.Current : "";
    }
}
