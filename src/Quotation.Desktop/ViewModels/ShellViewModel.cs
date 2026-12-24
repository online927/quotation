using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Quotation.Contracts;
using Quotation.Core.Domain;
using Quotation.Desktop.Services;

namespace Quotation.Desktop.ViewModels;

public sealed partial class NavItem(string key, string title, string shortcut, Func<ViewModelBase> factory, string section = "") : ObservableObject
{
    /// <summary>Line icon (24×24 outline) drawn in the app, so it looks the same on every PC.</summary>
    public Avalonia.Media.Geometry? Icon { get; } = NavIcons.For(key);

    /// <summary>Group heading shown above this item in the sidebar (empty: same group as the item before).</summary>
    public string Section { get; } = section;
    public bool HasSection => Section.Length > 0;
    public string Key { get; } = key;
    public string Title { get; } = title;
    public string Shortcut { get; } = shortcut;
    public Func<ViewModelBase> Factory { get; } = factory;
    [ObservableProperty] private bool _isSelected;
    /// <summary>FU-1 / N11: a count on the menu entry (follow-ups due + overdue; health problems); 0 = none.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasCount))]
    private int _count;
    public bool HasCount => Count > 0;
    /// <summary>Red, or orange for "check" (Health).</summary>
    [ObservableProperty] private Avalonia.Media.IBrush _countBrush = new Avalonia.Media.SolidColorBrush(Avalonia.Media.Color.Parse("#D92D20"));

    /// <summary>Section heading in capitals (Tally theme).</summary>
    public string SectionCaps => Section.ToUpperInvariant();

    /// <summary>
    /// Tally theme: the letter that opens this page from the Dashboard (shown in red, like Gateway of Tally), and the title
    /// around it; '\0' when no letter is free.
    /// </summary>
    public char HotKey { get; private set; }
    public string TitleBefore { get; private set; } = title;
    public string TitleHot { get; private set; } = "";
    public string TitleAfter { get; private set; } = "";

    /// <summary>Gives each item its own letter: the first letter of a word that is still free, else any free letter.</summary>
    public static void AssignHotKeys(IEnumerable<NavItem> items)
    {
        var used = new HashSet<char>();
        foreach (var n in items)
        {
            var t = n.Title;
            var starts = Enumerable.Range(0, t.Length).Where(i => char.IsLetter(t[i]) && (i == 0 || t[i - 1] == ' '));
            var others = Enumerable.Range(0, t.Length).Where(i => char.IsLetter(t[i]));
            var at = starts.Concat(others).Where(i => !used.Contains(char.ToUpperInvariant(t[i]))).DefaultIfEmpty(-1).First();
            if (at < 0)
            {
                (n.HotKey, n.TitleBefore, n.TitleHot, n.TitleAfter) = ('\0', t, "", "");
                continue;
            }
            n.HotKey = char.ToUpperInvariant(t[at]);
            used.Add(n.HotKey);
            (n.TitleBefore, n.TitleHot, n.TitleAfter) = (t[..at], t[at].ToString(), t[(at + 1)..]);
        }
    }
}

/// <summary>A key in the key bar on the right (Tally theme); greyed when it does nothing on this page.</summary>
public sealed record KeyBarItem(string Keys, string Label, Avalonia.Input.Key Key, Avalonia.Input.KeyModifiers Modifiers, bool IsOn);

/// <summary>Outline icons of the sidebar (24×24, drawn as lines).</summary>
public static class NavIcons
{
    private static readonly Dictionary<string, string> Paths = new()
    {
        ["dashboard"] = "M4,4 H10 V10 H4 Z M14,4 H20 V10 H14 Z M4,14 H10 V20 H4 Z M14,14 H20 V20 H14 Z",
        ["new"] = "M6,3 H14 L19,8 V21 H6 Z M14,3 V8 H19 M12.5,11 V18 M9,14.5 H16",
        ["formater"] = "M4,5 H20 M4,9.5 H14 M4,14 H20 M4,18.5 H11 M17,16 L19.5,18.5 L17,21",
        ["newproforma"] = "M6,3 H18 V21 L15,19 L12,21 L9,19 L6,21 Z M12,8 V14 M9,11 H15",
        ["inbox"] = "M12,3 L13.8,9.2 L20,11 L13.8,12.8 L12,19 L10.2,12.8 L4,11 L10.2,9.2 Z",
        ["drafts"] = "M4,20 V16 L15,5 L19,9 L8,20 Z M13,7 L17,11",
        ["today"] = "M4,6 H20 V20 H4 Z M4,10 H20 M8,3 V7 M16,3 V7",
        ["history"] = "M12,3 A9,9 0 1 1 11.99,3 Z M12,7 V12 L15,14",
        ["proforma"] = "M6,3 H18 V21 L15,19 L12,21 L9,19 L6,21 Z M9,8 H15 M9,12 H15 M9,16 H13",
        ["deleted"] = "M5,7 H19 M10,7 V4 H14 V7 M7,7 L8,20 H16 L17,7 M10,11 V16 M14,11 V16",
        ["customers"] = "M9,4 A3.5,3.5 0 1 1 8.99,4 Z M3,20 C3,16 6,14 9,14 C12,14 15,16 15,20 M16,4.5 A3,3 0 0 1 16,10.5 M17,14 C19.5,14.5 21,16.5 21,20",
        ["products"] = "M12,3 L20,7.5 V16.5 L12,21 L4,16.5 V7.5 Z M4,7.5 L12,12 L20,7.5 M12,12 V21",
        ["tally"] = "M9,15 L15,9 M10,6 L12,4 A4,4 0 0 1 18,10 L16,12 M14,18 L12,20 A4,4 0 0 1 6,14 L8,12",
        ["gmail"] = "M3,6 H21 V18 H3 Z M3,6 L12,13 L21,6",
        ["mysettings"] = "M12,4 A4,4 0 1 1 11.99,4 Z M4,21 C4,16.5 7.5,14.5 12,14.5 C16.5,14.5 20,16.5 20,21",
        ["settings"] = "M4,7 H20 M4,12 H20 M4,17 H20 M9,5 V9 M15,10 V14 M7,15 V19",
        ["invoices"] = "M6,3 H15 L19,7 V21 H6 Z M15,3 V7 H19 M9,12 H16 M9,15 H16 M9,18 H13",
        ["followups"] = "M6,17 V11 A6,6 0 0 1 18,11 V17 L20,19 H4 Z M10,21 H14",
        ["health"] = "M12,20 C12,20 3,14.5 3,8.5 A4.5,4.5 0 0 1 12,6.5 A4.5,4.5 0 0 1 21,8.5 C21,14.5 12,20 12,20 Z M7,12 H10 L11.5,9.5 L13,14 L14.5,12 H17",
        ["diagnostics"] = "M3,12 H7 L10,5 L14,19 L17,12 H21",
    };

    public static Avalonia.Media.Geometry? For(string key) =>
        Paths.TryGetValue(key, out var data) ? Avalonia.Media.StreamGeometry.Parse(data) : null;

    // For pages that show the same icons (dashboard tiles).
    public static Avalonia.Media.Geometry? Today => For("today");
    public static Avalonia.Media.Geometry? Drafts => For("drafts");
    public static Avalonia.Media.Geometry? History => For("history");
    public static Avalonia.Media.Geometry? Inbox => For("inbox");
}

/// <summary>A step in the breadcrumb trail; <see cref="StepsBack"/> is 0 for the page shown now.</summary>
public sealed record Crumb(string Title, int StepsBack)
{
    public bool IsCurrent => StepsBack == 0;
}

/// <summary>Main application frame: navigation with history, current page and connection status bar.</summary>
public sealed partial class ShellViewModel : ViewModelBase, IDisposable, INavigator
{
    private readonly AppSession _session;
    private readonly Action _onLogout;
    private readonly CancellationTokenSource _cts = new();

    [ObservableProperty] private ViewModelBase? _currentPage;
    [ObservableProperty] private SystemStatusDto? _status;
    [ObservableProperty] private string _serverState = "Connecting…";
    [ObservableProperty] private bool _serverReachable = true;
    [ObservableProperty] private string _globalSearch = "";

    public ObservableCollection<NavItem> NavItems { get; } = [];
    public string LastSyncText => "Last sync: " + (Formatting.LocalDateTime(Status?.LastSuccessfulSyncUtc) ?? "never");

