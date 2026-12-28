using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Quotation.Contracts;
using Quotation.Core.Calculation;
using Quotation.Core.Domain;
using Quotation.Desktop.Services;

namespace Quotation.Desktop.ViewModels;

public enum QuotationListPreset
{
    Drafts,
    Today,
    History,
    Proforma,
    /// <summary>Approved quotations whose follow-up date has come (Won / Lost tracking on).</summary>
    FollowUp,
}

public sealed record OutcomeFilter(string Label, QuotationOutcome? Outcome)
{
    public override string ToString() => Label;
}

/// <summary>QH-1 (Round 48): one choice of the Month button in Quotation History (Year 0 = All months).</summary>
public sealed record HistoryMonth(int Year, int Month, int Count)
{
    public static readonly HistoryMonth All = new(0, 0, 0);
    public bool IsAll => Year == 0;
    public string Label => IsAll ? "All months" : new DateTime(Year, Month, 1).ToString("MMMM yyyy", System.Globalization.CultureInfo.InvariantCulture);
    public string CountText => IsAll ? "" : Count.ToString(System.Globalization.CultureInfo.InvariantCulture);
    public DateOnly From => new(Year, Month, 1);
    public DateOnly To => From.AddMonths(1).AddDays(-1);
    public override string ToString() => Label;
}

public sealed record DocTypeFilter(string Label, DocumentType? Type)
{
    public override string ToString() => Label;
}

public sealed class QuotationRow(QuotationSummaryDto s)
{
    public QuotationSummaryDto Summary { get; } = s;
    /// <summary>This user may change it (always, unless "users change only their own" is on and someone else made it).</summary>
    public bool Mine { get; init; } = true;
    /// <summary>Duplicate shows for those who make quotations, on their own documents.</summary>
    public bool CanDuplicate { get; init; } = true;
    public Guid Id => Summary.Id;
    public string Number => Summary.Number ?? "(not numbered)";
    public bool IsProforma => Summary.DocType == DocumentType.ProformaInvoice;
    public string Type => IsProforma ? "Proforma" : "Quotation";
    public string Date => Summary.Date.ToString("dd-MMM-yyyy");
    public string Customer => Summary.CustomerName;
    public string Item => Summary.LineCount > 1 ? $"{Summary.FirstItem} (+{Summary.LineCount - 1} more)" : Summary.FirstItem;
    /// <summary>"31,200.00", or "$ 390.00" for a USD quotation (Round 36).</summary>
    public string Total => Summary.IsUsd ? Summary.TotalText : IndianFormat.Amount(Summary.GrandTotal);
    public string Status => Summary.Status == QuotationStatus.PendingReview ? "Pending review" : Summary.Status.ToString();
    public bool IsFinal => Summary.Status is QuotationStatus.Approved or QuotationStatus.Generated;
    public bool IsPending => Summary.Status == QuotationStatus.PendingReview;
    public bool IsCancelled => Summary.Status == QuotationStatus.Cancelled;
    public string Source => Summary.Source.ToString();
    public string CreatedBy => Summary.CreatedBy;
    /// <summary>Won / Lost / Follow up dd-MMM (only approved quotations, when tracking is on).</summary>
    public string Outcome => Summary.DocType != DocumentType.Quotation || !IsFinal ? ""
        : Summary.Outcome switch
        {
            QuotationOutcome.Won => "Won",
            QuotationOutcome.Lost => "Lost",
            _ => Summary.FollowUpDate is { } d ? "Open · " + d.ToString("dd-MMM") : "Open",
        };
    public bool IsWon => Summary.Outcome == QuotationOutcome.Won;
    public bool IsLost => Summary.Outcome == QuotationOutcome.Lost;

    // Round 39 (Z8): internal notes (only while Settings → Features "Notes" is on; never printed)
    public bool HasNotes => Summary.NoteCount > 0;
    public string NoteCountText => Summary.NoteCount > 0 ? "📝 " + Summary.NoteCount : "";
    public string? LatestNote => Summary.LatestNote.Length > 0 ? Summary.LatestNote : null;
    /// <summary>The newest note under the customer (To Follow Up list).</summary>
    public string NoteLine => Summary.LatestNote.Length > 0 ? "📝 " + OneLine(Summary.LatestNote) : "";
    public bool ShowNoteLine { get; init; }

