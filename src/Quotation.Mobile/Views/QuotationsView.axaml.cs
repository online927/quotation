using Avalonia.Controls;
using Quotation.Desktop.Services;

namespace Quotation.Mobile.Views;

public partial class QuotationsView : UserControl
{
    public QuotationsView()
    {
        InitializeComponent();
        FirstRows.Watch(this, QuotationList, 16); // as AN-10
    }
}
