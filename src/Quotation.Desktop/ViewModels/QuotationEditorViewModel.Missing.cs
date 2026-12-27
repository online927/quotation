using CommunityToolkit.Mvvm.ComponentModel;
using Quotation.Contracts;

namespace Quotation.Desktop.ViewModels;

/// <summary>QA-4 (Round 56): Save / Approve with something missing shows the box itself; the messages below stay as they are.</summary>
public sealed partial class QuotationEditorViewModel
{
    /// <summary>"Customer", "Product", "Quantity" or "Line" (then <see cref="MissingLine"/>); null: nothing.</summary>
    public string? MissingBox { get; private set; }
    public QuotationLineViewModel? MissingLine { get; private set; }

    /// <summary>The small red text beside the box.</summary>
    [ObservableProperty] private string? _customerMissing;
    [ObservableProperty] private string? _entryMissing;

    private void Miss(string box, string text, QuotationLineViewModel? line = null)
    {
        MissingBox = box;
        MissingLine = line;
        CustomerMissing = box == "Customer" ? text : null;
        EntryMissing = box is "Product" or "Quantity" ? text : null;
        Tell(Moments.Missing);
    }

    private void ClearMissing()
    {
        MissingBox = null;
        MissingLine = null;
        CustomerMissing = EntryMissing = null;
    }

    /// <summary>The first thing the server's check found, as a box on this page.</summary>
    private void ShowMissing()
    {
        if (CustomerId is null || BuyerName.Trim().Length == 0) Miss("Customer", "Select a customer");
        else if (Lines.Count == 0) Miss("Product", "Add at least one product");
        else if (Lines.FirstOrDefault(l => l.Quantity <= 0 || l.Rate <= 0 || l.ProductId is null || l.GstRate is null) is { } line) Miss("Line", "", line);
    }

    partial void OnEntryProductChanged(ProductSummaryDto? oldValue, ProductSummaryDto? newValue)
    {
        if (newValue is not null) EntryMissing = null;
    }

    partial void OnEntryQuantityChanged(decimal? oldValue, decimal? newValue)
    {
        if (newValue > 0 && MissingBox == "Quantity") EntryMissing = null;
    }
}