    private static string OneLine(string text)
    {
        var line = text.Replace('\r', ' ').Replace('\n', ' ').Trim();
        return line.Length <= 90 ? line : line[..90] + "…";
    }
}

/// <summary>Drafts, today's quotations, proforma invoices and full history with search (number, customer, GSTIN, item, reference).</summary>
public sealed partial class QuotationListViewModel : ViewModelBase, ITitledPage, IReturnablePage
{
    private readonly AppSession _session;
    private readonly INavigator _navigator;
    private readonly Debouncer _debounce = new(TimeSpan.FromMilliseconds(250));

    [ObservableProperty] private string _query = "";
    [ObservableProperty] private QuotationRow? _selected;
    [ObservableProperty] private string _summary = "";
    [ObservableProperty] private DocTypeFilter _typeFilter;
    [ObservableProperty] private OutcomeFilter _outcomeFilter = OutcomeFilters[0];
    /// <summary>Round 39 (K4): Quotation History shows only this day's documents (F2 opens its calendar); null = all.</summary>
    [ObservableProperty] private DateTime? _dateFilter;
    public bool ShowDateFilter => Preset == QuotationListPreset.History;
    /// <summary>Round 39 (Z8): the 📝 column shows (internal notes switched on).</summary>
    [ObservableProperty] private bool _notesOn;
    /// <summary>Won / Lost tracking switched on by an administrator (Settings > Quotation).</summary>
    [ObservableProperty] private bool _trackOutcomes;

    public static IReadOnlyList<OutcomeFilter> OutcomeFilters { get; } =
    [
        new("Any outcome", null),
        new("Open", QuotationOutcome.Open),
        new("Won", QuotationOutcome.Won),
        new("Lost", QuotationOutcome.Lost),
    ];
    public bool ShowOutcomeFilter => TrackOutcomes && Preset == QuotationListPreset.History;
    /// <summary>W5: a WhatsApp button on each row of the To Follow Up list (Won / Lost and WhatsApp switched on).</summary>
    [ObservableProperty] private bool _showFollowUpWhatsApp;
    /// <summary>Room for the row buttons (Open, Duplicate, and WhatsApp in the To Follow Up list).</summary>
    public double ActionsWidth => 192 + (ShowFollowUpWhatsApp ? 40 : 0) + (ShowRowPrint ? 40 : 0) + 16;
    /// <summary>LP-1: Today's Quotations and Quotation History have no Refresh / New buttons (F5, Ctrl+N and the side menu stay) and a print button on each row.</summary>
    public bool IsTodayOrHistory => Preset is QuotationListPreset.Today or QuotationListPreset.History;
    public bool ShowRefresh => !IsTodayOrHistory;
    public bool ShowRowPrint => IsTodayOrHistory;

    /// <summary>LP-1: the row's print button: that document straight to the default printer, like Ctrl+P on the list.</summary>
    [RelayCommand]
    private Task PrintRowAsync(QuotationRow? row)
    {
        if (row is not null) Selected = row;
        return PrintSelectedAsync();
    }
    partial void OnShowFollowUpWhatsAppChanged(bool value) => OnPropertyChanged(nameof(ActionsWidth));
    partial void OnTrackOutcomesChanged(bool value) => OnPropertyChanged(nameof(ShowOutcomeFilter));

    public static IReadOnlyList<DocTypeFilter> TypeFilters { get; } =
    [
        new("All documents", null),
        new("Quotations", DocumentType.Quotation),
        new("Proforma invoices", DocumentType.ProformaInvoice),
    ];

