using System.ComponentModel;
using Cupcake.App.Services;
using Cupcake.App.ViewModels;
using Cupcake.App.Views;
using Cupcake.Core.Editing;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Windows.Graphics;

namespace Cupcake.App;

public sealed partial class SdrfWindow : Window
{
    private static readonly SizeInt32 ListSize = new(620, 540);
    private static readonly SizeInt32 EditorSize = new(960, 680);
    private readonly IRecordEditor editor;
    private readonly Func<EditResult, Task> finish;
    private readonly EditFlow flow;

    public SdrfWindow(DetailViewModel viewModel, IRecordEditor editor, Func<EditResult, Task> finish, SampleCountViewModel? samples = null)
    {
        ViewModel = viewModel;
        this.editor = editor;
        this.finish = finish;
        InitializeComponent();
        flow = new EditFlow(Root);
        AppWindow.TitleBar.PreferredTheme = TitleBarTheme.UseDefaultAppMode;
        Title = "SDRF Metadata Editor";
        Detail.Extra = samples is null ? null : new SampleCountView(samples);
        Root.Loaded += (_, _) => AppWindow.Fit(Root, samples is null ? ListSize : EditorSize);
        ViewModel.PropertyChanged += OnChanged;
        Closed += (_, _) =>
        {
            ViewModel.PropertyChanged -= OnChanged;
            samples?.Dispose();
            ViewModel.Dispose();
        };
        _ = ViewModel.OpenAsync();
    }

    public DetailViewModel ViewModel { get; }

    private void OnChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(DetailViewModel.Title))
        {
            Title = ViewModel.Title;
        }
    }

    private async void OnEdit(EditOption option) => await flow.RunAsync(
        editor,
        option,
        async result =>
        {
            await ViewModel.FinishAsync(result);
            await finish(result);
        });
}
