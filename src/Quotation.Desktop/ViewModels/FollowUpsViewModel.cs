using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Quotation.Contracts;
using Quotation.Core.Domain;
using Quotation.Desktop.Services;

namespace Quotation.Desktop.ViewModels;

/// <summary>
/// Round 44 (FU-1): the Follow-ups page. Every approved quotation gets follow-up steps (Day 1 / 3 / 5 after approval);
/// tiles at the top, tabs Due &amp; overdue / Upcoming / Snoozed / Done, search, a day filter, Mine / Everyone
/// (administrators), cards with WhatsApp / Call / E-mail / Snooze / Won / Lost, and a timeline of the chosen card.
/// </summary>
public sealed partial class FollowUpsViewModel : ViewModelBase, ITitledPage
{
    private static readonly CultureInfo India = CultureInfo.GetCultureInfo("en-IN");
    private readonly AppSession _session;
    private readonly INavigator _navigator;
    private FollowUpBoardDto? _board;

    public FollowUpsViewModel(AppSession session, INavigator navigator)
    {
        _session = session;
        _navigator = navigator;
        _ = LoadAsync();
    }

    public string Title => "Follow-ups";
    public bool IsAdmin => _session.IsAdmin;
    public bool CanAct => !_session.IsViewOnly;
    /// <summary>Administrators choose Mine / Everyone; users see their own.</summary>
    public bool ShowScope => _session.IsAdmin;
    [ObservableProperty] private bool _everyone = true;
    partial void OnEveryoneChanged(bool value) => _ = LoadAsync();

    [ObservableProperty] private string _query = "";
    partial void OnQueryChanged(string value) => Fill();
    /// <summary>0 = Due &amp; overdue, 1 = Upcoming, 2 = Snoozed, 3 = Done.</summary>
    [ObservableProperty] private int _tab;
    partial void OnTabChanged(int value) => Fill();
    /// <summary>0 = all days; otherwise the step's day (1, 3, 5 …).</summary>
    [ObservableProperty] private int _dayFilter;
    partial void OnDayFilterChanged(int value) => Fill();
    public ObservableCollection<int> DayChoices { get; } = [];

    public ObservableCollection<FollowUpCardViewModel> Cards { get; } = [];
    [ObservableProperty] private FollowUpCardViewModel? _selected;

