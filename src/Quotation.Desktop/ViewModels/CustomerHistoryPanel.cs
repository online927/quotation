using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Quotation.Contracts;
using Quotation.Core.Calculation;
using Quotation.Desktop.Services;

namespace Quotation.Desktop.ViewModels;

/// <summary>
/// CC-1 / RM-2: the customer's history card (the quotation page's ⓘ, and "Customer history" on a list row): this app's own
/// quotations and follow-ups for one customer.
/// </summary>
public sealed partial class CustomerHistoryPanel(AppSession session, INavigator navigator) : ObservableObject
{
    [ObservableProperty] private bool _isOpen;
    [ObservableProperty] private bool _loading;
    [ObservableProperty] private string? _error;
    [ObservableProperty] private CustomerHistoryDto? _history;
    /// <summary>The quotation shown behind the card (its own number does not open again).</summary>
    public Guid? CurrentQuotation { get; set; }

    public bool HasHistory => History is not null;
    public IReadOnlyList<HistoryRow> Rows => History?.Recent.Select(r => new HistoryRow(r)).ToList() ?? [];
    public bool HasRows => History?.Recent.Count > 0;
    public string YearCaption => History is null ? "" : $"quotations ({History.YearLabel})";
    public string QuotedText => History is null ? "" : "₹ " + IndianFormat.Amount(Math.Round(History.QuotedValue), 0);
    public string WonText => History is null ? "" : History.Won == 0 ? "0" : $"{History.Won} · ₹ {IndianFormat.Amount(Math.Round(History.WonValue), 0)}";
    public string WinRateText => History?.WinRate is { } rate ? $"{rate} %" : "—";
    public string Often => History is null ? "" : string.Join("   ·   ", History.Often.Select(o => $"{o.Name} ×{o.Count}"));
    public string PlaceText
    {
        get
        {
            if (History is not { } h) return "";
            var parts = new List<string>();
            var place = string.Join(", ", new[] { h.City, h.StateName }.Where(p => p.Length > 0));
            if (place.Length > 0) parts.Add(place);
            if (h.Gstin.Length > 0) parts.Add("GSTIN " + h.Gstin);
            if (h.LastContactUtc is { } at)
            {
                var days = (DateTime.Today - at.ToLocalTime().Date).Days;
                var when = days <= 0 ? "today" : days == 1 ? "yesterday" : $"{days} days ago";
                var how = h.LastContactKind switch { "Email" => "e-mail", "Done" => "follow-up", { } k => k, _ => "" };
                parts.Add($"Last contacted {when} ({how}{(string.IsNullOrEmpty(h.LastContactBy) ? "" : ", " + h.LastContactBy)})");
            }
            return string.Join(" · ", parts);
        }
    }

    partial void OnHistoryChanged(CustomerHistoryDto? value)
    {
        foreach (var name in new[] { nameof(HasHistory), nameof(Rows), nameof(HasRows), nameof(YearCaption), nameof(QuotedText), nameof(WonText),
                     nameof(WinRateText), nameof(Often), nameof(PlaceText) })
            OnPropertyChanged(name);
    }

    /// <summary>Opens the card for this customer and reads the history.</summary>
    public async Task OpenAsync(int customerId)
    {
        IsOpen = true;
        Error = null;
        if (History?.CustomerId != customerId) History = null;
        Loading = History is null;
        try
        {
            History = await session.Api.CustomerHistoryAsync(customerId);
        }
        catch (Exception ex) when (ex is Quotation.ApiClient.ApiException or HttpRequestException or TaskCanceledException)
        {
            Error = "The history could not be read: " + ex.Message;
        }
        finally
        {
            Loading = false;
        }
    }

    [RelayCommand]
    private void Close() => IsOpen = false;

    [RelayCommand]
    private void OpenQuotation(Guid id)
    {
        IsOpen = false;
        if (id == CurrentQuotation) return;
        navigator.OpenQuotation(id);
    }

    [RelayCommand]
    private void OpenList()
    {
        IsOpen = false;
        if (History?.Name is { Length: > 0 } name) navigator.OpenHistory(name);
    }
}
