using CommunityToolkit.Mvvm.ComponentModel;
using Cupcake.Core.Navigation;

namespace Cupcake.App.ViewModels;

public sealed partial class SectionViewModel(AppSection section) : ObservableObject
{
    public string Title { get; } = section.Label();
}