    // Tiles
    [ObservableProperty] private string _overdueText = "–";
    [ObservableProperty] private string _overdueSub = "";
    [ObservableProperty] private string _dueTodayText = "–";
    [ObservableProperty] private string _dueTodaySub = "";
    [ObservableProperty] private string _weekText = "–";
    [ObservableProperty] private string _weekSub = "";
    [ObservableProperty] private string _wonText = "–";
    [ObservableProperty] private string _wonSub = "";
    [ObservableProperty] private string _replyText = "–";
    [ObservableProperty] private string _dueTabText = "Due & overdue";
    [ObservableProperty] private string _upcomingTabText = "Upcoming";
    [ObservableProperty] private string _snoozedTabText = "Snoozed";
    [ObservableProperty] private string _doneTabText = "Done";
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(EmptyTitle), nameof(EmptyText))]
    private bool _isEmpty;
    /// <summary>UX-1 (Round 48): the words of an empty tab.</summary>
    public string EmptyTitle => Tab switch { 0 => "Nothing due", 1 => "Nothing upcoming", 2 => "Nothing snoozed", _ => "Nothing done yet" };
    public string EmptyText => Tab switch
    {
        0 => "No follow-up is due or overdue. Upcoming ones are on the next tab.",
        1 => "No follow-ups are planned for the coming days.",
        2 => "Snoozed follow-ups show here until their new day.",
        _ => "Follow-ups marked done show here.",
    };

    public bool Tab0 { get => Tab == 0; set { if (value) Tab = 0; } }
    public bool Tab1 { get => Tab == 1; set { if (value) Tab = 1; } }
    public bool Tab2 { get => Tab == 2; set { if (value) Tab = 2; } }
    public bool Tab3 { get => Tab == 3; set { if (value) Tab = 3; } }

    [RelayCommand]
    public Task LoadAsync() => RunAsync(async () =>
    {
        var keep = Selected?.Item.QuotationId;
        _board = await _session.Api.FollowUpsAsync(!ShowScope || Everyone);
        var b = _board;
        string R(decimal v) => "₹ " + IndianFormatShort(v);
        OverdueText = b.OverdueCount.ToString(CultureInfo.InvariantCulture);
        OverdueSub = b.OverdueCount > 0 ? R(b.OverdueValue) + " waiting" : "nothing late";
        DueTodayText = b.DueTodayCount.ToString(CultureInfo.InvariantCulture);
        DueTodaySub = b.DueTodayDays.Length > 0 ? b.DueTodayDays : "none today";
        WeekText = b.WeekCount.ToString(CultureInfo.InvariantCulture);
        WeekSub = R(b.WeekValue) + " open";
        WonText = b.WonCount.ToString(CultureInfo.InvariantCulture);
        WonSub = R(b.WonValue) + " this month";
        ReplyText = b.ReplyRate + " %";
        DayChoices.Clear();
        DayChoices.Add(0);
        foreach (var d in b.Days) DayChoices.Add(d);
        Fill();
        if (keep is { } id) Selected = Cards.FirstOrDefault(c => c.Item.QuotationId == id) ?? Cards.FirstOrDefault();
    });

    private static string IndianFormatShort(decimal v) =>
        v >= 10_00_000 ? (v / 10_00_000m).ToString("0.#", CultureInfo.InvariantCulture) + " L"
        : v.ToString("N0", India);

    private static readonly string[][] TabStates = [["Overdue", "DueToday"], ["Upcoming"], ["Snoozed"], ["Done"]];

    private void Fill()
    {
        OnPropertyChanged(nameof(Tab0)); OnPropertyChanged(nameof(Tab1)); OnPropertyChanged(nameof(Tab2)); OnPropertyChanged(nameof(Tab3));
        OnPropertyChanged(nameof(EmptyTitle)); OnPropertyChanged(nameof(EmptyText));
        var items = _board?.Items ?? [];
        bool Matches(FollowUpItemDto i)
        {
            var q = Query.Trim();
            if (q.Length > 0 && !(i.Customer.Contains(q, StringComparison.OrdinalIgnoreCase) || i.Number.Contains(q, StringComparison.OrdinalIgnoreCase)
                                  || i.Contact.Contains(q, StringComparison.OrdinalIgnoreCase))) return false;
            return DayFilter == 0 || (i.CurrentStep >= 0 && i.Steps[i.CurrentStep].Day == DayFilter);
        }
        var shown = items.Where(Matches).ToList();
        int Count(int tab) => shown.Count(i => TabStates[tab].Contains(i.State));
        DueTabText = $"Due & overdue  {Count(0)}";
        UpcomingTabText = $"Upcoming  {Count(1)}";
        SnoozedTabText = $"Snoozed  {Count(2)}";
        DoneTabText = $"Done  {Count(3)}";
        var selectedId = Selected?.Item.QuotationId;
        Cards.Clear();
        foreach (var i in shown.Where(i => TabStates[Tab].Contains(i.State))) Cards.Add(new FollowUpCardViewModel(i));
        IsEmpty = Cards.Count == 0;
        Selected = Cards.FirstOrDefault(c => c.Item.QuotationId == selectedId) ?? Cards.FirstOrDefault();
    }

    public static string DayText(int d) => d == 0 ? "All days" : "Day " + d;

    // ---------------------------------------------------------------- actions

    private async Task LogAsync(FollowUpCardViewModel? card, string kind, string? note = null, DateOnly? until = null)
    {
        card ??= Selected;
        if (card is null || !CanAct) return;
        await RunAsync(async () =>
        {
            await _session.Api.FollowUpActionAsync(card.Item.QuotationId, new FollowUpActionRequest(kind, card.Item.CurrentStep, note, until));
        });
        await LoadAsync();
    }

    [RelayCommand]
    private async Task WhatsAppAsync(FollowUpCardViewModel? card)
    {
        card ??= Selected;
        if (card is null) return;
        var phone = DocumentLauncher.WhatsAppNumber(card.Item.Phone);
        if (!_session.Documents.OpenWhatsAppChat(phone, card.Item.Message))
        {
            ErrorMessage = "WhatsApp could not be opened.";
            return;
        }
        await LogAsync(card, "WhatsApp");
        _navigator.Toast($"WhatsApp opened for {card.Item.Number} (logged).");
    }

    [RelayCommand]
    private async Task CallAsync(FollowUpCardViewModel? card)
    {
        card ??= Selected;
        if (card is null) return;
        var note = await _navigator.AskAsync("Call", $"A short note about the call to {card.Item.Customer} ({card.Item.Phone}).", "Note", ok: "Log call");
        if (note is null) return;
        await LogAsync(card, "Call", note);
    }

    [RelayCommand]
    private async Task EmailAsync(FollowUpCardViewModel? card)
    {
        card ??= Selected;
        if (card is null) return;
        if (!_session.Documents.OpenEmail(card.Item.Email, $"Our quotation {card.Item.Number}", card.Item.Message))
        {
            ErrorMessage = "The e-mail program could not be opened.";
            return;
        }
        await LogAsync(card, "Email");
    }

    [RelayCommand] private Task MarkDoneAsync(FollowUpCardViewModel? card) => LogAsync(card, "Done");
    [RelayCommand] private Task ReplyAsync(FollowUpCardViewModel? card) => LogAsync(card, "Reply", "Customer replied");

    [RelayCommand]
    private async Task AddNoteAsync(FollowUpCardViewModel? card)
    {
        card ??= Selected;
        if (card is null) return;
        var note = await _navigator.AskAsync("Note", $"A note on the follow-up of {card.Item.Number}.", "Note", ok: "Add note");
        if (!string.IsNullOrWhiteSpace(note)) await LogAsync(card, "Note", note);
    }

    [RelayCommand] private Task SnoozeTomorrowAsync(FollowUpCardViewModel? card) => LogAsync(card, "Snooze", null, DateOnly.FromDateTime(DateTime.Today.AddDays(1)));
    [RelayCommand] private Task Snooze3Async(FollowUpCardViewModel? card) => LogAsync(card, "Snooze", null, DateOnly.FromDateTime(DateTime.Today.AddDays(3)));
    [RelayCommand] private Task SnoozeWeekAsync(FollowUpCardViewModel? card) => LogAsync(card, "Snooze", null, DateOnly.FromDateTime(DateTime.Today.AddDays(7)));

    [RelayCommand]
    private async Task SnoozePickAsync(FollowUpCardViewModel? card)
    {
        card ??= Selected;
        if (card is null) return;
        var text = await _navigator.AskAsync("Snooze", "Follow up again on (dd-mm-yyyy):", "Date", ok: "Snooze");
        if (text is null) return;
        if (!DateOnly.TryParseExact(text.Trim(), ["dd-MM-yyyy", "d-M-yyyy", "dd/MM/yyyy", "d/M/yyyy", "dd-MMM-yyyy"], CultureInfo.InvariantCulture,
                DateTimeStyles.None, out var day))
        {
            ErrorMessage = "Type the date like 25-12-2026.";
            return;
        }
        await LogAsync(card, "Snooze", null, day);
    }

    [RelayCommand]
    private async Task WonAsync(FollowUpCardViewModel? card)
    {
        card ??= Selected;
        if (card is null || !CanAct) return;
        if (await RunAsync(() => _session.Api.FollowUpOutcomeAsync(card.Item.QuotationId, new SetOutcomeRequest(QuotationOutcome.Won))))
            _navigator.Toast($"{card.Item.Number} marked Won 🎉");
        await LoadAsync();
    }

    [RelayCommand]
    private async Task LostAsync(FollowUpCardViewModel? card)
    {
        card ??= Selected;
        if (card is null || !CanAct) return;
        var reason = await _navigator.AskAsync("Lost", $"Why was {card.Item.Number} lost? (price, delivery, no reply …)", "Reason", ok: "Mark lost");
        if (reason is null) return;
        await RunAsync(() => _session.Api.FollowUpOutcomeAsync(card.Item.QuotationId,
            new SetOutcomeRequest(QuotationOutcome.Lost, reason)));
        await LoadAsync();
    }

    [RelayCommand]
    private void Open(FollowUpCardViewModel? card)
    {
        card ??= Selected;
        if (card is not null) _navigator.OpenQuotation(card.Item.QuotationId);
    }

    /// <summary>N10: the cards of this tab as an Excel file.</summary>
    [RelayCommand]
    private Task ExportExcelAsync() => RunAsync(async () =>
    {
        IReadOnlyList<string> headers = ["Number", "Customer", "Contact", "Phone", "Value", "Approved", "Step", "Due", "State", "Last note"];
        var rows = Cards.Select(c => c.Item).Select(i => (IReadOnlyList<string>)[i.Number, i.Customer, i.Contact, i.Phone,
            i.Value.ToString("0.00", CultureInfo.InvariantCulture), i.Approved.ToString("dd-MMM-yyyy", CultureInfo.InvariantCulture),
            i.CurrentStep >= 0 ? "Day " + i.Steps[i.CurrentStep].Day : "All done", i.DueDate?.ToString("dd-MMM-yyyy", CultureInfo.InvariantCulture) ?? "",
            i.State, i.LastNote]).ToList();
        await ExcelExport.SaveAsync(_session, _navigator, "Follow-ups", headers, rows);
    });

    // ---------------------------------------------------------------- rules (administrators)

    [ObservableProperty] private bool _isRulesOpen;
    [ObservableProperty] private string _rulesDays = "1, 3, 5";
    [ObservableProperty] private string _rulesText1 = "";
    [ObservableProperty] private string _rulesText2 = "";
    [ObservableProperty] private string _rulesText3 = "";
    [ObservableProperty] private bool _rulesKeepReminding;
    [ObservableProperty] private decimal? _rulesRepeatDays = 3;

    [RelayCommand]
    private async Task OpenRulesAsync()
    {
        if (!IsAdmin) return;
        var s = await _session.GetSettingsAsync(refresh: true);
        RulesDays = string.Join(", ", s.Quotation.FollowUpSteps);
        var t = s.Quotation.FollowUpTexts;
        RulesText1 = t.ElementAtOrDefault(0) ?? "";
        RulesText2 = t.ElementAtOrDefault(1) ?? "";
        RulesText3 = t.ElementAtOrDefault(2) ?? "";
        RulesKeepReminding = s.Quotation.FollowUpRepeatDays > 0;
        RulesRepeatDays = s.Quotation.FollowUpRepeatDays > 0 ? s.Quotation.FollowUpRepeatDays : 3;
        IsRulesOpen = true;
    }

    [RelayCommand] private void CloseRules() => IsRulesOpen = false;

    [RelayCommand]
    private async Task SaveRulesAsync()
    {
        var days = RulesDays.Split([',', ' ', ';'], StringSplitOptions.RemoveEmptyEntries)
            .Select(d => int.TryParse(d, out var n) ? n : 0).Where(n => n is > 0 and <= 365).Distinct().OrderBy(n => n).Take(6).ToList();
        if (days.Count == 0)
        {
            ErrorMessage = "Type the days like 1, 3, 5.";
            return;
        }
        var ok = await RunAsync(async () =>
        {
            var s = await _session.GetSettingsAsync(refresh: true);
            s.Quotation.FollowUpSteps = days;
            s.Quotation.FollowUpTexts = [RulesText1, RulesText2, RulesText3];
            s.Quotation.FollowUpRepeatDays = RulesKeepReminding ? (int)Math.Clamp(RulesRepeatDays ?? 3, 1, 60) : 0;
            _session.Settings = await _session.Api.SaveSettingsAsync(s);
        });
        if (!ok) return;
        IsRulesOpen = false;
        _navigator.Toast("Follow-up rules saved.");
        await LoadAsync();
    }
}

