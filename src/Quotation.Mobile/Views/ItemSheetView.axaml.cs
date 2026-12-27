using Avalonia.Controls;
using Avalonia.Input;

namespace Quotation.Mobile.Views;

public partial class ItemSheetView : UserControl
{
    public ItemSheetView()
    {
        InitializeComponent();
        // A tapped number is selected: typing replaces it.
        foreach (var box in new[] { QuantityBox, RateBox, DiscountBox })
            box.GotFocus += (_, _) => Avalonia.Threading.Dispatcher.UIThread.Post(box.SelectAll);
    }
}
