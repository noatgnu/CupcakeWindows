using CommunityToolkit.Mvvm.ComponentModel;
using Cupcake.Core.Editing;
using Cupcake.Core.Metadata.Documents;
using Cupcake.Core.Sync;
using Microsoft.UI.Dispatching;

namespace Cupcake.App.ViewModels;

public sealed partial class SampleCountViewModel : ObservableObject, IDisposable
{
    private readonly SdrfDocuments documents;
    private readonly Guid documentId;
    private readonly SdrfDocumentEditor editor;
    private readonly DispatcherQueue dispatcher = DispatcherQueue.GetForCurrentThread();

    public SampleCountViewModel(SdrfDocuments documents, Guid documentId, SdrfDocumentEditor editor)
    {
        this.documents = documents;
        this.documentId = documentId;
        this.editor = editor;
        documents.Changed += OnChanged;
    }

    public double Least => 1;

    public double Most => SdrfDocument.MostSamples;

    public double Count
    {
        get => documents.Find(documentId)?.SampleCount ?? 1;
        set => _ = SaveAsync(value);
    }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasProblem))]
    public partial string Problem { get; private set; } = "";

    public bool HasProblem => Problem.Length > 0;

    public void Dispose() => documents.Changed -= OnChanged;

    private async Task SaveAsync(double count)
    {
        if (count == Count)
        {
            return;
        }

        Problem = "";
        try
        {
            if (double.IsFinite(count))
            {
                await editor.SetSampleCountAsync((int)Math.Round(count));
            }
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            Problem = Problems.Describe(exception);
        }

        dispatcher.TryEnqueue(() => OnPropertyChanged(nameof(Count)));
    }

    private void OnChanged() => dispatcher.TryEnqueue(() => OnPropertyChanged(nameof(Count)));
}