/// <summary>One quotation on the Follow-ups page.</summary>
public sealed class FollowUpCardViewModel(FollowUpItemDto item)
{
    private static readonly CultureInfo India = CultureInfo.GetCultureInfo("en-IN");
    public FollowUpItemDto Item { get; } = item;
    public string Number => Item.Number;
    public string Customer => Item.Customer;
    public string Value => "₹ " + Item.Value.ToString("N2", India);
    public string ContactLine => string.Join(" · ", new[] { Item.Contact, Item.Phone }.Where(s => s.Length > 0));
    public bool HasContact => ContactLine.Length > 0;
    public string LateText => Item.State switch
    {
        "Overdue" => $"{Item.DaysLate} day{(Item.DaysLate == 1 ? "" : "s")} late",
        "DueToday" => "due today",
        "Upcoming" => Item.DueDate is { } d ? "due " + d.ToString("dd-MMM", CultureInfo.InvariantCulture) : "",
        "Snoozed" => Item.SnoozedUntil is { } s ? "snoozed till " + s.ToString("dd-MMM", CultureInfo.InvariantCulture) : "snoozed",
        _ => "all steps done — Won or Lost?",
    };
    public bool IsOverdue => Item.State == "Overdue";
    public bool IsDueToday => Item.State == "DueToday";
    public bool HasNote => Item.LastNote.Length > 0;
    public string LastNote => "“" + Item.LastNote + "”";
    public IReadOnlyList<FollowUpChip> Chips { get; } = item.Steps.Select(s => new FollowUpChip(
        "Day " + s.Day + (s.Done ? " ✓" : ""),
        s.Done ? "done" : s.Index == item.CurrentStep ? item.State switch { "Overdue" => "late", "DueToday" => "today", _ => "later" } : "later",
        s.Done ? $"Done by {s.DoneBy} ({s.How}) on {s.DoneUtc?.ToLocalTime():dd-MMM HH:mm}" : "Due " + s.Due.ToString("dd-MMM-yyyy", CultureInfo.InvariantCulture))).ToList();
    public string Message => Item.Message;
    public string StepTitle => Item.CurrentStep >= 0 ? $"Message for Day {Item.Steps[Item.CurrentStep].Day}" : "Message";
    public IReadOnlyList<string> Timeline { get; } =
    [
        $"{item.Approved:dd-MMM} · Approved",
        .. item.Log.Select(l => $"{l.AtUtc.ToLocalTime():dd-MMM HH:mm} · {l.UserName} · " + l.Kind switch
        {
            "Done" => $"Day {Day(item, l.Step)} marked done",
            "WhatsApp" => $"WhatsApp sent (Day {Day(item, l.Step)})",
            "Call" => $"Called (Day {Day(item, l.Step)})",
            "Email" => $"E-mail (Day {Day(item, l.Step)})",
            "Reply" => "Customer replied",
            "Snooze" => $"Snoozed till {l.Until:dd-MMM}",
            _ => "Note",
        } + (l.Note.Length > 0 && l.Kind != "Reply" ? " — " + l.Note : "")),
    ];

    private static string Day(FollowUpItemDto i, int step) => step >= 0 && step < i.Steps.Count ? i.Steps[step].Day.ToString(CultureInfo.InvariantCulture) : "?";
}

/// <summary>A Day chip: green ✓ done, orange due today, red overdue, grey later.</summary>
public sealed record FollowUpChip(string Text, string Kind, string Tip)
{
    public bool IsDone => Kind == "done";
    public bool IsLate => Kind == "late";
    public bool IsToday => Kind == "today";
}

/// <summary>"All days" / "Day 3" in the day filter.</summary>
public static class FollowUpsConverters
{
    public static readonly Avalonia.Data.Converters.IValueConverter Day =
        new Avalonia.Data.Converters.FuncValueConverter<int, string>(d => FollowUpsViewModel.DayText(d));
}
