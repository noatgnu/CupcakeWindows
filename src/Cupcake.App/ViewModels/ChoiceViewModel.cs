using CommunityToolkit.Mvvm.ComponentModel;

namespace Cupcake.App.ViewModels;

public sealed partial class ChoiceViewModel(string key, string label, IReadOnlyList<string> options, int selected, Action changed) : ObservableObject
{
    public string Key { get; } = key;

    public string Label { get; } = label;

    public IReadOnlyList<string> Options { get; } = [.. options];

    public bool IsToggle => Options.Count == 0;

    public bool IsPicker => !IsToggle;

    public int Selected
    {
        get;
        set
        {
            if (value >= 0 && SetProperty(ref field, value))
            {
                changed();
            }
        }
    } = selected;

    public bool IsOn
    {
        get => Selected != 0;
        set => Selected = value ? 1 : 0;
    }
}
