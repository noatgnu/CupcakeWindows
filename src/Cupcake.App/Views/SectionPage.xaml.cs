using Cupcake.App.ViewModels;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;

namespace Cupcake.App.Views;

public sealed partial class SectionPage : Page
{
    public SectionPage()
    {
        InitializeComponent();
    }

    public SectionViewModel? ViewModel { get; private set; }

    protected override void OnNavigatedTo(NavigationEventArgs e)
    {
        base.OnNavigatedTo(e);
        ViewModel = (SectionViewModel)e.Parameter;
        Bindings.Update();
    }
}
