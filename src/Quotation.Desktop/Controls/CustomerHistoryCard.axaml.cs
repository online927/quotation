using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Markup.Xaml;
using Quotation.Desktop.ViewModels;

namespace Quotation.Desktop.Controls;

/// <summary>CC-1 / RM-2: the customer's history card over the page (see <see cref="CustomerHistoryPanel"/>).</summary>
public partial class CustomerHistoryCard : UserControl
{
    public static readonly StyledProperty<Thickness> CardMarginProperty =
        AvaloniaProperty.Register<CustomerHistoryCard, Thickness>(nameof(CardMargin), new Thickness(40, 96, 0, 0));

    /// <summary>Where the card sits on the page (under the customer's name on the quotation page).</summary>
    public Thickness CardMargin
    {
        get => GetValue(CardMarginProperty);
        set => SetValue(CardMarginProperty, value);
    }

    public CustomerHistoryCard() => AvaloniaXamlLoader.Load(this);

    /// <summary>A click outside the card closes it.</summary>
    private void OnBackdrop(object? sender, PointerPressedEventArgs e)
    {
        if (DataContext is CustomerHistoryPanel { IsOpen: true } panel) panel.IsOpen = false;
    }

    /// <summary>A click on the card itself keeps it open.</summary>
    private void OnCardPressed(object? sender, PointerPressedEventArgs e) => e.Handled = true;
}