    /// <summary>Installed client version (e.g. "App v0.9.18"), so a user can confirm an update reached this PC.</summary>
    public static string AppVersionText
    {
        get
        {
            var v = typeof(App).Assembly.GetName().Version;
            return v is null ? "" : $"App v{v.Major}.{v.Minor}.{v.Build}";
        }
    }

    partial void OnStatusChanged(SystemStatusDto? value)
    {
        OnPropertyChanged(nameof(LastSyncText));
        NotifyHealth();
    }

    // ================================================================= status dot (top bar) and warning strip

    /// <summary>Green: all well. Orange: Tally busy, data getting old or slow answers. Red: Tally or the server cannot be reached.</summary>
    public bool HealthBad => !ServerReachable || Status is { TallyConnected: false };
    public bool HealthWarn => !HealthBad && (Status is { DataIsStale: true } or { TallyBusy: true } || SpeedSlow);
    public bool HealthOk => !HealthBad && !HealthWarn;

    /// <summary>Shown when pointing at the status dot.</summary>
    public string HealthDetails => string.Join(Environment.NewLine, new[]
    {
        !ServerReachable ? "Quotation Server: no answer" : $"Quotation Server: answers in {(ServerMs is { } ms ? ms + " ms" : "…")}",
        Status is null ? "Tally: …" : Status.TallyConnected ? $"Tally: connected ({Status.TallyCompany})" : "Tally: disconnected",
        LastSyncText,
    }.Where(s => s.Length > 0));

    /// <summary>The word beside the status dot.</summary>
    public string HealthLabel => HealthBad ? "Disconnected" : "Connected";

    /// <summary>One line under the top bar, only while something is wrong; null when all is well.</summary>
    public string? WarningText =>
        !ServerReachable ? "Quotation Server unreachable — check the server PC and the network. Unsaved work is kept on this PC."
        : Status is { TallyConnected: false } ? $"Tally disconnected — using the items and customers synced {Formatting.LocalDateTime(Status.LastSuccessfulSyncUtc) ?? "earlier"}."
        : Status is { DataIsStale: true } ? $"Tally data is old — {LastSyncText.ToLowerInvariant()}. Open Tally and use Sync changes."
        : Status is { TallyBusy: true } ? "Tally is busy — background reading paused until it answers quickly again."
        : null;

    /// <summary>Which problem the strip is about (closing it hides it until a different problem, or the same one again later).</summary>
    private string? WarningKey =>
        !ServerReachable ? "server" : Status is { TallyConnected: false } ? "tally" : Status is { DataIsStale: true } ? "stale" : Status is { TallyBusy: true } ? "busy" : null;

    private string? _closedWarning;

    /// <summary>The strip as shown: the warning, unless the user closed it for this problem.</summary>
    public string? VisibleWarning => WarningKey is { } key && key != _closedWarning ? WarningText : null;

    [RelayCommand]
    private void CloseWarning()
    {
        _closedWarning = WarningKey;
        OnPropertyChanged(nameof(VisibleWarning));
    }

    private void NotifyHealth()
    {
        if (WarningKey is null) _closedWarning = null; // fixed: the next problem shows again
        OnPropertyChanged(nameof(VisibleWarning));
        OnPropertyChanged(nameof(HealthBad));
        OnPropertyChanged(nameof(HealthWarn));
        OnPropertyChanged(nameof(HealthOk));
        OnPropertyChanged(nameof(HealthDetails));
        OnPropertyChanged(nameof(HealthLabel));
        OnPropertyChanged(nameof(WarningText));
    }
    public string UserDisplay { get; }
    public string UserRole { get; }
    public string UserInitials { get; }
    /// <summary>Pointing at the round initial in the top bar: "ravi · Standard".</summary>
    public string UserTip => UserDisplay.Length == 0 ? "My account" : $"{UserDisplay} · {UserRole}";

    /// <summary>F1: the card with every keyboard shortcut.</summary>
    [ObservableProperty] private bool _showShortcuts;

    [RelayCommand]
    private void ToggleShortcuts() => ShowShortcuts = !ShowShortcuts;

    /// <summary>The badge in the top-left corner: the letters of the company name (Settings → Company), as on the sign-in screen.</summary>
    public string CompanyInitials => Services.CompanyLetters.Of(_session.Settings?.Company.CompanyName is { Length: > 0 } n ? n : _session.Config.CompanyName);

    private static readonly Avalonia.Media.Geometry MoonIcon = Avalonia.Media.Geometry.Parse("M20,14.5 A8.5,8.5 0 1 1 9.5,4 A6.5,6.5 0 0 0 20,14.5 Z");
    private static readonly Avalonia.Media.Geometry SunIcon = Avalonia.Media.Geometry.Parse(
        "M12,7.5 A4.5,4.5 0 1 1 11.99,7.5 Z M12,1.5 V4 M12,20 V22.5 M4.6,4.6 L6.3,6.3 M17.7,17.7 L19.4,19.4 M1.5,12 H4 M20,12 H22.5 M4.6,19.4 L6.3,17.7 M17.7,6.3 L19.4,4.6");

    /// <summary>The top-bar button shows the moon on light screens and the sun on dark ones.</summary>
    public Avalonia.Media.Geometry ThemeIcon => ThemeService.IsDark ? SunIcon : MoonIcon;
    public string ThemeTip => "Next theme: " + ThemeNames.Of(NextTheme(ThemeService.Current));

    /// <summary>The theme after <paramref name="current"/> in the order of the theme list (after the last: the first again).</summary>
    public static string NextTheme(string? current)
    {
        var cycle = AppTheme.All.ToList();
        var i = Math.Max(0, cycle.IndexOf(AppTheme.Normalize(current))); // a removed theme counts as the one it became
        return cycle[(i + 1) % cycle.Count];
    }

    /// <summary>Each click: the next theme, for this user (saved with their login, so it follows them to any PC).</summary>
    [RelayCommand]
    private async Task ToggleThemeAsync()
    {
        var theme = NextTheme(ThemeService.Current);
        Toast("Theme: " + ThemeNames.Of(theme), 2);
        try
        {
            await _session.SetThemeAsync(theme);
        }
        catch (Quotation.ApiClient.ApiException)
        {
            // The screens have switched; the choice is saved again the next time.
        }
    }

    private void OnColoursChanged() => OnThemeChanged(null, EventArgs.Empty);

    /// <summary>The screens changed light/dark (this button, My Settings, or Windows when following Windows).</summary>
    private void OnThemeChanged(object? sender, EventArgs e)
    {
        OnPropertyChanged(nameof(ThemeIcon));
        OnPropertyChanged(nameof(ThemeTip));
    }

    public ShellViewModel(AppSession session, Action onLogout)
    {
        _session = session;
        _sidebarCollapsed = session.Config.SidebarCollapsed;
        _onLogout = onLogout;
        var user = session.Api.CurrentUser;
        UserDisplay = user is null ? "" : user.DisplayName;
        UserRole = user is null ? "" : user.Role switch { Core.Domain.UserRole.Admin => "Admin", Core.Domain.UserRole.ViewOnly => "View only", _ => "Standard" };
        UserInitials = user is null ? "" : string.Concat(user.DisplayName.Split(' ', StringSplitOptions.RemoveEmptyEntries).Take(2).Select(w => char.ToUpperInvariant(w[0])));
        if (user is not null) session.ApplyAppearance(user);
        if (Avalonia.Application.Current is { } app) app.ActualThemeVariantChanged += OnThemeChanged;
        ThemeService.ColoursChanged += OnColoursChanged;

        // PI-1: product pictures come from this server (none = nothing shown).
        Controls.ProductThumb.Loader = id => session.Api.ProductPictureAsync(id);
        Controls.ProductThumb.ForgetAll();
        BuildMenu();
        session.SettingsChanged += OnSettingsChanged;
        session.BackgroundPictureChanged += OnBackgroundPictureChanged;
        session.ForgetBackgroundPicture(); // BG-1
        LoadBackgroundPicture();
        _ = ReadSwitchesAsync();

        Navigate("dashboard");
        _ = OfferRecoveryAsync();
        _ = PollStatusAsync(_cts.Token);
        _ = CheckForUpdateAsync();
    }

    // ================================================================= background picture (this PC)

    /// <summary>The picture chosen in My Settings, shown behind the pages (decoded to screen width to keep memory low).</summary>
    [ObservableProperty] private Avalonia.Media.Imaging.Bitmap? _backgroundPicture;
    public bool HasBackgroundPicture => BackgroundPicture is not null;
    partial void OnBackgroundPictureChanged(Avalonia.Media.Imaging.Bitmap? value) => OnPropertyChanged(nameof(HasBackgroundPicture));

