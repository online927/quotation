using Avalonia.Controls;
using Quotation.Desktop.Services;

namespace Quotation.Mobile.Views;

public partial class ProductsView : UserControl
{
    public ProductsView()
    {
        InitializeComponent();
        StarMotion.Watch(this);
    }
}
