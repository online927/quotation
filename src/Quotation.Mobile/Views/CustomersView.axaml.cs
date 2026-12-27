using Avalonia.Controls;
using Quotation.Desktop.Services;

namespace Quotation.Mobile.Views;

public partial class CustomersView : UserControl
{
    public CustomersView()
    {
        InitializeComponent();
        FirstRows.Watch(this, CustomerList, 16); // as AN-10
        StarMotion.Watch(this);
    }
}
