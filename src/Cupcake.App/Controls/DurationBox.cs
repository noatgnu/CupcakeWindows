using System.Globalization;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

namespace Cupcake.App.Controls;

public sealed partial class DurationBox : UserControl
{
    private static readonly (string Name, int Seconds)[] Units = [("Days", 86400), ("Hours", 3600), ("Minutes", 60), ("Seconds", 1)];
    private readonly List<TextBox> boxes = [];

    public DurationBox(string label, int? seconds)
    {
        IsTabStop = false;
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        var left = seconds ?? 0;
        foreach (var (name, size) in Units)
        {
            var box = new TextBox { Header = name, Width = 84, PlaceholderText = "0" };
            var amount = left / size;
            left %= size;
            box.Text = amount == 0 ? "" : amount.ToString(CultureInfo.InvariantCulture);
            AutomationProperties.SetAutomationId(box, $"Duration{name}");
            AutomationProperties.SetName(box, $"{label}, {name}");
            boxes.Add(box);
            row.Children.Add(box);
        }

        Content = new StackPanel { Spacing = 4, Children = { new TextBlock { Text = label }, row } };
    }

    public bool IsValid => boxes.TrueForAll(box => box.Text.Trim().Length == 0 || Read(box) is not null) && Total() is not null;

    public int? Seconds => IsValid && Total() is > 0 and var total ? total : null;

    private static int? Read(TextBox box) =>
        int.TryParse(box.Text.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var amount) ? amount : null;

    private int? Total()
    {
        var total = boxes.Zip(Units, (box, unit) => (long)(Read(box) ?? 0) * unit.Seconds).Sum();
        return total <= int.MaxValue ? (int)total : null;
    }
}
