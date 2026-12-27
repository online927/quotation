using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;

namespace Quotation.Mobile.Views;

public partial class PickItemsView : UserControl
{
    public PickItemsView() => InitializeComponent();

    protected override void OnLoaded(RoutedEventArgs e)
    {
        base.OnLoaded(e);
        SearchBox.Focus(NavigationMethod.Tab);
    }
}
