using Cupcake.Core.Browsing;
using Cupcake.Core.Editing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;

namespace Cupcake.App.Controls;

public sealed partial class EditBar : UserControl
{
    public static readonly DependencyProperty EditsProperty = DependencyProperty.Register(
        nameof(Edits), typeof(IReadOnlyList<EditOption>), typeof(EditBar), new PropertyMetadata(null, OnEditsChanged));

    public static readonly DependencyProperty SubjectProperty = DependencyProperty.Register(
        nameof(Subject), typeof(string), typeof(EditBar), new PropertyMetadata("", (view, _) => ((EditBar)view).Update()));

    private readonly WrapPanel buttons = new() { Spacing = 8 };
    private readonly List<Button> primaryButtons = [];
    private readonly MenuFlyout menu = new();
    private readonly List<MenuFlyoutItem> menuItems = [];
    private readonly Button more = new() { Content = new FontIcon { FontSize = 14, Glyph = "\uE712" } };

    public EditBar()
    {
        IsTabStop = false;
        Content = buttons;
        ToolTipService.SetToolTip(more, "More actions");
        Visibility = Visibility.Collapsed;
    }

    public event Action<EditOption>? Chosen;

    public string MoreLabel { get; set; } = "More actions";

    public IReadOnlyList<EditOption>? Edits
    {
        get => (IReadOnlyList<EditOption>?)GetValue(EditsProperty);
        set => SetValue(EditsProperty, value);
    }

    public string Subject
    {
        get => (string)GetValue(SubjectProperty);
        set => SetValue(SubjectProperty, value);
    }

    private static void OnEditsChanged(DependencyObject view, DependencyPropertyChangedEventArgs change)
    {
        var before = change.OldValue as IReadOnlyList<EditOption> ?? [];
        var after = change.NewValue as IReadOnlyList<EditOption> ?? [];
        if (!before.SequenceEqual(after))
        {
            ((EditBar)view).Update();
        }
    }

    private void Update()
    {
        var edits = Edits ?? [];
        Visibility = edits.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        var primary = edits.Where(option => option.IsPrimary).ToList();
        var others = edits.Where(option => !option.IsPrimary).ToList();
        while (primaryButtons.Count < primary.Count)
        {
            var button = new Button();
            button.Click += (_, _) => Chosen?.Invoke((EditOption)button.Tag);
            buttons.Children.Insert(primaryButtons.Count, button);
            primaryButtons.Add(button);
        }

        for (var index = 0; index < primary.Count; index++)
        {
            primaryButtons[index].Tag = primary[index];
            primaryButtons[index].Content = primary[index].Label;
            Identify(primaryButtons[index], "EditButton", primary[index].Label);
        }

        UpdateMenu(others);
        while (primaryButtons.Count > primary.Count)
        {
            var last = primaryButtons[^1];
            primaryButtons.Remove(last);
            PassFocusOn(last, primaryButtons.LastOrDefault() ?? (others.Count > 0 ? more : null));
            buttons.Children.Remove(last);
        }
    }

    private void UpdateMenu(List<EditOption> others)
    {
        if (others.Count == 0)
        {
            PassFocusOn(more, primaryButtons.LastOrDefault());
            buttons.Children.Remove(more);
            return;
        }

        if (!menuItems.Select(item => ((EditOption)item.Tag).IsDestructive).SequenceEqual(others.Select(option => option.IsDestructive)))
        {
            menu.Items.Clear();
            menuItems.Clear();
            foreach (var option in others)
            {
                if (option.IsDestructive && menu.Items.Count > 0)
                {
                    menu.Items.Add(new MenuFlyoutSeparator());
                }

                var item = new MenuFlyoutItem { Tag = option };
                AutomationProperties.SetAutomationId(item, "EditMenuItem");
                item.Click += (_, _) => Chosen?.Invoke((EditOption)item.Tag);
                menuItems.Add(item);
                menu.Items.Add(item);
            }
        }

        for (var index = 0; index < others.Count; index++)
        {
            menuItems[index].Tag = others[index];
            menuItems[index].Text = others[index].Label;
        }

        more.Flyout = menu;
        Identify(more, "MoreEditsButton", MoreLabel);
        if (!buttons.Children.Contains(more))
        {
            buttons.Children.Add(more);
        }
    }

    private void PassFocusOn(Button leaving, Button? next)
    {
        if (leaving.FocusState == FocusState.Unfocused || XamlRoot is null)
        {
            return;
        }

        var target = next ?? FocusManager.FindNextElement(
            FocusNavigationDirection.Previous, new FindNextElementOptions { SearchRoot = XamlRoot.Content }) as Control;
        target?.Focus(leaving.FocusState);
    }

    private void Identify(Button button, string id, string label)
    {
        AutomationProperties.SetAutomationId(button, id);
        AutomationProperties.SetName(button, Subject.Length == 0 ? label : $"{label}, {Subject}");
    }
}