    private void LoadBackgroundPicture()
    {
        var old = BackgroundPicture;
        Avalonia.Media.Imaging.Bitmap? picture = null;
        if (_session.BackgroundPicturePath is { } path)
        {
            try
            {
                using var file = File.OpenRead(path);
                picture = Avalonia.Media.Imaging.Bitmap.DecodeToWidth(file, 1920);
            }
            catch (Exception)
            {
                picture = null; // a damaged file: no picture
            }
        }
        BackgroundPicture = picture;
        old?.Dispose();
    }

    private void OnBackgroundPictureChanged(object? sender, EventArgs e)
    {
        if (Avalonia.Threading.Dispatcher.UIThread.CheckAccess()) LoadBackgroundPicture();
        else Avalonia.Threading.Dispatcher.UIThread.Post(LoadBackgroundPicture);
    }

    /// <summary>RO-1: the signed-in user is view-only.</summary>
    public bool IsViewOnly => _session.IsViewOnly;

    // ================================================================= the side menu

    /// <summary>
    /// The side menu. The administrator makes no quotations (no "New Quotation" / "New Proforma Invoice"); proforma
    /// invoices show only while they are switched on in Settings → Quotation.
    /// </summary>
    private void BuildMenu()
    {
        var makes = _session.MakesDocuments;
        var proforma = _session.ProformaEnabled;
        var items = new List<NavItem> { new("dashboard", "Dashboard", "", () => new DashboardViewModel(_session, Navigate)) };
        if (makes)
        {
            items.Add(new NavItem("new", "New Quotation", "", () => new QuotationEditorViewModel(_session, this), "Create"));
            items.Add(new NavItem("formater", "Formater", "", () => new FormaterViewModel(_session, this)));
            if (proforma)
                items.Add(new NavItem("newproforma", "New Proforma Invoice", "",
                    () => new QuotationEditorViewModel(_session, this, docType: DocumentType.ProformaInvoice)));
        }
        var viewOnly = _session.IsViewOnly;
        if (!viewOnly) items.Add(new NavItem("inbox", "AI Inbox", "", () => new AiInboxViewModel(_session, this), makes ? "" : "Requests"));
        items.Add(new NavItem("drafts", "Draft Quotations", "", () => new QuotationListViewModel(_session, this, QuotationListPreset.Drafts), "Documents"));
        items.Add(new NavItem("today", "Today's Quotations", "", () => new QuotationListViewModel(_session, this, QuotationListPreset.Today)));
        items.Add(new NavItem("history", "Quotation History", "", () => new QuotationListViewModel(_session, this, QuotationListPreset.History)));
        // FU-1: Day 1 / 3 / 5 follow-ups of approved quotations
        items.Add(new NavItem("followups", "Follow-ups", "", () => new FollowUpsViewModel(_session, this)));
        if (proforma) items.Add(new NavItem("proforma", "Proforma Invoices", "", () => new QuotationListViewModel(_session, this, QuotationListPreset.Proforma)));
        if (_session.IsAdmin) items.Add(new NavItem("deleted", "Deleted", "", () => new DeletedQuotationsViewModel(_session, this)));
        items.Add(new NavItem("customers", "Customers", "", () => new CustomersViewModel(_session) { Navigator = this }, "Tally masters"));
        items.Add(new NavItem("products", "Products", "", () => new ProductsViewModel(_session) { Navigator = this }));
        // TI-1: Tally invoices by PO / references (administrator switch, off at first)
        if (_session.Settings?.Quotation.InvoicesPage == true) items.Add(new NavItem("invoices", "Invoices", "", () => new InvoicesViewModel(_session, this)));
        if (!viewOnly)
        {
            items.Add(new NavItem("tally", "Tally Connection", "", () => new TallyViewModel(_session), "System"));
            items.Add(new NavItem("gmail", "Gmail Connection", "", () => new GmailViewModel(_session, this)));
        }
        items.Add(new NavItem("mysettings", "My Settings", "", () => new MySettingsViewModel(_session) { OpenShortcuts = () => ShowShortcuts = true }, viewOnly ? "System" : ""));
        // Round 37: Settings only for the administrator (users could only read it); users keep My Settings.
        if (_session.IsAdmin) items.Add(new NavItem("settings", "Settings", "", () => new SettingsViewModel(_session, this)));
        if (_session.IsAdmin) items.Add(new NavItem("health", "Health", "", () => new HealthViewModel(_session, this))); // N11
        if (_session.IsAdmin) items.Add(new NavItem("diagnostics", "Diagnostics", "", () => new DiagnosticsViewModel(_session, this, () => _onLogout())));

        items = ApplyPins(items);
        NavItem.AssignHotKeys(items);
        if (items.Select(n => n.Key).SequenceEqual(NavItems.Select(n => n.Key))
            && items.Select(n => n.Section).SequenceEqual(NavItems.Select(n => n.Section))) return;
        NavItems.Clear();
        foreach (var n in items)
        {
            n.IsSelected = n.Key == _current?.NavKey;
            NavItems.Add(n);
        }
    }

    // ------------------------------------------------------------------ RM-2 (F): pinned pages, a page in a new window

    /// <summary>The pages pinned on this PC come first, under "Pinned"; the rest keep their order and headings.</summary>
    private List<NavItem> ApplyPins(List<NavItem> items)
    {
        var pins = _session.Config.PinnedPages.Where(k => items.Any(i => i.Key == k)).Distinct().ToList();
        if (pins.Count == 0) return items;
        var rest = new List<NavItem>();
        string carry = "";
        foreach (var item in items)
        {
            if (pins.Contains(item.Key))
            {
                if (item.HasSection && carry.Length == 0) carry = item.Section; // its heading goes to the next page of its group
                continue;
            }
            var section = item.HasSection ? item.Section : carry;
            carry = "";
            rest.Add(section == item.Section ? item : new NavItem(item.Key, item.Title, item.Shortcut, item.Factory, section));
        }
        if (rest.Count > 0 && !rest[0].HasSection) rest[0] = new NavItem(rest[0].Key, rest[0].Title, rest[0].Shortcut, rest[0].Factory, "All pages");
        var pinned = pins.Select((k, i) => items.First(n => n.Key == k) is var n
            ? new NavItem(n.Key, n.Title, n.Shortcut, n.Factory, i == 0 ? "Pinned" : "") : null!).ToList();
        return [.. pinned, .. rest];
    }

    public bool IsPinned(string key) => _session.Config.PinnedPages.Contains(key);

