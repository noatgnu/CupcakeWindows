using System.Runtime.InteropServices.WindowsRuntime;
using Cupcake.App.Services;
using Cupcake.Core.Editing;
using Microsoft.UI;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Microsoft.Windows.Storage.Pickers;
using Windows.Foundation;
using Windows.Graphics.Imaging;

namespace Cupcake.App.Controls;

public sealed partial class SharePanel : UserControl
{
    private const double CodeSize = 160;
    private const double QuietZone = 4;
    private const double LabelWidth = 420;
    private const double PrintDpi = 300;
    private const double SheetMargin = 48;
    private const double SheetGap = 20;
    private const int SheetColumns = 2;
    private const int SheetRows = 4;
    private static readonly int[] SheetCounts = [1, 2, 4, SheetColumns * SheetRows];
    private readonly ShareLabel share;
    private readonly ComboBox format = new() { Header = "Link", HorizontalAlignment = HorizontalAlignment.Stretch };
    private readonly TextBox address = new() { IsReadOnly = true, TextWrapping = TextWrapping.Wrap };
    private readonly ComboBox copies = new() { Header = "Labels on sheet", MinWidth = 160 };
    private readonly Border label = new() { HorizontalAlignment = HorizontalAlignment.Left };
    private readonly TextBlock result = new() { TextWrapping = TextWrapping.Wrap };