    public QuotationListPreset Preset { get; }
    public ObservableCollection<QuotationRow> Rows { get; } = [];
    public string Title => Preset switch
    {
        QuotationListPreset.Drafts => "Draft Quotations",
        QuotationListPreset.Today => "Today's Quotations",
        QuotationListPreset.Proforma => "Proforma Invoices",
        QuotationListPreset.FollowUp => "To Follow Up",
        _ => "Quotation History",
    };
    public bool IsProformaList => Preset == QuotationListPreset.Proforma;
    /// <summary>The sidebar icon shown beside the title.</summary>
    public string IconKey => Preset switch
    {
        QuotationListPreset.Drafts => "drafts",
        QuotationListPreset.Today => "today",
        QuotationListPreset.Proforma => "proforma",
        QuotationListPreset.FollowUp => "today",
        _ => "history",
    };
    public string NewButtonText => IsProformaList ? "New Proforma Invoice" : "New Quotation";
    /// <summary>Administrators make no quotations: no New button and no Duplicate.</summary>
    public bool MakesDocuments => _session.MakesDocuments;
    public bool ShowNew => MakesDocuments && (!IsProformaList || _session.ProformaEnabled) && !IsTodayOrHistory;
    /// <summary>"All documents / Quotations / Proforma invoices" only while proforma invoices are switched on.</summary>
    public bool ShowTypeFilter => _session.ProformaEnabled;

    public QuotationListViewModel(AppSession session, INavigator navigator, QuotationListPreset preset, string? initialQuery = null)
    {
        _session = session;
        _navigator = navigator;
        Preset = preset;
        _query = initialQuery ?? "";
        _typeFilter = TypeFilters[preset == QuotationListPreset.Proforma ? 2 : 0];
        Rows.CollectionChanged += (_, _) => NotifyEmpty();
        PropertyChanged += (_, e) => { if (e.PropertyName == nameof(IsBusy)) NotifyEmpty(); };
        _ = LoadAsync();
        _ = WaitAsync();
    }

    private async Task WaitAsync()
    {
        await Task.Delay(300);
        if (_loadedOnce) return;
        _slow = true;
        NotifyEmpty();
    }

    // ---------------------------------------------------------------- empty list and loading (U5, U7)

    private bool _loadedOnce, _slow;
    /// <summary>Grey placeholder rows while the first page loads, only when that takes a while (NV-1: they flashed at every click).</summary>
    public bool ShowSkeleton => _slow && IsBusy && Rows.Count == 0 && !_loadedOnce;
    /// <summary>A friendly note instead of an empty table.</summary>
    public bool ShowEmpty => !IsBusy && Rows.Count == 0 && _loadedOnce;
    public bool ShowList => !ShowEmpty && !ShowSkeleton;
    public Avalonia.Media.Geometry? EmptyIcon => NavIcons.For(IconKey);
    public string EmptyTitle => Query.Trim().Length > 0 ? $"Nothing found for \"{Query.Trim()}\"" : Preset switch
    {
        QuotationListPreset.Drafts => "No drafts",
        QuotationListPreset.Today => "No quotations today yet",
        QuotationListPreset.Proforma => "No proforma invoices",
        QuotationListPreset.FollowUp => "Nothing to follow up",
        _ => "No quotations yet",
    };
    public string EmptyText => Query.Trim().Length > 0 ? "Try fewer words, a part number, the customer's GSTIN or the quotation number." : Preset switch
    {
        QuotationListPreset.Drafts => "Every quotation is approved. Nice work!",
        QuotationListPreset.Today => "Quotations made today appear here.",
        QuotationListPreset.Proforma => "Proforma invoices appear here once they are made.",
        QuotationListPreset.FollowUp => "Approved quotations appear here on their follow-up date.",
        _ => "Quotations appear here once they are saved.",
    };
    public IReadOnlyList<int> SkeletonRows { get; } = [1, 2, 3, 4, 5, 6, 7];

    private void NotifyEmpty()
    {
        OnPropertyChanged(nameof(ShowSkeleton));
        OnPropertyChanged(nameof(ShowEmpty));
        OnPropertyChanged(nameof(ShowList));
        OnPropertyChanged(nameof(EmptyTitle));
        OnPropertyChanged(nameof(EmptyText));
    }

