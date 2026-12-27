using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Quotation.Desktop.Services;
using Quotation.Mobile.ViewModels;

namespace Quotation.Mobile.Views;

public partial class PickCustomerView : UserControl
{
    public PickCustomerView() => InitializeComponent();

    protected override void OnLoaded(RoutedEventArgs e)
    {
        base.OnLoaded(e);
        SearchBox.Focus(NavigationMethod.Tab);
    }

    /// <summary>As QA-6: remembers where the name was tapped (Click comes before the command).</summary>
    private void OnChosen(object? sender, RoutedEventArgs e)
    {
        if (!Motion.On || sender is not Button b || DataContext is not PickCustomerViewModel vm || this.FindAncestorOfType<MainView>() is not { } main) return;
        if (b.GetVisualDescendants().OfType<TextBlock>().FirstOrDefault(t => t.Name == "PickName") is { } name) vm.TappedAt = Ghost.RectOn(name, main);
    }
}