    public SharePanel(ShareLabel share)
    {
        this.share = share;
        IsTabStop = false;
        AutomationProperties.SetAutomationId(format, "ShareFormat");
        AutomationProperties.SetAutomationId(address, "ShareLink");
        AutomationProperties.SetName(address, "Share link");
        AutomationProperties.SetAutomationId(copies, "ShareCopies");
        AutomationProperties.SetAutomationId(result, "ShareResult");
        AutomationProperties.SetLiveSetting(result, Microsoft.UI.Xaml.Automation.Peers.AutomationLiveSetting.Polite);
        foreach (var link in share.Links)
        {
            format.Items.Add(link.Label);
        }

        foreach (var count in SheetCounts)
        {
            copies.Items.Add(count == SheetColumns * SheetRows ? $"{count} (Full Sheet)" : $"{count}");
        }

        copies.SelectedIndex = 0;
        var copy = CreateButton("Copy Link", "CopyLinkButton");
        copy.Click += async (_, _) => await CopyAsync();
        var save = CreateButton("Save Label as Picture…", "SaveLabelButton");
        save.Click += async (_, _) => await SaveAsync();
        var print = CreateButton("Print…", "PrintLabelButton");
        print.VerticalAlignment = VerticalAlignment.Bottom;
        print.Click += async (_, _) => await PrintAsync();
        Content = new StackPanel
        {
            Spacing = 12,
            Children =
            {
                format, address, label,
                new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { copy, save } },
                new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { copies, print } },
                result,
            },
        };
        format.SelectionChanged += (_, _) => Show();
        format.SelectedIndex = 0;
    }

    private string Link => share.Links[format.SelectedIndex].Id;

    private static Button CreateButton(string text, string id)
    {
        var button = new Button { Content = text };
        AutomationProperties.SetAutomationId(button, id);
        return button;
    }

    private static TextBlock CreateLine(string text, double size, bool isStrong) => new()
    {
        Text = text, FontSize = size, TextWrapping = TextWrapping.Wrap, MaxLines = 3, TextTrimming = TextTrimming.CharacterEllipsis,
        Foreground = new SolidColorBrush(Colors.Black), FontWeight = isStrong ? FontWeights.SemiBold : FontWeights.Normal,
        Visibility = text.Length > 0 ? Visibility.Visible : Visibility.Collapsed,
    };

    private static TextBlock CreateHeading(string text, double size, bool isStrong, HorizontalAlignment alignment) => new()
    {
        Text = text, FontSize = size, HorizontalAlignment = alignment, VerticalAlignment = VerticalAlignment.Center,
        TextTrimming = TextTrimming.CharacterEllipsis, Foreground = new SolidColorBrush(Colors.Black),
        FontWeight = isStrong ? FontWeights.SemiBold : FontWeights.Normal,
    };

    private static UIElement Draw(string text)
    {
        var modules = QrCode.Create(text);
        var count = modules.GetLength(0);
        var size = CodeSize / (count + (2 * QuietZone));
        var squares = new GeometryGroup { FillRule = FillRule.Nonzero };
        for (var row = 0; row < count; row++)
        {
            for (var column = 0; column < count; column++)
            {
                if (modules[row, column])
                {
                    squares.Children.Add(new RectangleGeometry
                    {
                        Rect = new Rect((column + QuietZone) * size, (row + QuietZone) * size, size + 0.05, size + 0.05),
                    });
                }
            }
        }

        return new Microsoft.UI.Xaml.Shapes.Path { Data = squares, Fill = new SolidColorBrush(Colors.Black) };
    }

    private Border CreateLabel()
    {
        var code = new Border { Width = CodeSize, Height = CodeSize, Child = Draw(Link) };
        AutomationProperties.SetName(code, "QR code");
        var text = new StackPanel
        {
            Spacing = 4, VerticalAlignment = VerticalAlignment.Center,
            Children =
            {
                CreateLine(share.Kind, 11, true), CreateLine(share.Title, 18, true), CreateLine(share.Subtitle, 13, false),
                CreateLine(share.Footer, 11, false),
            },
        };
        Grid.SetColumn(text, 1);
        return new Border
        {
            Width = LabelWidth, Padding = new Thickness(8), Background = new SolidColorBrush(Colors.White),
            HorizontalAlignment = HorizontalAlignment.Left,
            Child = new Grid
            {
                ColumnSpacing = 8,
                ColumnDefinitions =
                {
                    new ColumnDefinition { Width = GridLength.Auto }, new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) },
                },
                Children = { code, text },
            },
        };
    }

    private Grid CreateSheet(Size paper, int count)
    {
        var sheet = new Grid
        {
            Width = paper.Width, Height = paper.Height, Padding = new Thickness(SheetMargin), RowSpacing = SheetGap, ColumnSpacing = SheetGap,
            Background = new SolidColorBrush(Colors.White), RowDefinitions = { new RowDefinition { Height = GridLength.Auto } },
        };
        for (var row = 0; row < SheetRows; row++)
        {
            sheet.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        }

        for (var column = 0; column < SheetColumns; column++)
        {
            sheet.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        }

        sheet.Children.Add(CreateHeading(share.Title, 20, true, HorizontalAlignment.Left));
        var pages = CreateHeading("Page 1 of 1", 13, false, HorizontalAlignment.Right);
        Grid.SetColumn(pages, 1);
        sheet.Children.Add(pages);
        for (var index = 0; index < count; index++)
        {
            var card = new Grid
            {
                Children =
                {
                    new Microsoft.UI.Xaml.Shapes.Rectangle
                    {
                        RadiusX = 12, RadiusY = 12, Stroke = new SolidColorBrush(Colors.Gray), StrokeDashArray = [4, 3],
                    },
                    new Viewbox { Margin = new Thickness(8), Child = CreateLabel() },
                },
            };
            Grid.SetRow(card, 1 + (index / SheetColumns));
            Grid.SetColumn(card, index % SheetColumns);
            sheet.Children.Add(card);
        }

        return sheet;
    }

    private void Show()
    {
        address.Text = Link;
        label.Child = CreateLabel();
        result.Text = "";
    }

    private async Task CopyAsync() => result.Text = await ClipboardText.CopyAsync(Link);

    private async Task PrintAsync()
    {
        result.Text = "";
        try
        {
            var count = SheetCounts[copies.SelectedIndex];
            if (await LabelPrinter.PrintAsync(
                XamlRoot.ContentIslandEnvironment.AppWindowId, share.Title, paper => CreateSheet(paper, count)))
            {
                result.Text = "Sent to the printer.";
            }
        }
        catch (Exception)
        {
            result.Text = "Windows couldn't print the label.";
        }
    }

    private async Task SaveAsync()
    {
        try
        {
            var picker = new FileSavePicker(XamlRoot.ContentIslandEnvironment.AppWindowId)
            {
                SuggestedFileName = string.Concat(share.Title.Split(Path.GetInvalidFileNameChars())), DefaultFileExtension = ".png",
            };
            picker.FileTypeChoices.Add("PNG picture", [".png"]);
            if (await picker.PickSaveFileAsync() is { } picked)
            {
                await WriteAsync(picked.Path);
                result.Text = "Label saved.";
            }
        }
        catch (Exception)
        {
            result.Text = "Cupcake couldn't save the label there.";
        }
    }

    private async Task WriteAsync(string path)
    {
        var picture = new RenderTargetBitmap();
        await picture.RenderAsync(label, (int)(label.ActualWidth * PrintDpi / 96), (int)(label.ActualHeight * PrintDpi / 96));
        var pixels = await picture.GetPixelsAsync();
        using var file = File.Create(path);
        using var stream = file.AsRandomAccessStream();
        var encoder = await BitmapEncoder.CreateAsync(BitmapEncoder.PngEncoderId, stream);
        encoder.SetPixelData(
            BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied, (uint)picture.PixelWidth, (uint)picture.PixelHeight, PrintDpi, PrintDpi,
            pixels.ToArray());
        await encoder.FlushAsync();
    }
}