    partial void OnQueryChanged(string value) => _debounce.Run(_ => LoadAsync());
    partial void OnTypeFilterChanged(DocTypeFilter value) => _ = LoadAsync();
    partial void OnOutcomeFilterChanged(OutcomeFilter value) => _ = LoadAsync();
    partial void OnDateFilterChanged(DateTime? value)
    {
        if (_settingFilters) return;
        if (value is not null && MonthFilter is { IsAll: false }) { _settingFilters = true; MonthFilter = HistoryMonth.All; _settingFilters = false; }
        _ = LoadAsync();
    }

    // ------------------------------------------------------------------ QH-1 (Round 48): Month button, "Showing 300 of N"

    private bool _settingFilters;
    public ObservableCollection<HistoryMonth> MonthChoices { get; } = [HistoryMonth.All];
    [ObservableProperty] private HistoryMonth _monthFilter = HistoryMonth.All;
    public bool ShowMonthFilter => Preset == QuotationListPreset.History;
    public bool MonthChosen => MonthFilter is { IsAll: false };

    partial void OnMonthFilterChanged(HistoryMonth value)
    {
        OnPropertyChanged(nameof(MonthChosen));
        if (_settingFilters) return;
        if (value is { IsAll: false } && DateFilter is not null) { _settingFilters = true; DateFilter = null; _settingFilters = false; }
        _ = LoadAsync();
    }

    /// <summary>How many match the search and filters (all of them, not only the ones loaded); -1 = not known (older server).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasMore), nameof(MoreText))]
    private int _totalCount = -1;
    /// <summary>How many Quotation History loads at a time (tests make it smaller).</summary>
    public static int PageSize { get; set; } = 300;
    public bool HasMore => Preset == QuotationListPreset.History && TotalCount > Rows.Count;
    public string MoreText => $"Showing {Rows.Count:#,0} of {TotalCount:#,0} quotations";
    [ObservableProperty] private bool _loadingMore;

    /// <summary>The end of the list was reached: the next 300 (or all of the rest).</summary>
    [RelayCommand]
    private Task LoadMoreAsync() => LoadMoreCoreAsync(PageSize);

    [RelayCommand]
    private Task ShowAllAsync() => LoadMoreCoreAsync(20000);

    private async Task LoadMoreCoreAsync(int take)
    {
        if (!HasMore || LoadingMore) return;
        LoadingMore = true;
        try
        {
            var (from, to) = HistoryRange();
            var page = await _session.Api.QuotationsPageAsync(Query, from, to, Rows.Count, take, TypeFilter.Type,
                ShowOutcomeFilter ? OutcomeFilter.Outcome : null);
            var known = Rows.Select(r => r.Id).ToHashSet();
            AddRows(page.Where(p => !known.Contains(p.Id)));
            if (page.Count == 0) TotalCount = Rows.Count;
            OnPropertyChanged(nameof(HasMore));
            OnPropertyChanged(nameof(MoreText));
            UpdateSummary();
        }
        catch (Exception ex) when (ex is Quotation.ApiClient.ApiException or HttpRequestException)
        {
            ErrorMessage = ex.Message;
        }
        finally
        {
            LoadingMore = false;
        }
    }

    /// <summary>Quotation History's dates: the picked day, else the picked month, else everything.</summary>
    private (DateOnly? From, DateOnly? To) HistoryRange()
    {
        if (ShowDateFilter && DateFilter is { } picked) { var d = DateOnly.FromDateTime(picked); return (d, d); }
        if (ShowMonthFilter && MonthFilter is { IsAll: false } m) return (m.From, m.To);
        return (null, null);
    }

    private async Task RefreshStatsAsync()
    {
        if (Preset != QuotationListPreset.History) { TotalCount = -1; return; }
        var (from, to) = HistoryRange();
        var stats = await _session.Api.QuotationStatsAsync(Query, from, to, TypeFilter.Type, ShowOutcomeFilter ? OutcomeFilter.Outcome : null);
        if (stats is null) { TotalCount = -1; return; }
        TotalCount = stats.Total;
        var keep = MonthFilter;
        _settingFilters = true;
        MonthChoices.Clear();
        MonthChoices.Add(HistoryMonth.All);
        foreach (var m in stats.Months) MonthChoices.Add(new HistoryMonth(m.Year, m.Month, m.Count));
        MonthFilter = keep.IsAll ? HistoryMonth.All
            : MonthChoices.FirstOrDefault(c => c.Year == keep.Year && c.Month == keep.Month) ?? keep;
        if (!MonthChoices.Contains(MonthFilter)) MonthChoices.Insert(1, MonthFilter);
        _settingFilters = false;
    }

