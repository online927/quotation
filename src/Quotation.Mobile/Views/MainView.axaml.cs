using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Quotation.Desktop.Services;
using Quotation.Mobile.ViewModels;

namespace Quotation.Mobile.Views;

public partial class MainView : UserControl
{
    private MainViewModel? _vm;
    private RadioButton? _chosen;

    public MainView()
    {
        InitializeComponent();
        DataContextChanged += (_, _) =>
        {
            if (_vm is not null) _vm.PropertyChanged -= OnChanged;
            _vm = DataContext as MainViewModel;
            if (_vm is not null) _vm.PropertyChanged += OnChanged;
        };
    }

    // ------------------------------------------------------------------ MP-1 (Round 56)

    private void OnChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(MainViewModel.Tab)) Dispatcher.UIThread.Post(GlideMenu, DispatcherPriority.Normal);
        // As LA-6: signed in, the page rises and the menu comes from below
        if (e.PropertyName == nameof(MainViewModel.IsSignedIn) && _vm?.IsSignedIn == true)
            Dispatcher.UIThread.Post(() =>
            {
                UpdateLayout();
                GlideMenu(); // remembers the first tab
                SignInMotion.AppOpens(this, null, null, PageHost, BottomBar);
            }, DispatcherPriority.Normal);
    }

    /// <summary>As AN-9: the highlight of the bottom menu glides to the tab tapped.</summary>
    private void GlideMenu()
    {
        var chosen = BottomMenu.Children.OfType<RadioButton>().FirstOrDefault(b => b.IsChecked == true);
        if (chosen is null) return;
        var before = _chosen;
        _chosen = chosen;
        if (before is null || before == chosen || !BottomBar.IsEffectivelyVisible) return;
        if (PillSlide.PartOf(before) is { } from && PillSlide.PartOf(chosen) is { } to) PillSlide.Glide(BottomMenu, from, to, Spring.Menu);
    }

    /// <summary>A tap beside the item's panel closes it (the changes count already).</summary>
    private void OnSheetBackPressed(object? sender, PointerPressedEventArgs e)
    {
        if (e.Source == SheetPanel) _vm?.Page?.GoBackInside();
    }

    /// <summary>The phone's Back button: the page before (on a bottom-menu page, Home; on Home the phone closes the app).</summary>
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        if (TopLevel.GetTopLevel(this) is { } top) top.BackRequested += OnBackRequested;
        Quotation.Desktop.Services.ThemeService.ColoursChanged += OnThemeColoursChanged;
        OnThemeColoursChanged();
    }

    /// <summary>The Tally theme changes more than colours (PhoneStyles.axaml, ".tally"): square boxes, dark heading bars, yellow choices.</summary>
    private void OnThemeColoursChanged() =>
        Classes.Set("tally", Quotation.Desktop.Services.ThemeService.Shown == Quotation.Contracts.AppTheme.Tally);

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        if (TopLevel.GetTopLevel(this) is { } top) top.BackRequested -= OnBackRequested;
        Quotation.Desktop.Services.ThemeService.ColoursChanged -= OnThemeColoursChanged;
        base.OnDetachedFromVisualTree(e);
    }

    private void OnBackRequested(object? sender, RoutedEventArgs e)
    {
        if (DataContext is MainViewModel vm && vm.GoBack()) e.Handled = true;
    }
}
