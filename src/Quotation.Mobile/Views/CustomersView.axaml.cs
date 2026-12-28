using Avalonia.Controls;
using Quotation.Desktop.Services;

namespace Quotation.Mobile.Views;

public partial class CustomersView : UserControl
{
    public CustomersView()
    {
        InitializeComponent();
        StarMotion.Watch(this);
    }
}
