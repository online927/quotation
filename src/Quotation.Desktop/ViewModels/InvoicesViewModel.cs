using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Quotation.ApiClient;
using Quotation.Contracts;
using Quotation.Desktop.Services;

namespace Quotation.Desktop.ViewModels;

/// <summary>
/// Round 44 (TI-1): the Invoices page (administrator switch, off at first). One search box finds Tally sales invoices by
/// PO / buyer's order no., references, invoice no., party, item or amount over 1, 3 (default), 6 or 12 months. Tally is
/// read only when Search or Enter is pressed (never while typing), and the server keeps what it read for 5 minutes.
/// </summary>
public sealed partial class InvoicesViewModel : ViewModelBase, ITitledPage
{
    private readonly AppSession _session;
    private readonly INavigator _navigator;

    public InvoicesViewModel(AppSession session, INavigator navigator)
    {
        _session = session;
        _navigator = navigator;
    }

    public string Title => "Invoices";
    [ObservableProperty] private string _query = "";
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Months1), nameof(Months3), nameof(Months6), nameof(Months12))]
    private int _months = 3;
    public bool Months1 { get => Months == 1; set { if (value) Months = 1; } }
    public bool Months3 { get => Months == 3; set { if (value) Months = 3; } }
    public bool Months6 { get => Months == 6; set { if (value) Months = 6; } }
    public bool Months12 { get => Months == 12; set { if (value) Months = 12; } }
    [ObservableProperty] private string _summary = "Type a PO / buyer's order no., a reference, an invoice no., a party, an item or an amount, then Search.";
    [ObservableProperty] private bool _searched;
    public ObservableCollection<InvoiceRowViewModel> Rows { get; } = [];
    public bool MakesDocuments => _session.MakesDocuments;

    [RelayCommand]
    private Task SearchAsync() => RunAsync(async () =>
    {
        var found = await _session.Api.SearchInvoicesAsync(Query.Trim(), Months);
        Rows.Clear();
        foreach (var i in found) Rows.Add(new InvoiceRowViewModel(i, Query.Trim()));
        Searched = true;
        var period = Months == 1 ? "the last month" : $"the last {Months} months";
        Summary = found.Count == 0 ? $"No invoices found in {period}."
            : $"{found.Count} invoice{(found.Count == 1 ? "" : "s")} in {period}" + (found.Count >= 200 ? " (the first 200; type more to narrow it)." : ".");
    });

    /// <summary>N10: the found invoices as an Excel file.</summary>
    [RelayCommand]
    private Task ExportExcelAsync() => RunAsync(async () =>
    {
        if (!Searched) await SearchAsync();
        IReadOnlyList<string> headers = ["Invoice No.", "Date", "Party", "Buyer's Order No.", "Order date", "Reference", "Other references", "Amount"];
        var rows = Rows.Select(r => (IReadOnlyList<string>)[r.Number, r.Date, r.Party, r.Invoice.OrderNo, r.OrderDate, r.Invoice.Reference,
            r.Invoice.OtherRef, r.Invoice.Amount.ToString("0.00", CultureInfo.InvariantCulture)]).ToList();
        await ExcelExport.SaveAsync(_session, _navigator, "Invoices", headers, rows);
    });

    [RelayCommand]
    private void ToggleItems(InvoiceRowViewModel? row)
    {
        if (row is not null) row.IsOpen = !row.IsOpen;
    }

    [RelayCommand]
    private void OpenQuotation(InvoiceRowViewModel? row)
    {
        if (row?.Invoice.QuotationId is { } id) _navigator.OpenQuotation(id);
    }

    [RelayCommand]
    private void CopyToNewQuotation(InvoiceRowViewModel? row)
    {
        if (row is null || !MakesDocuments) return;
        if (row.Invoice.CustomerId is not { } customer)
        {
            ErrorMessage = $"{row.Invoice.Party} is not a customer in the app's list from Tally (sync with F9 first).";
            return;
        }
        var i = row.Invoice;
        _navigator.NewQuotationFromInvoice(customer, new TallyInvoiceDto(i.Number, i.Date, "Sales", i.Amount, i.Lines), row.UseTodayRate);
    }

    [RelayCommand]
    private Task PdfAsync(InvoiceRowViewModel? row) => RunAsync(async () =>
    {
        if (row is null) return;
        var bytes = await _session.Api.InvoicePdfAsync(row.Invoice.Number, row.Invoice.Date, Months);
        _session.Documents.SaveAndOpen(bytes, "Invoice " + string.Concat(row.Invoice.Number.Select(c => "\\/:*?\"<>|".Contains(c) ? '-' : c)) + ".pdf");
    });
}

/// <summary>One invoice on the Invoices page; Items opens its lines.</summary>
public sealed partial class InvoiceRowViewModel(InvoiceFoundDto invoice, string query) : ObservableObject
{
    private static readonly CultureInfo India = CultureInfo.GetCultureInfo("en-IN");
    public InvoiceFoundDto Invoice { get; } = invoice;
    [ObservableProperty] private bool _isOpen;
    /// <summary>Copy at today's rate (true) or the invoice's rate.</summary>
    [ObservableProperty] private bool _useTodayRate = true;
    public string Number => Invoice.Number;
    public string Date => Invoice.Date.ToString("dd-MMM-yyyy", CultureInfo.InvariantCulture);
    public string Party => Invoice.Party;
    public string OrderNo => Invoice.OrderNo.Length > 0 ? Invoice.OrderNo : "—";
    public string OrderDate => Invoice.OrderDate?.ToString("dd-MMM-yyyy", CultureInfo.InvariantCulture) ?? "";
    public string Amount => "₹ " + Invoice.Amount.ToString("N2", India);
    public string Refs => string.Join(" · ", new[] { Invoice.Reference, Invoice.OtherRef }.Where(r => r.Length > 0));
    public bool HasRefs => Refs.Length > 0;
    /// <summary>The typed text is inside the order no. / number / party / references: shown with a yellow mark.</summary>
    public bool OrderMatched => Hit(Invoice.OrderNo);
    public bool NumberMatched => Hit(Invoice.Number);
    public bool PartyMatched => Hit(Invoice.Party);
    public bool RefsMatched => Hit(Refs);
    public bool HasQuotation => Invoice.QuotationId is not null;
    public string QuotationText => Invoice.QuotationNumber is { } n ? "Open matching quotation " + n : "";
    public IReadOnlyList<string> ItemLines { get; } = invoice.Lines.Select((l, n) =>
        $"{n + 1}.  {l.ItemName}   {l.Quantity:0.###} {l.Unit}  ×  ₹ {l.InvoiceRate.ToString("N2", India)}  =  ₹ {(l.Quantity * l.InvoiceRate).ToString("N2", India)}").ToList();

    private bool Hit(string field)
    {
        if (query.Length == 0 || field.Length == 0) return false;
        static string Plain(string s) => new(s.Where(char.IsLetterOrDigit).Select(char.ToLowerInvariant).ToArray());
        return query.Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Any(w => field.Contains(w, StringComparison.OrdinalIgnoreCase) || (Plain(w).Length > 1 && Plain(field).Contains(Plain(w), StringComparison.Ordinal)));
    }
}
