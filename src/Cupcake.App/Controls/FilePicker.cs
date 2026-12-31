using Cupcake.Core.Editing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.Windows.Storage.Pickers;

namespace Cupcake.App.Controls;

public sealed partial class FilePicker : UserControl
{
    private readonly FileField field;
    private readonly TextBox path = new();

    public FilePicker(FileField field)
    {
        this.field = field;
        IsTabStop = false;
        path.Header = field.Label;
        path.PlaceholderText = "Choose a file, or paste its path";
        AutomationProperties.SetAutomationId(path, "FilePath");
        var browse = new Button { Content = "Browse…", VerticalAlignment = VerticalAlignment.Bottom };
        AutomationProperties.SetAutomationId(browse, "BrowseButton");
        browse.Click += async (_, _) => await BrowseAsync();
        Grid.SetColumn(browse, 1);
        Content = new Grid
        {
            ColumnSpacing = 8,
            ColumnDefinitions =
            {
                new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) }, new ColumnDefinition { Width = GridLength.Auto },
            },
            Children = { path, browse },
        };
    }

    public string? File => path.Text.Trim().Trim('"') is { Length: > 0 } typed ? typed : null;

    private async Task BrowseAsync()
    {
        var picker = new FileOpenPicker(XamlRoot.ContentIslandEnvironment.AppWindowId);
        foreach (var extension in field.Extensions)
        {
            picker.FileTypeFilter.Add(extension);
        }

        if (await picker.PickSingleFileAsync() is { } picked)
        {
            path.Text = picked.Path;
        }
    }
}