    /// <summary>Pin to the top of the menu / Unpin (kept on this PC).</summary>
    public void TogglePin(string key)
    {
        var pins = _session.Config.PinnedPages;
        if (!pins.Remove(key)) pins.Add(key);
        try { _session.Config.Save(); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        BuildMenu();
    }

    /// <summary>Open in a new window: a second app window on that page, same sign-in.</summary>
    public void OpenInNewWindow(string key)
    {
        var shell = new ShellViewModel(_session, _onLogout);
        var window = new Views.MainWindow { DataContext = new MainWindowViewModel(_session) { Content = shell }, Width = 1280, Height = 760 };
        window.Closed += (_, _) => shell.Dispose();
        window.Show();
        shell.Navigate(key);
    }

    /// <summary>Reads Settings once after signing in, for the proforma switch.</summary>
    private async Task ReadSwitchesAsync()
    {
        try
        {
            await _session.GetSettingsAsync();
            GreetAfterSignIn();
            await RefreshMenuCountsAsync(force: true);
        }
        catch (Exception)
        {
            // The menu stays without proforma invoices until settings can be read.
        }
    }

    private void OnSettingsChanged(object? sender, EventArgs e)
    {
        void Refresh()
        {
            BuildMenu();
            OnPropertyChanged(nameof(CompanyInitials));
        }
        if (Avalonia.Threading.Dispatcher.UIThread.CheckAccess()) Refresh();
        else Avalonia.Threading.Dispatcher.UIThread.Post(Refresh);
    }

    // ================================================================= automatic client updates (A2)

    /// <summary>Closes the program (replaced in tests).</summary>
    public static Action ExitApp { get; set; } = () =>
        (Avalonia.Application.Current?.ApplicationLifetime as Avalonia.Controls.ApplicationLifetimes.IClassicDesktopStyleApplicationLifetime)?.Shutdown();

    /// <summary>This program's version (e.g. 0.9.52).</summary>
    public static Version CurrentVersion { get; set; } = typeof(App).Assembly.GetName().Version ?? new Version(0, 0);

    /// <summary>
    /// The Quotation Server carries the newest client installer. When it is newer than this program:
    /// "Update now" / "Later" ("Later" is not offered when an administrator set "Clients must update").
    /// Update now downloads it, keeps unsaved work for next time, installs silently and opens the program again.
    /// </summary>
    public async Task CheckForUpdateAsync()
    {
        if (_session.IsPreview) return;
        // MU-1: a Mac asks for its own zipped app (Apple silicon or Intel); Windows for the setup.
        var platform = Services.MacSupport.IsMac ? Services.MacUpdater.Platform : null;
        ClientUpdateDto update;
        try { update = await _session.Api.ClientUpdateAsync(platform, _cts.Token); }
        catch { return; } // older server or no connection: try again next sign-in
        if (!Version.TryParse(update.Version, out var offered) || Normal(offered) <= Normal(CurrentVersion))
        {
            if (Services.MacSupport.IsMac && update.Version is null && platform is not null)
            {
                // An older server, or one installed without the Mac app: the Windows version tells whether one is out.
                try
                {
                    var windows = await _session.Api.ClientUpdateAsync(_cts.Token);
                    if (Version.TryParse(windows.Version, out var w) && Normal(w) > Normal(CurrentVersion))
                        Toast($"New version {Normal(w)} is available: install the Mac app by hand this time.", 10);
                }
                catch { }
            }
            return;
        }
        try
        {
            while (PendingPrompt is not null || PendingDialog is not null) await Task.Delay(500, _cts.Token);
        }
        catch (OperationCanceledException) { return; }
        var size = update.Size >= 1024 * 1024 ? $" ({update.Size / 1024.0 / 1024.0:0} MB)" : "";
        var now = await ConfirmAsync($"New version {Normal(offered)} is available",
            update.Required
                ? $"You have {Normal(CurrentVersion)}. Unsaved work is kept and opens again after the update."
                : $"You have {Normal(CurrentVersion)}. Update now{size}? Unsaved work is kept and opens again after the update.",
            "Update now", update.Required ? "Close app" : "Later");
        if (!now)
        {
            if (update.Required) { KeepWorkForNextTime(); ExitApp(); }
            return;
        }
        Toast("Downloading the update…", 30);
        var path = Path.Combine(Path.GetTempPath(), platform is null ? $"Quotation-Setup-{Normal(offered)}.exe" : $"Quotations-{Normal(offered)}.zip");
        try
        {
            await using (var file = File.Create(path)) await _session.Api.DownloadClientAsync(file, _cts.Token, platform);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            Toast("The update could not be downloaded: " + ex.Message, 10);
            return;
        }
        KeepWorkForNextTime();
        if (platform is not null)
        {
            // MU-1: the Mac app replaces itself (unzip, swap the .app, reopen); on failure: install it by hand, as before.
            if (Services.MacUpdater.Start(path)) ExitApp();
            else Toast("The update could not be installed by itself. Install the Mac app by hand.", 10);
            return;
        }
        if (!_session.Documents.RunInstaller(path, _session.Config.ServerUrl))
        {
            Toast("The update could not be started. Ask the administrator to install it by hand.", 10);
            return;
        }
        ExitApp();
    }

    private static Version Normal(Version v) => new(v.Major, v.Minor, Math.Max(0, v.Build));

    // ================================================================= navigation history
    // Works like a web browser: every page opened is remembered, Back (Alt+←, Esc, mouse back button) returns to the
    // previous page exactly as it was left (search text, filters, selection), Forward (Alt+→) undoes a Back.

    private sealed record PageEntry(string? NavKey, ViewModelBase Page);
    private enum Leave { Keep, Discard, Cancel }
    private const int MaxHistory = 30;
    private readonly List<PageEntry> _back = [];
    private readonly List<PageEntry> _forward = [];
    private PageEntry? _current;

    /// <summary>Shown while asking Save / Don't save / Cancel before leaving a page with unsaved changes.</summary>
    [ObservableProperty] private LeavePrompt? _pendingPrompt;

    public ObservableCollection<Crumb> Breadcrumbs { get; } = [];
    public bool CanGoBack => _back.Count > 0;
    public bool CanGoForward => _forward.Count > 0;
    public string BackToolTip => CanGoBack ? $"Back to {TitleOf(_back[^1])} (Alt+← or Esc)" : "Back";
    public string ForwardToolTip => CanGoForward ? $"Forward to {TitleOf(_forward[^1])} (Alt+→)" : "Forward";

    // ================================================================= folded menu (U1)

    [ObservableProperty] private bool _sidebarCollapsed;
    public string SidebarToggleTip => SidebarCollapsed ? "Show the menu" : "Hide the menu (icons only)";
    public string SidebarToggleText => SidebarCollapsed ? "Show menu" : "Hide menu";
    public string SidebarToggleIcon => SidebarCollapsed ? "M9,5 L16,12 L9,19 M4,5 L4,19" : "M15,5 L8,12 L15,19 M20,5 L20,19";
    partial void OnSidebarCollapsedChanged(bool value)
    {
        OnPropertyChanged(nameof(SidebarToggleTip));
        OnPropertyChanged(nameof(SidebarToggleIcon));
        OnPropertyChanged(nameof(SidebarToggleText));
        if (_session.Config.SidebarCollapsed == value) return;
        _session.Config.SidebarCollapsed = value;
        try
        {
            _session.Config.Save();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Only this PC's menu width depends on it.
        }
    }

    [RelayCommand]
    private void ToggleSidebar() => SidebarCollapsed = !SidebarCollapsed;

    [RelayCommand]
    public void Navigate(string key)
    {
        if (key == "followup")
        {
            _ = OpenAsync(null, () => new QuotationListViewModel(_session, this, QuotationListPreset.FollowUp));
            return;
        }
        var item = NavItems.FirstOrDefault(n => n.Key == key);
        if (item is null) return;
        _ = OpenAsync(item.Key, item.Factory);
    }

    public void OpenQuotation(Guid id) => _ = OpenAsync(OpenedFromKey(), () => new QuotationEditorViewModel(_session, this, id));

    public void OpenQuotation(Guid id, IReadOnlyList<Guid> list) =>
        _ = OpenAsync(OpenedFromKey(), () => new QuotationEditorViewModel(_session, this, id) { ListIds = list });

    /// <summary>Pages that open quotations: the side menu keeps them highlighted while the quotation is shown.</summary>
    private static readonly HashSet<string> OpeningPages = ["history", "today", "drafts", "proforma", "followups", "customers", "dashboard"];

    /// <summary>
    /// HL-1 (Round 50): a quotation opened from a list keeps that list highlighted in the side menu (Quotation History,
    /// Today's …); opened from anywhere else (Ctrl+K, a message, the customer card) Quotation History is highlighted.
    /// </summary>
    private string OpenedFromKey() => _current?.NavKey is { } key && OpeningPages.Contains(key) ? key : "history";

    /// <summary>
    /// Page Down / Page Up on a quotation opened from a list: the next / previous quotation of that list, in its place (Back
    /// still returns to the list). Unsaved changes are asked about first, as when leaving the page.
    /// </summary>
    public async Task<bool> StepQuotationAsync(int delta)
    {
        if (PendingPrompt is not null || _current is not { Page: QuotationEditorViewModel { ListIds: { Count: > 0 } list } editor } entry) return false;
        var index = editor.Id is { } id ? list.ToList().IndexOf(id) : -1;
        if (index < 0) return false;
        var next = index + delta;
        if (next < 0 || next >= list.Count)
        {
            Toast(delta > 0 ? "This is the last quotation in the list." : "This is the first quotation in the list.", 3);
            return false;
        }
        if (await LeaveCurrentAsync() == Leave.Cancel) return false;
        Release(entry);
        Show(new PageEntry(entry.NavKey, new QuotationEditorViewModel(_session, this, list[next]) { ListIds = list }), returned: false);
        return true;
    }

    public void OpenUnsavedQuotation(QuotationDto quotation, bool approve) =>
        _ = OpenAsync(null, () => new QuotationEditorViewModel(_session, this,
            new RecoverySnapshot(_session.Api.CurrentUser?.Username ?? "", DateTime.Now, quotation)) { ApproveWhenLoaded = approve });

    public void StartOver(bool proforma)
    {
        var item = NavItems.FirstOrDefault(n => n.Key == (proforma ? "newproforma" : "new"));
        if (item is null || _current is null || PendingPrompt is not null) return;
        Release(_current);
        Show(new PageEntry(item.Key, item.Factory()), returned: false);
    }

    public void NewQuotationFromInvoice(int customerId, TallyInvoiceDto invoice, bool todayRate)
    {
        if (!_session.MakesDocuments) return;
        Navigate("new");
        if (CurrentPage is QuotationEditorViewModel editor) _ = editor.StartFromInvoiceAsync(customerId, invoice, todayRate);
    }

    public void NewQuotation()
    {
        if (_session.MakesDocuments) Navigate("new");
    }

    /// <summary>Back one page; with no history, Back leads to the dashboard (like Esc to Gateway in Tally).</summary>
    [RelayCommand]
    public void GoBack()
    {
        if (CanGoBack) _ = StepBackAsync(1);
        else if (_current?.NavKey != "dashboard") Navigate("dashboard");
    }

    [RelayCommand]
    public void GoForward() => _ = StepForwardAsync();

    /// <summary>Clicking a breadcrumb goes back to that page.</summary>
    [RelayCommand]
    private void GoToCrumb(Crumb? crumb)
    {
        if (crumb is { StepsBack: > 0 }) _ = StepBackAsync(crumb.StepsBack);
    }

    [RelayCommand]
    private void AnswerPrompt(LeaveChoice choice) => PendingPrompt?.Choose(choice);

    // ================================================================= questions over the window

    /// <summary>The Yes/No question or input (e.g. seal PIN) shown over the window.</summary>
    [ObservableProperty] private ShellDialog? _pendingDialog;

    public async Task<bool> ConfirmAsync(string title, string message, string yes = "Yes", string no = "No") =>
        await ShowDialogAsync(new ShellDialog(title, message, yes, no)) is not null;

    public async Task<string?> AskAsync(string title, string message, string inputLabel, bool secret = false, string ok = "OK", bool stamp = false) =>
        await ShowDialogAsync(new ShellDialog(title, message, ok, "Cancel", inputLabel, secret, stamp));

    private async Task<string?> ShowDialogAsync(ShellDialog dialog)
    {
        PendingDialog?.Choose(false);
        PendingDialog = dialog;
        try { return await dialog.Answer ? dialog.Input : null; }
        finally { if (PendingDialog == dialog) PendingDialog = null; }
    }

    [RelayCommand]
    private void AnswerDialog(bool primary) => PendingDialog?.Choose(primary);

    /// <summary>Top-right menu: change my own password.</summary>
    [RelayCommand]
    private void ChangeMyPassword() => _ = OpenAsync(null, () => new ChangePasswordViewModel(_session, forced: false, onDone: GoBack));

    private async Task OpenAsync(string? navKey, Func<ViewModelBase> factory)
    {
        if (PendingPrompt is not null) return;
        var leave = await LeaveCurrentAsync();
        if (leave == Leave.Cancel) return;
        if (_current is { } current)
        {
            if (leave == Leave.Keep) _back.Add(current);
            else Release(current);
        }
        while (_back.Count > MaxHistory)
        {
            Release(_back[0]);
            _back.RemoveAt(0);
        }
        foreach (var e in _forward) Release(e);
        _forward.Clear();
        Show(new PageEntry(navKey, factory()), returned: false);
    }

    private async Task StepBackAsync(int steps)
    {
        if (PendingPrompt is not null || steps < 1 || _back.Count < steps || _current is null) return;
        var leave = await LeaveCurrentAsync();
        if (leave == Leave.Cancel) return;
        if (leave == Leave.Keep) _forward.Add(_current);
        else Release(_current);
        for (var i = 1; i < steps; i++)
        {
            _forward.Add(_back[^1]);
            _back.RemoveAt(_back.Count - 1);
        }
        var target = _back[^1];
        _back.RemoveAt(_back.Count - 1);
        Show(target, returned: true);
    }

    private async Task StepForwardAsync()
    {
        if (PendingPrompt is not null || _forward.Count == 0 || _current is null) return;
        var leave = await LeaveCurrentAsync();
        if (leave == Leave.Cancel) return;
        if (leave == Leave.Keep) _back.Add(_current);
        else Release(_current);
        var target = _forward[^1];
        _forward.RemoveAt(_forward.Count - 1);
        Show(target, returned: true);
    }

    /// <summary>Asks before leaving unsaved work. Completes synchronously when there is nothing to ask.</summary>
    private async Task<Leave> LeaveCurrentAsync()
    {
        if (_current?.Page is not IUnsavedChangesPage { HasUnsavedChanges: true } page) return Leave.Keep;
        var prompt = new LeavePrompt(TitleOf(_current));
        PendingPrompt = prompt;
        LeaveChoice choice;
        try { choice = await prompt.Answer; }
        finally { PendingPrompt = null; }
        return choice switch
        {
            LeaveChoice.Save => await page.SaveChangesAsync() ? Leave.Keep : Leave.Cancel,
            LeaveChoice.DontSave => Discard(page),
            _ => Leave.Cancel,
        };
    }

    private static Leave Discard(IUnsavedChangesPage page)
    {
        page.DiscardChanges();
        return Leave.Discard;
    }

    // ================================================================= messages in the corner

    public ObservableCollection<ToastItem> Toasts { get; } = [];

    /// <summary>A corner message with a bold green first line (Greetings: "Alhamdulillah").</summary>
    public void Toast(string title, string message) => Show(new ToastItem(message) { Title = title }, 6);

    // ================================================================= greetings (administrator switch)

    /// <summary>The hidden XO game (Ctrl+Alt+Shift+X); null when closed. The score lasts while the app is open.</summary>
    [ObservableProperty] private XoGameViewModel? _xoGame;
    private XoGameViewModel? _xoKept;

    [RelayCommand]
    private void OpenXo()
    {
        // Only when the administrator has switched the game on (Settings).
        if (_session.Settings?.Quotation.XoGame == true) XoGame ??= _xoKept ??= new XoGameViewModel();
    }

    [RelayCommand]
    private void CloseXo() => XoGame = null;

    /// <summary>The greeting in the middle of the window (null = none).</summary>
    [ObservableProperty] private GreetingCard? _greeting;

    private bool GreetingsOn => _session.Settings?.Quotation.Greetings == true;
    private string FirstName => UserDisplay.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? "";

    /// <summary>Shows a greeting for a moment; it goes by itself and never blocks a click.</summary>
    public async Task GreetAsync(GreetingCard card, int milliseconds)
    {
        Greeting = card;
        await Task.Delay(milliseconds);
        if (Greeting == card) Greeting = null;
    }

    /// <summary>After signing in: "Assalamu Alaikum" (when Greetings are on).</summary>
    private void GreetAfterSignIn()
    {
        if (!GreetingsOn || _greeted) return;
        _greeted = true;
        _ = GreetAsync(new GreetingCard("السلام عليكم", $"Assalamu Alaikum, {FirstName}".TrimEnd(',', ' '),
            DateTime.Today.ToString("dddd, d MMMM yyyy")), 2000);
    }

    private bool _greeted;

    /// <summary>Shows a short message in the bottom-right corner for a few seconds.</summary>
    public void Toast(string message, int seconds = 5)
    {
        if (string.IsNullOrWhiteSpace(message)) return;
        Show(new ToastItem(message), seconds);
    }

    public void Toast(string message, string actionText, Action action, int seconds = 8) =>
        Show(new ToastItem(message, actionText, action), seconds);

    private void Show(ToastItem item, int seconds)
    {
        Toasts.Add(item);
        while (Toasts.Count > 3) Toasts.RemoveAt(0);
        _ = RemoveLaterAsync(item, seconds);
    }

    /// <summary>The button on a corner message (Undo …): runs it and closes the message.</summary>
    [RelayCommand]
    private void ToastAction(ToastItem? item)
    {
        if (item is null) return;
        Toasts.Remove(item);
        item.Action?.Invoke();
    }

    /// <summary>TX-1: the ✕ on a corner message fades it out at once, without running its action.</summary>
    [RelayCommand]
    private async Task CloseToastAsync(ToastItem? item)
    {
        if (item is null || !Toasts.Contains(item)) return;
        item.IsLeaving = true;
        try { await Task.Delay(TimeSpan.FromMilliseconds(220), _cts.Token); } catch (OperationCanceledException) { }
        Toasts.Remove(item);
    }

    private async Task RemoveLaterAsync(ToastItem item, int seconds)
    {
        try { await Task.Delay(TimeSpan.FromSeconds(seconds), _cts.Token); } catch (OperationCanceledException) { }
        item.IsLeaving = true; // fades out
        try { await Task.Delay(TimeSpan.FromMilliseconds(220), _cts.Token); } catch (OperationCanceledException) { }
        Toasts.Remove(item);
    }

    // ================================================================= unsaved work after a crash

    /// <summary>
    /// After a power cut, a crash or closing without saving: the quotation that was being worked on (kept on this PC) opens by
    /// itself, still unsaved, with a message in the corner. No question is asked and no number is used until it is saved.
    /// </summary>
    private async Task OfferRecoveryAsync()
    {
        if (!_session.MakesDocuments) return;
        if (_session.Api.CurrentUser?.Username is not { } user) return;
        // BX-19 (Round 48): every unsaved quotation kept on this PC opens again (the newest last, so it is on screen)
        var copies = RecoveryStore.For(_session.Config).LoadAll(user).Take(5).Reverse().ToList();
        foreach (var snap in copies)
        {
            var q = snap.Quotation;
            var what = string.IsNullOrWhiteSpace(q.Buyer.Name) ? (q.Number ?? "your quotation") : q.Buyer.Name;
            Toast($"Last quotation restored: {what}, {q.Lines.Count} line{(q.Lines.Count == 1 ? "" : "s")}.", 8);
            await OpenAsync(null, () => new QuotationEditorViewModel(_session, this, snap));
        }
    }

    private void Show(PageEntry entry, bool returned)
    {
        _current = entry;
        foreach (var n in NavItems) n.IsSelected = n.Key == entry.NavKey;
        CurrentPage = entry.Page;
        if (returned && entry.Page is IReturnablePage page) page.OnReturnedTo();
        UpdateHistoryState();
    }

    /// <summary>
    /// Round 39 (RD-9): the top-bar search hides on pages that have their own search box (History, Drafts, Today,
    /// Customers, Products; the Deleted page has no search of its own, so it keeps the top one).
    /// </summary>
    public bool ShowGlobalSearch => CurrentPage is not (QuotationListViewModel or CustomersViewModel or ProductsViewModel);

    private DateTime _countsAt = DateTime.MinValue;

    /// <summary>N11: the count on the menu (health problems), at most once a minute (FC-1: none on Follow-ups).</summary>
    public async Task RefreshMenuCountsAsync(bool force = false)
    {
        _ = SharedDictionary.SyncAsync(_session, force); // SD-2: the shared words (every 10 minutes)
        if (!force && DateTime.UtcNow - _countsAt < TimeSpan.FromMinutes(1)) return;
        _countsAt = DateTime.UtcNow;
        try
        {
            // FC-1 (Round 50): no count on the Follow-ups menu entry (the page itself shows what is due).
            if (NavItems.FirstOrDefault(n => n.Key == "health") is { } health)
            {
                var h = await _session.Api.HealthCheckAsync();
                var bad = h.Cards.Count(c => c.State == "Problem");
                var check = h.Cards.Count(c => c.State == "Check");
                health.Count = bad + check;
                health.CountBrush = new Avalonia.Media.SolidColorBrush(Avalonia.Media.Color.Parse(bad > 0 ? "#D92D20" : "#E8890C"));
            }
        }
        catch (Exception)
        {
            // an older server, or not reachable: no counts
        }
    }

    // ---------------------------------------------------------------- GD-1 C (Round 54): "?" quick tips of the page

    [ObservableProperty] private bool _showPageTips;

    /// <summary>The tips of the page on the screen (the quotation page by its own key, lists by theirs).</summary>
    public PageTips CurrentTips => HelpContent.TipsFor(CurrentPage switch
    {
        QuotationEditorViewModel => "quotation",
        DashboardViewModel => "dashboard",
        FormaterViewModel => "formater",
        _ => _current?.NavKey,
    }) ?? (CurrentPage is QuotationListViewModel ? HelpContent.TipsFor("history")! : HelpContent.TipsFor("dashboard")!);

    public string PageTipsTitle => $"On this page: {CurrentTips.PageName}";
    public string PageTipsCount => $"{CurrentTips.Tips.Count} quick tips · press F1 for all keys";

    [RelayCommand]
    private void TogglePageTips()
    {
        OnPropertyChanged(nameof(CurrentTips));
        OnPropertyChanged(nameof(PageTipsTitle));
        OnPropertyChanged(nameof(PageTipsCount));
        ShowPageTips = !ShowPageTips;
    }

    /// <summary>GD-1: "Open Help →" on the tips card: Help inside My Settings at the page's topic.</summary>
    [RelayCommand]
    private async Task OpenHelpAsync(string? topic)
    {
        ShowPageTips = false;
        topic ??= CurrentTips.TopicId;
        if (CurrentPage is not MySettingsViewModel && NavItems.FirstOrDefault(n => n.Key == "mysettings") is { } item)
            await OpenAsync(item.Key, item.Factory);
        if (CurrentPage is MySettingsViewModel mine) mine.OpenTopic(topic);
    }

    /// <summary>GM-1 (Round 54): the quotation / proforma page on the screen (its screen / PDF gear is in the top bar).</summary>
    public QuotationEditorViewModel? EditorPage => CurrentPage as QuotationEditorViewModel;
    public bool ShowPageGear => EditorPage is not null;

    partial void OnCurrentPageChanged(ViewModelBase? oldValue, ViewModelBase? newValue)
    {
        _ = RefreshMenuCountsAsync();
        OnPropertyChanged(nameof(ShowGlobalSearch));
        OnPropertyChanged(nameof(EditorPage));
        OnPropertyChanged(nameof(ShowPageGear));
        ShowPageTips = false;
        if (oldValue is not null) oldValue.PropertyChanged -= OnPagePropertyChanged;
        if (newValue is not null) newValue.PropertyChanged += OnPagePropertyChanged;
        // A quotation counts as open (for "… also has this open") only while it is on the screen, not while it waits for Back
        if (oldValue is QuotationEditorViewModel hidden && !ReferenceEquals(hidden, newValue)) hidden.PageHidden();
        if (newValue is QuotationEditorViewModel shown) shown.PageShown();
        UpdateKeyBar(newValue);
    }

    private bool _syncingTally;

    /// <summary>
    /// Round 38 (F9-1): F9 anywhere starts "Sync changes" (the light sync, only what changed in Tally; Tally is only read).
    /// The page being typed is not touched; messages tell when it starts and ends.
    /// </summary>
    public async Task SyncTallyChangesAsync()
    {
        if (_syncingTally)
        {
            Toast("A sync is already running.");
            return;
        }
        _syncingTally = true;
        Toast("Syncing with Tally…");
        try
        {
            var run = await _session.Api.StartSyncAsync(Core.Domain.SyncKind.Incremental, wait: true, _cts.Token);
            Toast(run is { Status: Core.Domain.SyncStatus.Failed } ? "Tally sync failed: " + run.Message
                : run is null ? "Tally sync done."
                : $"Tally sync done: {run.ProductsChanged} items, {run.CustomersChanged} customers changed.");
        }
        catch (Quotation.ApiClient.ApiException ex) when (ex.Status == System.Net.HttpStatusCode.Conflict)
        {
            Toast("A sync is already running.");
        }
        catch (OperationCanceledException) when (!_cts.IsCancellationRequested)
        {
            Toast("The Tally sync is still running on the server; it finishes by itself.");
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            Toast("Tally sync failed: " + ex.Message, 10);
        }
        finally { _syncingTally = false; }
    }

    /// <summary>The key bar on the right (Tally theme): the app's shortcuts, the ones this page uses in black, the others grey.</summary>
    public ObservableCollection<KeyBarItem> KeyBar { get; } = [];

    private void UpdateKeyBar(ViewModelBase? page)
    {
        var refresh = page is DashboardViewModel or QuotationListViewModel or CustomersViewModel or ProductsViewModel or GmailViewModel
            or TallyViewModel or AiInboxViewModel or DeletedQuotationsViewModel or DiagnosticsViewModel;
        var editor = page is QuotationEditorViewModel;
        var formater = page is FormaterViewModel;
        var ctrl = MacSupport.IsMac ? "⌘" : "Ctrl";
        var alt = MacSupport.IsMac ? "⌥" : "Alt";
        // Ctrl on Windows, ⌘ on a Mac (the Mac app has every Ctrl shortcut on ⌘ too).
        var C = MacSupport.Command;
        const Avalonia.Input.KeyModifiers A = Avalonia.Input.KeyModifiers.Alt, N = Avalonia.Input.KeyModifiers.None,
            S = Avalonia.Input.KeyModifiers.Shift;
        KeyBarItem[] keys =
        [
            new("F1", "Help / keys", Avalonia.Input.Key.F1, N, true),
            new("F5", "Refresh", Avalonia.Input.Key.F5, N, refresh),
            new("F9", "Sync Tally", Avalonia.Input.Key.F9, N, !_session.IsViewOnly),
            new(ctrl + "+F", "Search", Avalonia.Input.Key.F, C, true),
            new(alt + "+←", "Back", Avalonia.Input.Key.Left, A, CanGoBack),
            new(alt + "+→", "Forward", Avalonia.Input.Key.Right, A, CanGoForward),
            new(ctrl + "+P", "Print", Avalonia.Input.Key.P, C, editor || formater || page is QuotationListViewModel),
            new(alt + "+C", "Customer", Avalonia.Input.Key.C, A, editor),
            new("Ins", "Customer", Avalonia.Input.Key.Insert, N, editor),
            new(alt + "+I", "Item", Avalonia.Input.Key.I, A, editor),
            new(alt + "+P", "P&F", Avalonia.Input.Key.P, A, editor || formater),
            new(ctrl + "+S", "Save", Avalonia.Input.Key.S, C, editor),
            new(ctrl + "+N", "Clear", Avalonia.Input.Key.N, C, editor),
            new("Del", "Clear", Avalonia.Input.Key.Delete, N, editor),
            new(ctrl + "+Enter", "Save", Avalonia.Input.Key.Enter, C, editor), // AB-3 (Round 50): approve + PDF
            new(ctrl + "+Enter", "Approve", Avalonia.Input.Key.Enter, C, formater),
            new("F11", "Preview", Avalonia.Input.Key.F11, N, editor || formater),
            new(ctrl + "+Shift+S", "Save PDF", Avalonia.Input.Key.S, C | S, editor),
            new(ctrl + "+Shift+C", "Copy PDF", Avalonia.Input.Key.C, C | S, editor),
            new(ctrl + "+Shift+D", "Duplicate", Avalonia.Input.Key.D, C | S, editor),
            new(alt + "+S", "Seal", Avalonia.Input.Key.S, A, editor && page is QuotationEditorViewModel { CanSeal: true }),
            new(ctrl + "+O", "Open PDF", Avalonia.Input.Key.O, C, editor),
            new(ctrl + "+W", "WhatsApp", Avalonia.Input.Key.W, C, editor),
            new(ctrl + "+G", "Next problem", Avalonia.Input.Key.G, C, formater),
        ];
        KeyBar.Clear();
        foreach (var k in keys) KeyBar.Add(k);
    }

    private void OnPagePropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ITitledPage.Title)) UpdateHistoryState();
        // Page messages ("Saved …", "PDF saved to …") appear in the corner; errors stay on the page.
        // (AI Inbox, Tally and Gmail show progress messages on their own page instead.)
        if (e.PropertyName == nameof(ViewModelBase.InfoMessage) && sender is ViewModelBase { InfoMessage: { Length: > 0 } info }
            && sender is not (AiInboxViewModel or TallyViewModel or GmailViewModel)) Toast(info);
    }

    private void UpdateHistoryState()
    {
        Breadcrumbs.Clear();
        var shown = Math.Min(_back.Count, 3);
        for (var i = _back.Count - shown; i < _back.Count; i++) Breadcrumbs.Add(new Crumb(TitleOf(_back[i]), _back.Count - i));
        if (_current is not null) Breadcrumbs.Add(new Crumb(TitleOf(_current), 0));
        OnPropertyChanged(nameof(CanGoBack));
        OnPropertyChanged(nameof(CanGoForward));
        OnPropertyChanged(nameof(BackToolTip));
        OnPropertyChanged(nameof(ForwardToolTip));
        UpdateKeyBar(CurrentPage);
    }

    private string TitleOf(PageEntry entry) =>
        entry.Page is ITitledPage { Title.Length: > 0 } titled ? titled.Title
            : NavItems.FirstOrDefault(n => n.Key == entry.NavKey)?.Title ?? "";

    private static void Release(PageEntry entry)
    {
        if (entry.Page is IDisposable d) d.Dispose();
    }

    // ---------------------------------------------------------------- top search: jump by number

    /// <summary>Quotations whose number matches the typed number ("142" or "TSQ2627-142"): this year's first, quotations before proformas.</summary>
    public ObservableCollection<NumberMatchViewModel> NumberMatches { get; } = [];

    [ObservableProperty] private bool _isSearchFocused;
    private CancellationTokenSource? _numberCts;

    public bool ShowNumberMatches => IsSearchFocused && NumberMatches.Count > 0;
    public string SearchAllText => $"Search all quotations for “{GlobalSearch.Trim()}”";
    public static TimeSpan NumberLookupDelay { get; set; } = TimeSpan.FromMilliseconds(200);

    partial void OnIsSearchFocusedChanged(bool value) => OnPropertyChanged(nameof(ShowNumberMatches));

    partial void OnGlobalSearchChanged(string value)
    {
        OnPropertyChanged(nameof(SearchAllText));
        _numberCts?.Cancel();
        var cts = _numberCts = new CancellationTokenSource();
        if (NumberQuery(value) is null)
        {
            SetNumberMatches([]);
            return;
        }
        _ = LookUpNumberAsync(value, cts.Token);
    }

    /// <summary>"142" → (142, null); "TSQ2627-142" → (null, "TSQ2627-142"); other text → null (a normal search).</summary>
    public static (int? Sequence, string? FullNumber)? NumberQuery(string? text)
    {
        var t = (text ?? "").Trim();
        if (t.Length == 0 || t.Length > 30 || t.Contains(' ')) return null;
        if (t.Length <= 6 && t.All(char.IsDigit)) return int.TryParse(t, out var n) && n > 0 ? (n, null) : null;
        // A full number has letters and digits, and ends in digits (TSQ2627-142, TSQ/25-26/0142).
        if (t.Any(char.IsLetter) && char.IsDigit(t[^1])) return (null, t);
        return null;
    }

    private async Task LookUpNumberAsync(string text, CancellationToken ct)
    {
        try
        {
            await Task.Delay(NumberLookupDelay, ct);
            var found = await FindByNumberAsync(text, ct);
            if (!ct.IsCancellationRequested) SetNumberMatches(found);
        }
        catch (OperationCanceledException) { }
        catch (Exception) { if (!ct.IsCancellationRequested) SetNumberMatches([]); }
    }

    private async Task<List<NumberMatchViewModel>> FindByNumberAsync(string text, CancellationToken ct)
    {
        if (NumberQuery(text) is not { } query) return [];
        List<QuotationSummaryDto> rows;
        if (query.Sequence is { } seq)
        {
            rows = (await _session.Api.QuotationsAsync(take: 20, ct: ct, sequence: seq))
                .Where(r => r.Number is { } n && TrailingNumber(n) == seq).ToList();
        }
        else
        {
            var wanted = Compact(query.FullNumber!);
            rows = (await _session.Api.QuotationsAsync(query.FullNumber, take: 20, ct: ct))
                .Where(r => r.Number is { } n && Compact(n) == wanted).ToList();
        }
        var startMonth = _session.Settings?.Quotation.FinancialYearStartMonth ?? 4;
        var thisYear = FinancialYear.For(DateOnly.FromDateTime(DateTime.Today), startMonth);
        return rows
            .Select(r => (Row: r, Year: FinancialYear.For(r.Date, startMonth)))
            .OrderByDescending(x => x.Year.StartYear)
            .ThenBy(x => x.Row.DocType)
            .ThenByDescending(x => x.Row.Date)
            .Select(x => new NumberMatchViewModel(x.Row,
                x.Year.StartYear >= thisYear.StartYear ? "" : x.Year.StartYear == thisYear.StartYear - 1 ? "(last year)" : $"({x.Year.Label})"))
            .Take(8)
            .ToList();
    }

    private static int? TrailingNumber(string number)
    {
        var end = number.Length;
        var start = end;
        while (start > 0 && char.IsDigit(number[start - 1])) start--;
        return start < end && int.TryParse(number[start..end], out var n) ? n : null;
    }

    private static string Compact(string s) => new(s.Where(char.IsLetterOrDigit).Select(char.ToUpperInvariant).ToArray());

    private void SetNumberMatches(IReadOnlyList<NumberMatchViewModel> matches)
    {
        NumberMatches.Clear();
        foreach (var m in matches) NumberMatches.Add(m);
        if (NumberMatches.Count > 0) NumberMatches[0].IsHighlighted = true;
        OnPropertyChanged(nameof(ShowNumberMatches));
    }

    /// <summary>↑ / ↓ in the search box move the highlight through the matches.</summary>
    public void MoveNumberHighlight(int step)
    {
        if (NumberMatches.Count == 0) return;
        var i = NumberMatches.ToList().FindIndex(m => m.IsHighlighted);
        var next = Math.Clamp((i < 0 ? 0 : i) + step, 0, NumberMatches.Count - 1);
        for (var k = 0; k < NumberMatches.Count; k++) NumberMatches[k].IsHighlighted = k == next;
    }

    [RelayCommand]
    private void OpenNumberMatch(NumberMatchViewModel? match)
    {
        if (match is null) return;
        ClearSearch();
        OpenQuotation(match.Id);
    }

    /// <summary>The last line of the list: the usual search in Quotation History.</summary>
    [RelayCommand]
    private void SearchAll()
    {
        if (string.IsNullOrWhiteSpace(GlobalSearch)) return;
        var query = GlobalSearch.Trim();
        SetNumberMatches([]);
        _ = OpenAsync("history", () => new QuotationListViewModel(_session, this, QuotationListPreset.History, query));
    }

    /// <summary>CC-1: Quotation History searched for a customer's name.</summary>
    public void OpenHistory(string search) =>
        _ = OpenAsync("history", () => new QuotationListViewModel(_session, this, QuotationListPreset.History, search));

    /// <summary>RM-2 (C): the Customers page with this customer looked up.</summary>
    public void OpenCustomers(string search) =>
        _ = OpenAsync("customers", () => new CustomersViewModel(_session) { Navigator = this, Query = search });

    private void ClearSearch()
    {
        _numberCts?.Cancel();
        GlobalSearch = "";
        SetNumberMatches([]);
    }

    /// <summary>
    /// Enter in the top search box: a number opens its quotation straight away (the highlighted one when several share the
    /// number); anything else searches Quotation History by number, customer, GSTIN, product, reference or date.
    /// </summary>
    [RelayCommand]
    private async Task SearchAsync()
    {
        if (string.IsNullOrWhiteSpace(GlobalSearch)) return;
        if (NumberQuery(GlobalSearch) is not null)
        {
            if (NumberMatches.Count == 0)
            {
                // Enter pressed before the lookup finished: look it up now.
                _numberCts?.Cancel();
                try { SetNumberMatches(await FindByNumberAsync(GlobalSearch, CancellationToken.None)); }
                catch (Exception) { }
            }
            if ((NumberMatches.FirstOrDefault(m => m.IsHighlighted) ?? NumberMatches.FirstOrDefault()) is { } match)
            {
                OpenNumberMatch(match);
                return;
            }
        }
        SearchAll();
    }

    [RelayCommand]
    private async Task LogoutAsync()
    {
        if (!_cts.IsCancellationRequested)
        {
            if (PendingPrompt is not null || PendingDialog is not null) return;
            if (!await ConfirmAsync("Are you logging out, bro?", "", "Yes", "No")) return;
            KeepWorkForNextTime(); // unsaved work opens again at the next sign-in
        }
        Dispose();
        await _session.Api.LogoutAsync();
        _onLogout();
    }

    [RelayCommand]
    private Task RefreshStatusAsync() => LoadStatusAsync();

    private async Task PollStatusAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            await LoadStatusAsync();
            await ShowEveningSummaryIfDueAsync();
            try { await Task.Delay(TimeSpan.FromSeconds(30), ct); }
            catch (OperationCanceledException) { return; }
        }
    }

    /// <summary>
    /// Round 36: at the evening summary time (Settings → Features), an administrator's screen shows the day's summary once a
    /// day, with a WhatsApp button that opens WhatsApp with the summary typed.
    /// </summary>
    public async Task<bool> ShowEveningSummaryIfDueAsync(DateTime? now = null)
    {
        try
        {
            if (!_session.IsAdmin) return false;
            var settings = await _session.GetSettingsAsync();
            if (!settings.Quotation.EveningSummary) return false;
            var local = now ?? DateTime.Now;
            var due = TimeOnly.TryParseExact((settings.Quotation.EveningSummaryTime ?? "").Trim(), ["H:mm", "HH:mm"],
                System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var t) ? t : new TimeOnly(19, 0);
            var day = local.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
            if (TimeOnly.FromDateTime(local) < due || _session.Config.EveningSummaryShownDay == day) return false;
            var summary = await _session.Api.EveningSummaryAsync(DateOnly.FromDateTime(local));
            _session.Config.EveningSummaryShownDay = day;
            try { _session.Config.Save(); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            Toast(summary.Text, "WhatsApp", () => _session.Documents.OpenWhatsAppText(summary.Text), 60);
            return true;
        }
        catch (Exception ex) when (ex is ApiClient.ApiException or HttpRequestException or TaskCanceledException)
        {
            return false; // an older server, or not reachable just now
        }
    }

    /// <summary>The speed check: how long the server took to answer the last status check (every 30 seconds).</summary>
    [ObservableProperty] private int? _serverMs;

    public string SpeedText => !ServerReachable ? "⚡ no answer" : ServerMs is { } ms ? $"⚡ {ms} ms" : "";
    public bool SpeedOk => ServerReachable && ServerMs is < 300;
    public bool SpeedSlow => ServerReachable && ServerMs is >= 1000;
    public bool SpeedBad => !ServerReachable;

    partial void OnServerMsChanged(int? value) => NotifySpeed();
    partial void OnServerReachableChanged(bool value) => NotifySpeed();

    private void NotifySpeed()
    {
        OnPropertyChanged(nameof(SpeedText));
        OnPropertyChanged(nameof(SpeedOk));
        OnPropertyChanged(nameof(SpeedSlow));
        OnPropertyChanged(nameof(SpeedBad));
        NotifyHealth();
    }

    private async Task LoadStatusAsync()
    {
        try
        {
            Status = await _session.Api.StatusAsync(_cts.Token);
            ServerReachable = true;
            ServerState = ""; // the server address is in My Settings → Connection
            ServerMs = _session.Api.LastStatusTime is { } t ? (int)Math.Round(t.TotalMilliseconds) : null;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            ServerReachable = false;
            ServerState = "Quotation Server unreachable";
            ServerMs = null;
        }
    }

    /// <summary>
    /// Closing the window: "Bro, are you trying to close?" (No / Yes). Unsaved work is not asked about: it is kept
    /// on this PC and opens by itself next time. True when the app may close.
    /// </summary>
    public async Task<bool> ConfirmCloseAsync()
    {
        if (_cts.IsCancellationRequested) return true;
        if (PendingPrompt is not null || PendingDialog is not null) return false; // already asking something
        if (!await ConfirmAsync("Bro, are you trying to close?", "", "Yes", "No")) return false;
        KeepWorkForNextTime();
        // Greetings on: "JazakAllah Khair" for a second, then the window closes.
        if (GreetingsOn) await GreetAsync(new GreetingCard("جزاك الله خيرا", "JazakAllah Khair", $"See you next time, {FirstName}".TrimEnd(',', ' ')), 1000);
        return true;
    }

    /// <summary>Windows is shutting down: no questions; unsaved work is kept on the PC for next time.</summary>
    public void KeepWorkForNextTime()
    {
        if (_current?.Page is QuotationEditorViewModel editor) editor.KeepRecoveryCopy();
    }

    public void Dispose()
    {
        if (!_cts.IsCancellationRequested) _cts.Cancel();
        _session.SettingsChanged -= OnSettingsChanged;
        _session.BackgroundPictureChanged -= OnBackgroundPictureChanged;
        if (Avalonia.Application.Current is { } app) app.ActualThemeVariantChanged -= OnThemeChanged;
        ThemeService.ColoursChanged -= OnColoursChanged;
        PendingPrompt?.Choose(LeaveChoice.Cancel);
        PendingDialog?.Choose(false);
    }
}