    /// <summary>The documents of this list with the current search and filters (the first <paramref name="take"/>).</summary>
    private async Task<List<QuotationSummaryDto>> FetchAsync(int take)
    {
        var day = ShowDateFilter && DateFilter is { } picked ? DateOnly.FromDateTime(picked) : (DateOnly?)null;
        var today = DateOnly.FromDateTime(DateTime.Today);
        var type = TypeFilter.Type;
        return Preset switch
        {
            QuotationListPreset.Drafts => [
                .. await _session.Api.QuotationsAsync(Query, QuotationStatus.PendingReview, take: take, type: type),
                .. await _session.Api.QuotationsAsync(Query, QuotationStatus.Draft, take: take, type: type)],
            QuotationListPreset.Today => await _session.Api.QuotationsAsync(Query, from: today, to: today, take: take, type: type),
            QuotationListPreset.FollowUp => await _session.Api.QuotationsAsync(Query, take: take, followUpDue: true),
            _ => await _session.Api.QuotationsAsync(Query, take: take, type: type, from: HistoryRange().From ?? day, to: HistoryRange().To ?? day,
                outcome: ShowOutcomeFilter ? OutcomeFilter.Outcome : null),
        };
    }

    /// <summary>N10: every row of this list with the current search and filters, with the list's columns, as an Excel file.</summary>
    [RelayCommand]
    private Task ExportExcelAsync() => RunAsync(async () =>
    {
        var all = await FetchAsync(20000);
        var headers = new List<string> { "Number", "Type", "Date", "Customer", "Total", "Status" };
        if (TrackOutcomes) headers.Add("Outcome");
        headers.Add("By");
        var rows = all.Select(s => new QuotationRow(s)).Select(r =>
        {
            var cells = new List<string> { r.Number, r.Type, r.Date, r.Customer, r.Summary.IsUsd ? r.Total : r.Summary.GrandTotal.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture), r.Status };
            if (TrackOutcomes) cells.Add(r.Outcome);
            cells.Add(r.CreatedBy);
            return (IReadOnlyList<string>)cells;
        }).ToList();
        await ExcelExport.SaveAsync(_session, _navigator, Title, headers, rows);
    });

    [RelayCommand]
    public Task LoadAsync() => RunAsync(async () =>
    {
        var settings = await _session.GetSettingsAsync();
        TrackOutcomes = settings.Quotation.TrackOutcomes;
        NotesOn = settings.Quotation.InternalNotes;
        var day = ShowDateFilter && DateFilter is { } picked ? DateOnly.FromDateTime(picked) : (DateOnly?)null;
        ShowFollowUpWhatsApp = Preset == QuotationListPreset.FollowUp && settings.Quotation.TrackOutcomes && settings.Quotation.WhatsAppButton;
        var list = await FetchAsync(Preset == QuotationListPreset.History ? PageSize : 500);
        var selectedId = Selected?.Id;
        Rows.Clear();
        AddRows(list);
        Selected = Rows.FirstOrDefault(r => r.Id == selectedId);
        _loadedOnce = true;
        NotifyEmpty();
        try { await RefreshStatsAsync(); }
        catch (Exception ex) when (ex is Quotation.ApiClient.ApiException or HttpRequestException) { TotalCount = -1; } // the counts are extra
        OnPropertyChanged(nameof(HasMore));
        OnPropertyChanged(nameof(MoreText));
        UpdateSummary();
    });

    private void AddRows(IEnumerable<QuotationSummaryDto> list)
    {
        var me = _session.Api.CurrentUser?.Username;
        var ownOnly = _session.Settings?.Quotation.UsersChangeOnlyTheirOwn == true && !_session.IsAdmin;
        foreach (var s in list)
        {
            var mine = !ownOnly || s.Owner is null || string.Equals(s.Owner, me, StringComparison.OrdinalIgnoreCase);
            Rows.Add(new QuotationRow(s)
            {
                Mine = mine, CanDuplicate = mine && _session.MakesDocuments,
                // The newest note under the customer: in the To Follow Up list, and in a search that matched a note.
                ShowNoteLine = NotesOn && s.LatestNote.Length > 0 && (Preset == QuotationListPreset.FollowUp || Query.Trim().Length > 0),
            });
        }
    }

    /// <summary>"6 document(s) in December 2026, total ₹ …" (the total only when every matching row is loaded).</summary>
    private void UpdateSummary()
    {
        var active = Rows.Select(r => r.Summary).Where(s => s.Status != QuotationStatus.Cancelled).ToList();
        var count = TotalCount >= 0 ? TotalCount : Rows.Count;
        var where = ShowMonthFilter && MonthFilter is { IsAll: false } m ? " in " + m.Label : "";
        Summary = $"{count:#,0} document(s){where}" + (active.Count > 0 && !HasMore
            ? ", total " + Currencies.Total(active.Select(s => (s.GrandTotal, (string?)s.Currency))) : "");
    }

    /// <summary>Back from a quotation: reload (it may have been approved or changed) with the same search and filter.</summary>
    public void OnReturnedTo() => _ = LoadAsync();

    [RelayCommand]
    private void Open(QuotationRow? row)
    {
        row ??= Selected;
        if (row is not null) _navigator.OpenQuotation(row.Id, Rows.Select(r => r.Id).ToList());
    }

    // ------------------------------------------------------------------ RM-2 (D): a row's right-click menu

    /// <summary>The customer's history card over the list ("Customer history").</summary>
    public CustomerHistoryPanel HistoryPanel => _historyPanel ??= new CustomerHistoryPanel(_session, _navigator);
    private CustomerHistoryPanel? _historyPanel;
    public bool IsViewOnly => _session.IsViewOnly;
    public bool ProformaOn => _session.ProformaEnabled;
    /// <summary>The PDF's file name, as on the quotation page ("TSQ2627-5 Sonepar India.pdf").</summary>
    private string FileName(QuotationRow row) => QuotationEditorViewModel.PdfFileName(row.Number, row.Customer, QuotationEditorViewModel.CustomerFirstInFileNames(_session));

    // ------------------------------------------------------------------ SM-2 (Round 50): the Seal button on the list

    /// <summary>The stamp button in the list header: users who can seal (own seal picture; a PIN when the PIN switch is on).</summary>
    public bool CanSeal => _session.Api.CurrentUser is { Role: UserRole.User, HasSealImage: true } me
                           && (me.HasSealPin || _session.Settings?.Quotation.SealPin != true);
    /// <summary>On: Print, Copy PDF and WhatsApp from the list give the sealed PDF (own approved documents only). Starts off.</summary>
    [ObservableProperty] private bool _sealOn;
    private string? _sealPinOnce;
    private bool _toldNotOwn;

    [RelayCommand]
    private void ToggleSeal()
    {
        if (!CanSeal) return;
        SealOn = !SealOn;
        Tell(SealOn ? Moments.SealOn : Moments.SealOff);
    }

    /// <summary>Whether this row can be sealed by the signed-in user (SL-3: only the maker, approved only).</summary>
    private bool OwnSealable(QuotationRow row) =>
        row.IsFinal && string.Equals(row.Summary.Owner ?? row.Summary.CreatedBy, _session.Api.CurrentUser?.Username, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// The seal PIN for this row: null = plain PDF, "" = sealed without a PIN. The PIN is asked once per visit of the list
    /// (SS-2). Go is false when the person closed the PIN question.
    /// </summary>
    private async Task<(bool Go, string? Pin)> SealFor(QuotationRow row)
    {
        if (!SealOn || !CanSeal) return (true, null);
        if (!OwnSealable(row))
        {
            if (!_toldNotOwn) _navigator.Toast("Sealed only on your own quotations");
            _toldNotOwn = true;
            return (true, null);
        }
        if (_session.Settings?.Quotation.SealPin != true) return (true, "");
        if (_sealPinOnce is { } known) return (true, known);
        var pin = await _navigator.AskAsync("Your seal", $"Enter your 4-digit seal PIN to seal {row.Number}.", "Seal PIN", secret: true, ok: "Seal", stamp: true);
        if (pin is null) return (false, null);
        _sealPinOnce = pin.Trim();
        return (true, _sealPinOnce);
    }

    private async Task<byte[]> ApprovedPdfAsync(Guid id, string? pin, bool forPrinter = false)
    {
        if (pin is null) return await _session.Api.QuotationPdfAsync(id, forPrinter: forPrinter);
        try
        {
            return await _session.Api.SealedPdfAsync(id, pin, forPrinter: forPrinter);
        }
        catch (Quotation.ApiClient.ApiException)
        {
            _sealPinOnce = null;
            throw;
        }
    }

    /// <summary>Copy PDF: the approved PDF on the clipboard (to paste in WhatsApp or e-mail).</summary>
    public async Task CopyPdfAsync(QuotationRow row)
    {
        if (!row.IsFinal) return;
        var (go, pin) = await SealFor(row);
        if (go) await RunAsync(() => CopyPdfCoreAsync(row, pin));
    }

    private async Task CopyPdfCoreAsync(QuotationRow row, string? pin)
    {
        var path = _session.Documents.Save(await ApprovedPdfAsync(row.Id, pin), FileName(row), _session.Documents.FolderFor(row.IsProforma));
        if (_session.Documents.CopyPdfToClipboard(path)) _navigator.Toast("PDF copied");
        else ErrorMessage = "The PDF could not be copied. It is saved in " + path;
    }

    /// <summary>WhatsApp: the approved PDF to the customer's chat with the usual message.</summary>
    public async Task WhatsAppAsync(QuotationRow row)
    {
        if (!row.IsFinal) return;
        var (go, pin) = await SealFor(row);
        if (go) await RunAsync(() => WhatsAppCoreAsync(row, pin));
    }

    private async Task WhatsAppCoreAsync(QuotationRow row, string? pin)
    {
        var q = await _session.Api.QuotationAsync(row.Id);
        var path = _session.Documents.Save(await ApprovedPdfAsync(row.Id, pin), FileName(row), _session.Documents.FolderFor(row.IsProforma));
        var settings = await _session.GetSettingsAsync();
        var message = (settings.Quotation.WhatsAppMessage ?? "")
            .Replace("{number}", row.Number, StringComparison.OrdinalIgnoreCase)
            .Replace("{customer}", q.Buyer.Name, StringComparison.OrdinalIgnoreCase);
        var phone = DocumentLauncher.WhatsAppNumber(q.Buyer.Phone);
        if (_session.Documents.ShareOnWhatsApp(path, phone, message)) InfoMessage = _session.Documents.WhatsAppHintNow(phone is not null);
        else ErrorMessage = _session.Documents.WhatsAppErrorNow(path);
    }

    /// <summary>Make proforma: a proforma invoice from the approved quotation, opened at once.</summary>
    public Task MakeProformaAsync(QuotationRow row) => RunAsync(async () =>
    {
        var proforma = await _session.Api.ConvertToProformaAsync(row.Id);
        _navigator.OpenQuotation(proforma.Id);
    });

    /// <summary>Mark Won / Lost / Open (outcome tracking on).</summary>
    public Task SetOutcomeAsync(QuotationRow row, QuotationOutcome outcome) => RunAsync(async () =>
    {
        await _session.Api.SetOutcomeAsync(row.Id, new SetOutcomeRequest(outcome));
        _navigator.Toast($"{row.Number} marked {outcome}.");
        await LoadAsync();
    });

    /// <summary>Customer history: the card for this row's customer.</summary>
    public Task ShowCustomerHistoryAsync(QuotationRow row) => RunAsync(async () =>
    {
        var q = await _session.Api.QuotationAsync(row.Id);
        if (q.CustomerId is not { } customer)
        {
            InfoMessage = "This customer is not from Tally: no history.";
            return;
        }
        HistoryPanel.CurrentQuotation = null;
        await HistoryPanel.OpenAsync(customer);
    });

    [RelayCommand]
    private Task DuplicateAsync(QuotationRow? row) => RunAsync(async () =>
    {
        row ??= Selected;
        if (row is null) return;
        var copy = await _session.Api.DuplicateQuotationAsync(row.Id);
        _navigator.OpenQuotation(copy.Id);
    });

    /// <summary>
    /// Ctrl+P on the list: the clicked quotation straight to the default printer, no questions. Approved: its PDF; not
    /// approved: the DRAFT preview.
    /// </summary>
    [RelayCommand]
    private async Task PrintSelectedAsync()
    {
        if (Selected is not { } row)
        {
            InfoMessage = "Click a quotation first.";
            return;
        }
        var (go, pin) = row.IsFinal ? await SealFor(row) : (true, null);
        if (go) await RunAsync(() => PrintCoreAsync(row, pin));
    }

    private async Task PrintCoreAsync(QuotationRow row, string? pin)
    {
        // PO-1 (Round 55): paper gets only the quotation's own pages (no catalogues)
        var bytes = row.IsFinal ? await ApprovedPdfAsync(row.Id, pin, forPrinter: true) : await _session.Api.PreviewPdfAsync(row.Id, forPrinter: true);
        var name = (row.IsFinal ? "" : "DRAFT ") + row.Number + " " + row.Customer;
        try
        {
            var printer = await Task.Run(() => _session.Documents.Print(bytes, name));
            _navigator.Toast($"Sent to printer {printer}.");
        }
        catch (Exception ex) when (ex is not Quotation.ApiClient.ApiException)
        {
            ErrorMessage = "Could not print: " + ex.Message;
        }
    }

    /// <summary>
    /// Follow-up on WhatsApp: the quotation's PDF is saved and copied, and WhatsApp opens in the customer's chat with the
    /// follow-up message typed (Settings → Quotation). The user presses Ctrl+V, then Enter.
    /// </summary>
    [RelayCommand]
    private async Task FollowUpWhatsAppAsync(QuotationRow? row)
    {
        row ??= Selected;
        if (row is null) return;
        var (go, pin) = await SealFor(row);
        if (go) await RunAsync(() => FollowUpWhatsAppCoreAsync(row, pin));
    }

    private async Task FollowUpWhatsAppCoreAsync(QuotationRow row, string? pin)
    {
        var settings = await _session.GetSettingsAsync();
        var q = await _session.Api.QuotationAsync(row.Id);
        var bytes = await ApprovedPdfAsync(row.Id, pin);
        var number = q.Number ?? row.Number;
        var file = QuotationEditorViewModel.PdfFileName(number, q.Buyer.Name, QuotationEditorViewModel.CustomerFirstInFileNames(_session));
        var path = _session.Documents.Save(bytes, file, _session.Documents.FolderFor(q.DocType == DocumentType.ProformaInvoice));
        var message = (settings.Quotation.WhatsAppFollowUpMessage ?? "")
            .Replace("{number}", number, StringComparison.OrdinalIgnoreCase)
            .Replace("{date}", q.Date.ToString("dd-MMM-yyyy"), StringComparison.OrdinalIgnoreCase)
            .Replace("{customer}", q.Buyer.Name, StringComparison.OrdinalIgnoreCase);
        var phone = DocumentLauncher.WhatsAppNumber(q.Buyer.Phone);
        if (_session.Documents.ShareOnWhatsApp(path, phone, message))
            InfoMessage = _session.Documents.WhatsAppHintNow(phone is not null);
        else
            ErrorMessage = _session.Documents.WhatsAppErrorNow(path);
    }

    [RelayCommand]
    private void New()
    {
        if (ShowNew) _navigator.Navigate(IsProformaList ? "newproforma" : "new");
    }
}
