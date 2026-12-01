using System.Diagnostics;

namespace Quotation.Server.Services;

/// <summary>
/// NW-1: on the server PC, checks every 10 minutes whether Windows has set a network to "Public" (it often does after a
/// sudden shutdown). The firewall lets the other PCs in only on Private / Domain networks, so with Public they cannot
/// connect. The warning goes to the Health page and the server log. Windows only; it only reads the setting.
/// </summary>
public sealed class NetworkProfileWatcher(ILogger<NetworkProfileWatcher> log) : BackgroundService
{
    /// <summary>The names of the networks that are Public now (empty = none, or not Windows / not known).</summary>
    public static IReadOnlyList<string> PublicNetworks { get; private set; } = [];
    /// <summary>When the setting was last read (null = never: not Windows, or it could not be read).</summary>
    public static DateTime? CheckedUtc { get; private set; }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!OperatingSystem.IsWindows()) return;
        while (!stoppingToken.IsCancellationRequested)
        {
            var found = await ReadPublicAsync(stoppingToken);
            if (found is not null)
            {
                if (found.Count > 0 && PublicNetworks.Count == 0)
                    log.LogWarning("Other PCs cannot connect: this PC's network ({Networks}) is set to Public. Set it to Private " +
                                   "(Settings > Network & Internet > the network > Properties > Network profile type).", string.Join(", ", found));
                PublicNetworks = found;
                CheckedUtc = DateTime.UtcNow;
            }
            try
            {
                await Task.Delay(TimeSpan.FromMinutes(10), stoppingToken);
            }
            catch (OperationCanceledException)
            {
                return;
            }
        }
    }

    /// <summary>Reads "Get-NetConnectionProfile" (a few hundred milliseconds); null when it cannot be read.</summary>
    private static async Task<List<string>?> ReadPublicAsync(CancellationToken ct)
    {
        try
        {
            using var p = Process.Start(new ProcessStartInfo("powershell.exe",
                "-NoProfile -NonInteractive -Command \"Get-NetConnectionProfile | ForEach-Object { $_.Name + '|' + $_.NetworkCategory }\"")
            {
                RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true,
            });
            if (p is null) return null;
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(TimeSpan.FromSeconds(20));
            var output = await p.StandardOutput.ReadToEndAsync(timeout.Token);
            await p.WaitForExitAsync(timeout.Token);
            return Parse(output);
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException or OperationCanceledException or IOException)
        {
            return null;
        }
    }

    /// <summary>"Office|Private\r\nWi-Fi 2|Public" → ["Wi-Fi 2"].</summary>
    public static List<string> Parse(string output) =>
        output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(l => l.Split('|'))
            .Where(p => p.Length == 2 && p[1].Trim().Equals("Public", StringComparison.OrdinalIgnoreCase))
            .Select(p => p[0].Trim().Length > 0 ? p[0].Trim() : "network")
            .ToList();
}
