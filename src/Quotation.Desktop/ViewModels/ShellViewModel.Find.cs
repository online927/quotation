using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Quotation.Contracts;

namespace Quotation.Desktop.ViewModels;

/// <summary>Round 44 (N7): one line of the Ctrl+K box.</summary>
public sealed partial class FindItem(string kind, string title, string detail, Action open, Action? alternate = null) : ObservableObject
{
    public string Kind { get; } = kind;
    public string Title { get; } = title;
    public string Detail { get; } = detail;
    public Action Open { get; } = open;
    /// <summary>Alt+Enter on a customer: a new quotation for them.</summary>
    public Action? Alternate { get; } = alternate;
    public bool HasDetail => Detail.Length > 0;
    [ObservableProperty] private bool _isHighlighted;
}

public sealed partial class ShellViewModel
{
    /// <summary>PM-1: the preview with sample data ("test" on the sign-in screen).</summary>
    public bool IsPreview => _session.IsPreview;

    /// <summary>PM-1: Exit — back to the sign-in screen (and the real server).</summary>
    [RelayCommand]
    private void ExitPreview()
    {
        _session.EndPreview();
        _onLogout();
    }

    /// <summary>N7: Ctrl+K (⌘K) — one box for customers, quotations, pages and actions, anywhere in the app.</summary>
    [ObservableProperty] private bool _isFindOpen;
    [ObservableProperty] private string _findText = "";
    public ObservableCollection<FindItem> FindItems { get; } = [];
    private int _findIndex;
    private CancellationTokenSource? _findCts;

    [RelayCommand]
    public void OpenFind()
    {
        if (PendingPrompt is not null) return;
        FindText = "";
        IsFindOpen = true;
        _ = RefreshFindAsync();
    }

    [RelayCommand]
    public void CloseFind()
    {
        IsFindOpen = false;
        _findCts?.Cancel();
    }

    partial void OnFindTextChanged(string value) => _ = RefreshFindAsync();

    private async Task RefreshFindAsync()
    {
        _findCts?.Cancel();
        var cts = _findCts = new CancellationTokenSource();
        var text = FindText.Trim();
        var items = new List<FindItem>();
        // Pages and actions first when they match (all of them when nothing is typed).
        foreach (var n in NavItems.Where(n => text.Length == 0 || n.Title.Contains(text, StringComparison.OrdinalIgnoreCase)).Take(text.Length == 0 ? 6 : 4))
        {
            var key = n.Key;
            items.Add(new FindItem("Page", n.Title, "", () => Navigate(key)));
        }
        if (text.Length > 0)
            items.Add(new FindItem("Search", $"Search history for “{text}”", "", () =>
                _ = OpenAsync("history", () => new QuotationListViewModel(_session, this, QuotationListPreset.History, text))));
        Show(items);
        if (text.Length < 2) return;
        try
        {
            await Task.Delay(150, cts.Token);
            var found = await _session.Api.FindAsync(text, cts.Token);
            if (cts.IsCancellationRequested) return;
            var more = new List<FindItem>();
            foreach (var c in found.Customers)
            {
                var customer = c;
                more.Add(new FindItem("Customer", c.Name, string.Join(" · ", new[] { c.StateName, c.Gstin }.Where(s => s.Length > 0)),
                    () => OpenCustomer(customer.Name),
                    _session.MakesDocuments ? () => NewQuotationFor(customer.Id) : null));
            }
            foreach (var d in found.Documents)
            {
                var id = d.Id;
                var kind = d.DocType == Core.Domain.DocumentType.ProformaInvoice ? "Proforma" : "Quotation";
                var state = d.Status.ToString() + (d.Outcome != Core.Domain.QuotationOutcome.Open ? " · " + d.Outcome
                    : d.FollowUpDate is { } f ? " · follow up " + f.ToString("dd-MMM", CultureInfo.InvariantCulture) : "");
                more.Add(new FindItem(kind, $"{d.Number ?? "(draft)"} · {d.CustomerName}",
                    $"{d.Date:dd-MMM-yyyy} · {d.TotalText} · {state}", () => OpenQuotation(id)));
            }
            Show([.. more, .. items]);
        }
        catch (OperationCanceledException) { }
        catch (Exception) { /* not reachable / older server: pages and actions only */ }
    }

    private void Show(List<FindItem> items)
    {
        FindItems.Clear();
        foreach (var i in items) FindItems.Add(i);
        _findIndex = 0;
        Highlight();
    }

    private void Highlight()
    {
        for (var i = 0; i < FindItems.Count; i++) FindItems[i].IsHighlighted = i == _findIndex;
    }

    public void MoveFind(int step)
    {
        if (FindItems.Count == 0) return;
        _findIndex = (_findIndex + step + FindItems.Count) % FindItems.Count;
        Highlight();
    }

    /// <summary>Enter (or a click): opens the highlighted line; Alt+Enter on a customer: a new quotation for them.</summary>
    public void ChooseFind(bool alternate = false, FindItem? item = null)
    {
        item ??= _findIndex < FindItems.Count ? FindItems[_findIndex] : null;
        if (item is null) return;
        CloseFind();
        if (alternate && item.Alternate is { } alt) alt();
        else item.Open();
    }

    [RelayCommand]
    private void PickFind(FindItem? item) => ChooseFind(item: item);

    private void OpenCustomer(string name)
    {
        Navigate("customers");
        if (CurrentPage is CustomersViewModel customers) customers.Query = name;
    }

    private void NewQuotationFor(int customerId)
    {
        Navigate("new");
        if (CurrentPage is QuotationEditorViewModel editor) _ = editor.SelectCustomerAsync(customerId);
    }
}
