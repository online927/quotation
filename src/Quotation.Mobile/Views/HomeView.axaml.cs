using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Quotation.Desktop.Services;
using Quotation.Mobile.ViewModels;

namespace Quotation.Mobile.Views;

public partial class HomeView : UserControl
{
    public HomeView()
    {
        InitializeComponent();
        DataContextChanged += (_, _) =>
        {
            if (DataContext is not HomeViewModel vm) return;
            // As AN-8: the four numbers count up once, when they are first there (not on refresh or on coming back)
            if (vm.Data is null) vm.PropertyChanged += Counted;
        };
    }

    private void Counted(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(HomeViewModel.Data) || sender is not HomeViewModel { Data: not null } vm) return;
        vm.PropertyChanged -= Counted;
        Dispatcher.UIThread.Post(() =>
        {
            foreach (var number in Tiles.GetVisualDescendants().OfType<MotionText>()) number.CountUp();
        }, DispatcherPriority.Normal);
    }

    // The festival greeting follows the look on the screen (it can come on after the page opened)
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        ThemeService.ColoursChanged += OnLookChanged;
        OnLookChanged();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        ThemeService.ColoursChanged -= OnLookChanged;
        base.OnDetachedFromVisualTree(e);
    }

    private void OnLookChanged() => (DataContext as HomeViewModel)?.FestivalChanged();
}
