using System.ComponentModel;
using Cupcake.App.Services;
using Cupcake.App.ViewModels;
using Cupcake.Core.Browsing;
using Cupcake.Core.Editing;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Windows.Graphics;

namespace Cupcake.App;

public sealed partial class RecordWindow : Window
{
    private readonly EditFlow flow;
    private DetailViewModel shown;

    public RecordWindow(RecordWindowViewModel viewModel, RecordLink link)
    {
        ViewModel = viewModel;
        shown = viewModel.Detail;
        InitializeComponent();
        flow = new EditFlow(Root, OnLink);
        AppWindow.TitleBar.PreferredTheme = TitleBarTheme.UseDefaultAppMode;
        Title = "Cupcake";
        Root.Loaded += (_, _) => AppWindow.Fit(Root, SizeOf(link));
        shown.PropertyChanged += OnDetailChanged;
        ViewModel.PropertyChanged += OnChanged;
        ViewModel.Finished += Close;
        Closed += (_, _) =>
        {
            shown.PropertyChanged -= OnDetailChanged;
            ViewModel.PropertyChanged -= OnChanged;
            ViewModel.Finished -= Close;
            ViewModel.Dispose();
        };
    }

    public RecordWindowViewModel ViewModel { get; }

    private static SizeInt32 SizeOf(RecordLink link) => link switch
    {
        RecordLink.MetadataTable => new SizeInt32(700, 800),
        RecordLink.Favourites or RecordLink.ColumnTemplates or RecordLink.MetadataTables or RecordLink.LabGroups => new SizeInt32(500, 600),
        RecordLink.ProtocolsIoAccount => new SizeInt32(500, 400),
        RecordLink.Job => new SizeInt32(500, 600),
        RecordLink.ProtocolStep or RecordLink.SessionStep => new SizeInt32(420, 500),
        _ => new SizeInt32(600, 700),
    };

    private void OnChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(RecordWindowViewModel.Detail))
        {
            shown.PropertyChanged -= OnDetailChanged;
            shown = ViewModel.Detail;
            shown.PropertyChanged += OnDetailChanged;
            ShowTitle();
        }
    }

    private void OnDetailChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(DetailViewModel.Title))
        {
            ShowTitle();
        }
    }

    private void ShowTitle() => Title = shown.Title.Length > 0 ? shown.Title : "Cupcake";

    private void OnBack() => ViewModel.GoBack();

    private void OnLink(RecordLink link) => ViewModel.OpenLink(link);

    private async void OnEdit(EditOption option)
    {
        var edited = ViewModel.Detail;
        await flow.RunAsync(ViewModel.Editor, option, result => ViewModel.FinishEditAsync(result, edited), ViewModel.CreateDetail);
    }
}
