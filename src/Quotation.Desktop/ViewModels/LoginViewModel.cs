using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Quotation.Desktop.Services;

namespace Quotation.Desktop.ViewModels;

public sealed partial class LoginViewModel : ViewModelBase
{
    private readonly AppSession _session;
    private readonly Action _onLoggedIn;

    [ObservableProperty] private string _serverUrl;
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsPreview), nameof(ShowPassword), nameof(SignInText))]
    private string _username;
    /// <summary>PM-1: "test" as the username opens the preview with sample data (no password, no server).</summary>
    public bool IsPreview => Services.PreviewMode.IsPreviewName(Username);
    public bool ShowPassword => !IsPreview;
    public string SignInText => IsPreview ? "Open preview" : "Sign in";
    [ObservableProperty] private string _password = "";
    [ObservableProperty] private string? _serverStatus;
    /// <summary>The server address is hidden behind "Server settings"; it opens by itself when the server cannot be reached.</summary>
    [ObservableProperty] private bool _showServer;

    /// <summary>The company name from Settings → Company (remembered on this PC after the first sign-in), else "Quotations".</summary>
    public string CompanyName => string.IsNullOrWhiteSpace(_session.Config.CompanyName) ? "Quotations" : _session.Config.CompanyName.Trim();

    /// <summary>The first letters of the first two words of the company name ("T.SAIFUDDIN &amp; CO." → "TS").</summary>
    public string CompanyInitials => Services.CompanyLetters.Of(CompanyName == "Quotations" ? "" : CompanyName);

    /// <summary>The time of day (replaced in tests).</summary>
    public static Func<DateTime> Now { get; set; } = () => DateTime.Now;

    /// <summary>Good morning (before 12), Good afternoon (before 5 pm), Good evening.</summary>
    public string Greeting => Now().Hour switch
    {
        < 12 => "Good morning",
        < 17 => "Good afternoon",
        _ => "Good evening",
    };

    [RelayCommand]
    private void ToggleServer() => ShowServer = !ShowServer;

    public LoginViewModel(AppSession session, Action onLoggedIn)
    {
        _session = session;
        _onLoggedIn = onLoggedIn;
        _serverUrl = session.Config.ServerUrl;
        // The last Standard user of this PC is filled in; the administrator's name never is.
        var last = session.Config.LastUsername.Trim();
        _username = last.Equals("admin", StringComparison.OrdinalIgnoreCase) ? "" : last;
    }

    [RelayCommand]
    private async Task TestServerAsync()
    {
        await RunAsync(async () =>
        {
            ApplyServerUrl();
            var health = await _session.Api.HealthAsync();
            ServerStatus = $"Connected to Quotation Server v{health.Version}";
        });
    }

    /// <summary>How the last sign-in ended (only a wrong password shakes its box).</summary>
    public SignInResult LastResult { get; private set; } = SignInResult.Other;

    /// <summary>LA-5 / LA-6: the screen shows the answer (a tick); awaited before the app opens, never set without a screen.</summary>
    public Func<SignInResult, Task>? Answered { get; set; }

    private async Task AnswerAsync(SignInResult result)
    {
        LastResult = result;
        if (Answered is not { } answered) return;
        IsBusy = true; // no second click while the tick is drawn
        try
        {
            await answered(result);
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task LoginAsync()
    {
        LastResult = SignInResult.Other;
        if (IsPreview)
        {
            // PM-1: never contacts the server (works with no server address or the server off).
            _session.StartPreview();
            if (await RunAsync(() => _session.Api.LoginAsync(Services.PreviewMode.UserName, "preview")))
            {
                await AnswerAsync(SignInResult.Ok);
                _onLoggedIn();
            }
            else await AnswerAsync(SignInResult.Other);
            return;
        }
        if (_session.IsPreview) _session.EndPreview();
        if (string.IsNullOrWhiteSpace(Username) || string.IsNullOrEmpty(Password))
        {
            ErrorMessage = "Enter username and password.";
            return;
        }
        ShowNetworkInfo = false;
        IsNetworkCardOpen = false;
        var unreachable = false;
        var ok = await RunAsync(async () =>
        {
            ApplyServerUrl();
            try
            {
                await _session.Api.LoginAsync(Username.Trim(), Password);
            }
            catch (Quotation.ApiClient.ApiException ex) when (ex.IsConnectionFailure)
            {
                ShowServer = true; // the server could not be reached: show where the app looks for it
                unreachable = true;
                throw;
            }
            catch (Quotation.ApiClient.ApiException ex) when (ex.IsUnauthorized)
            {
                LastResult = SignInResult.WrongPassword;
                throw;
            }
            if (_session.Api.CurrentUser?.Role != Core.Domain.UserRole.Admin)
            {
                // Remembered for next time; an administrator signing in keeps this PC's user name as it was.
                _session.Config.LastUsername = Username.Trim();
                _session.Config.Save();
            }
        });
        Password = "";
        await AnswerAsync(ok ? SignInResult.Ok : LastResult);
        if (ok)
        {
            _onLoggedIn();
            return;
        }
        if (unreachable) StartNetworkCheck();
    }

    // ------------------------------------------------------------------ NW-1: why the server cannot be reached (ⓘ)

    /// <summary>Only after a sign-in that could not reach the server: the short line and the red ⓘ.</summary>
    [ObservableProperty] private bool _showNetworkInfo;
    [ObservableProperty] private bool _isNetworkCardOpen;
    [ObservableProperty] private bool _networkChecking;
    /// <summary>What this PC found (bold first line of the red box).</summary>
    [ObservableProperty] private string _networkFound = "";
    /// <summary>A second, plain line in the red box (the most likely reason).</summary>
    [ObservableProperty] private string _networkWhy = "";
    [ObservableProperty] private string _networkFixTitle = "";
    [ObservableProperty] private IReadOnlyList<string> _networkSteps = [];
    /// <summary>The working address when the server PC got a new one ("Use the new address").</summary>
    [ObservableProperty] private string? _networkNewUrl;
    public bool HasNetworkNewUrl => NetworkNewUrl is not null;
    partial void OnNetworkNewUrlChanged(string? value) => OnPropertyChanged(nameof(HasNetworkNewUrl));

    /// <summary>The check itself (tests replace it).</summary>
    public static Func<Uri, CancellationToken, Task<Quotation.ApiClient.ReachResult>> Check { get; set; } =
        (uri, ct) => Quotation.ApiClient.ServerReachability.CheckAsync(uri, ct);

    private CancellationTokenSource? _networkCts;

    private void StartNetworkCheck()
    {
        ErrorMessage = "Can't reach the server.";
        ShowNetworkInfo = true;
        NetworkChecking = true;
        NetworkFound = "Checking the network…";
        NetworkWhy = "";
        NetworkFixTitle = "";
        NetworkSteps = [];
        NetworkNewUrl = null;
        _networkCts?.Cancel();
        _networkCts = new CancellationTokenSource();
        var token = _networkCts.Token;
        if (!Uri.TryCreate(ServerUrl, UriKind.Absolute, out var uri))
        {
            NetworkChecking = false;
            NetworkFound = "The server address is not valid.";
            return;
        }
        _ = RunCheckAsync(uri, token);
    }

    private async Task RunCheckAsync(Uri uri, CancellationToken token)
    {
        Quotation.ApiClient.ReachResult result;
        try
        {
            result = await Check(uri, token);
        }
        catch (Exception ex) when (ex is OperationCanceledException or System.Net.Sockets.SocketException or InvalidOperationException)
        {
            return;
        }
        if (token.IsCancellationRequested) return;
        Describe(result);
        NetworkChecking = false;
    }

    /// <summary>The card's words for each case.</summary>
    public void Describe(Quotation.ApiClient.ReachResult r)
    {
        var pc = string.IsNullOrEmpty(r.PcName) ? "The server PC" : $"The server PC \"{r.PcName}\"";
        NetworkNewUrl = null;
        switch (r.Case)
        {
            case Quotation.ApiClient.ReachCase.Blocked:
                NetworkFound = $"{pc} answers on the network, but the Quotation Server on it does not (port {PortOf(r)} is blocked).";
                NetworkWhy = "Most likely: after a restart, Windows set the server PC's network to Public, which blocks other PCs.";
                NetworkFixTitle = "How to fix it (on the server PC)";
                NetworkSteps = ["1. Settings → Network & Internet → your network → Properties", "2. Network profile type: Private",
                    "3. Come back here and press Sign in"];
                break;
            case Quotation.ApiClient.ReachCase.NotStarted:
                NetworkFound = $"{pc} answers, but the Quotation Server on it is not running.";
                NetworkWhy = "It may still be starting after a restart, or it stopped.";
                NetworkFixTitle = "How to fix it (on the server PC)";
                NetworkSteps = ["1. Wait a minute and press Sign in again", "2. Still not: restart the server PC",
                    "3. On the server PC, http://localhost:5080 should open in a browser"];
                break;
            case Quotation.ApiClient.ReachCase.NewAddress:
                NetworkFound = $"The server is not at {r.Host} any more, but this PC found it at {AddressOf(r.NewServerUrl)}" +
                               (string.IsNullOrEmpty(r.PcName) ? "." : $" (\"{r.PcName}\").");
                NetworkWhy = "The server PC got a new address from the router after the restart.";
                NetworkFixTitle = "How to fix it";
                NetworkSteps = ["1. Press \"Use the new address\" below", "2. To stop it happening again, give the server PC a fixed address in the router"];
                NetworkNewUrl = r.NewServerUrl;
                break;
            case Quotation.ApiClient.ReachCase.AnswersNow:
                NetworkFound = "The server answers now.";
                NetworkWhy = "It was a moment's trouble (the server may have been starting).";
                NetworkFixTitle = "What to do";
                NetworkSteps = ["Press Sign in again"];
                break;
            default:
                NetworkFound = $"Nothing answers at {r.Host}.";
                NetworkWhy = "The server PC is switched off, or this PC is not on the office network.";
                NetworkFixTitle = "How to fix it";
                NetworkSteps = ["1. Switch the server PC on and wait until Windows has started", "2. Check that this PC is on the office Wi-Fi / network",
                    "3. Press Sign in again"];
                break;
        }
    }

    private int PortOf(Quotation.ApiClient.ReachResult r) => Uri.TryCreate(ServerUrl, UriKind.Absolute, out var u) ? u.Port : 5080;
    private static string AddressOf(string? url) => Uri.TryCreate(url, UriKind.Absolute, out var u) ? u.Host : url ?? "";

    /// <summary>The other cases, in grey under the one found.</summary>
    public static IReadOnlyList<string> OtherCases { get; } =
    [
        "• Server PC found but blocked → set its network to Private",
        "• Server PC at a new address → \"Use the new address\"",
        "• Server PC found, server not started → restart the server PC",
        "• Nothing answers → the server PC is off, or not on this network",
    ];

    [RelayCommand]
    private void ToggleNetworkCard() => IsNetworkCardOpen = !IsNetworkCardOpen;

    [RelayCommand]
    private void CloseNetworkCard() => IsNetworkCardOpen = false;

    [RelayCommand]
    private async Task UseNewAddressAsync()
    {
        if (NetworkNewUrl is not { } url) return;
        ServerUrl = url;
        IsNetworkCardOpen = false;
        if (!string.IsNullOrEmpty(Password)) await LoginAsync();
        else
        {
            ShowNetworkInfo = false;
            ErrorMessage = "New server address set: type the password and press Sign in.";
        }
    }

    private void ApplyServerUrl()
    {
        var url = ServerUrl.Trim();
        if (!url.StartsWith("http", StringComparison.OrdinalIgnoreCase)) url = "http://" + url;
        if (!Uri.TryCreate(url, UriKind.Absolute, out _)) throw new InvalidOperationException("Server address is not valid.");
        if (!string.Equals(url, _session.Api.BaseAddress?.ToString().TrimEnd('/'), StringComparison.OrdinalIgnoreCase))
        {
            _session.Reconnect(url);
        }
        ServerUrl = url;
    }
}
