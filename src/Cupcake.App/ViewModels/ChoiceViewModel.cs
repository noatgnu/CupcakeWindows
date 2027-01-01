using CommunityToolkit.Mvvm.ComponentModel;
using Cupcake.Core.Browsing;

namespace Cupcake.App.ViewModels;

public sealed partial class ChoiceViewModel(DetailChoice choice, string text, Action<ChoiceViewModel> changed) : ObservableObject
{
    public string Key { get; } = choice.Key;

    public string Label { get; } = choice.Label;

    public IReadOnlyList<string> Options { get; } = [.. choice.Options];

    public bool IsToggle { get; } = choice.IsToggle;

    public bool IsText { get; } = choice.IsText;

    public bool IsPicker => !IsToggle && !IsText;

    public int Selected
    {
        get;
        set
        {
            if (value >= 0 && SetProperty(ref field, value))
            {
                changed(this);
            }
        }
    } = choice.Selected;

    public string Text
    {
        get;
        set
        {
            if (SetProperty(ref field, value))
            {
                changed(this);
            }
        }
    } = text;

    public bool IsOn
    {
        get => Selected != 0;
        set => Selected = value ? 1 : 0;
    }

    public bool Shows(DetailChoice choice) =>
        Key == choice.Key && IsText == choice.IsText && Label == choice.Label && Options.SequenceEqual(choice.Options)
            && (IsText || Selected == choice.Selected);
}
