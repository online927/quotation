using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Quotation.Contracts;
using Quotation.Core.Domain;
using Quotation.Desktop.Services;

namespace Quotation.Desktop.ViewModels;

/// <summary>
/// Round 44 (N11): the administrators' Health page: each part of the system ✓ OK / Check / Problem with a fix button
/// where one helps, the apps seen on the PCs and the last problems from the server log. Refreshes every minute.
/// </summary>
public sealed partial class HealthViewModel : ViewModelBase, ITitledPage, IDisposable
{
    private readonly AppSession _session;
    private readonly INavigator _navigator;
    private readonly Avalonia.Threading.DispatcherTimer _timer;

    public HealthViewModel(AppSession session, INavigator navigator)
    {
        _session = session;
        _navigator = navigator;
        _timer = new Avalonia.Threading.DispatcherTimer { Interval = TimeSpan.FromMinutes(1) };
        _timer.Tick += (_, _) => _ = LoadAsync();
        _timer.Start();
        _ = LoadAsync();
    }

    public string Title => "Health";
    public ObservableCollection<HealthCardViewModel> Cards { get; } = [];
    public ObservableCollection<ClientSeenDto> Apps { get; } = [];
    public ObservableCollection<string> Problems { get; } = [];
    [ObservableProperty] private bool _showApps;
    [ObservableProperty] private string _summary = "";
    public bool NoProblems => Problems.Count == 0;

    [RelayCommand]
    public Task LoadAsync() => RunAsync(async () =>
    {
        var h = await _session.Api.HealthCheckAsync();
        Cards.Clear();
        foreach (var c in h.Cards) Cards.Add(new HealthCardViewModel(c));
        Apps.Clear();
        foreach (var a in h.Apps) Apps.Add(a);
        Problems.Clear();
        foreach (var p in h.Problems) Problems.Add(p);
        OnPropertyChanged(nameof(NoProblems));
        var bad = h.Cards.Count(c => c.State == "Problem");
        var check = h.Cards.Count(c => c.State == "Check");
        Summary = bad + check == 0 ? "Everything is OK." : $"{bad} problem{(bad == 1 ? "" : "s")} · {check} to check";
    });

    [RelayCommand]
    private async Task FixAsync(HealthCardViewModel? card)
    {
        if (card is null) return;
        switch (card.Card.Fix)
        {
            case "Backup":
                if (await RunAsync(() => _session.Api.BackupNowAsync())) _navigator.Toast("Backup made.");
                break;
            case "Drive":
                _navigator.Navigate("settings");
                return;
            case "Sync":
                if (await RunAsync(() => _session.Api.StartSyncAsync(SyncKind.Incremental))) _navigator.Toast("Sync with Tally started (changes only).");
                break;
            case "Apps":
                ShowApps = !ShowApps;
                return;
        }
        await LoadAsync();
    }

    public void Dispose() => _timer.Stop();
}

public sealed class HealthCardViewModel(HealthCardDto card)
{
    public HealthCardDto Card { get; } = card;
    public string Title => Card.Title;
    public string Detail => Card.Detail;
    public bool IsOk => Card.State == "OK";
    public bool IsCheck => Card.State == "Check";
    public bool IsProblem => Card.State == "Problem";
    public string StateText => Card.State switch { "OK" => "✓ OK", "Check" => "Check", _ => "Problem" };
    public bool HasFix => Card.Fix.Length > 0 && !IsOk || Card.Fix == "Apps";
    public string FixText => Card.FixText;
}
