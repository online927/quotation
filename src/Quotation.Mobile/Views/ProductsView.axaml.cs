using Avalonia.Controls;
using Quotation.Desktop.Services;

namespace Quotation.Mobile.Views;

public partial class ProductsView : UserControl
{
    public ProductsView()
    {
        InitializeComponent();
        FirstRows.Watch(this, ProductList, 16); // as AN-10
        StarMotion.Watch(this);
    }
}
