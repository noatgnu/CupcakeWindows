using Cupcake.App.ViewModels;
using Microsoft.UI.Xaml.Controls;

namespace Cupcake.App.Views;

public sealed partial class SampleCountView : UserControl
{
    public SampleCountView(SampleCountViewModel viewModel)
    {
        ViewModel = viewModel;
        InitializeComponent();
    }

    public SampleCountViewModel ViewModel { get; }
}
