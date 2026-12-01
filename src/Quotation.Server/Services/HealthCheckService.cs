using System.Reflection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Quotation.Contracts;
using Quotation.Data;

namespace Quotation.Server.Services;

/// <summary>
/// Round 44 (N11): the administrators' Health page: backup on this PC, Google Drive backup, Tally, database, disk space,
/// the server itself, Gmail, Claude AI and the apps seen on the PCs — each OK / Check / Problem, plus the last problems
/// in the server log. Reads only this app's own state (Tally's state from the last check; Tally is not asked again).
/// </summary>
public sealed class HealthCheckService(QuotationDbContext db, BackupService backups, DriveBackupService drive, StatusService status,
    SettingsService settings, ClientVersionTracker clients, IOptions<ServerOptions> options, TimeProvider clock)
{
    public async Task<HealthCheckDto> CheckAsync(CancellationToken ct)
    {
        var cards = new List<HealthCardDto>();
        var now = clock.GetLocalNow().DateTime;
        static string Ago(TimeSpan t) => t.TotalMinutes < 90 ? $"{Math.Max(1, (int)t.TotalMinutes)} min" : t.TotalHours < 48 ? $"{(int)t.TotalHours} h" : $"{(int)t.TotalDays} days";

        var every = TimeSpan.FromHours(Math.Max(1, settings.Backup.EveryHours));
        var last = backups.LastBackupLocal();
        cards.Add(last is null
            ? new("backup", "Backup on this PC", "Problem", "No backup has been made yet.", "Backup", "Back up now")
            : now - last > every * 2
                ? new("backup", "Backup on this PC", "Problem", $"Last backup {Ago(now - last.Value)} ago.", "Backup", "Back up now")
                : new("backup", "Backup on this PC", "OK", $"Last backup {Ago(now - last.Value)} ago."));

        var d = await drive.StatusAsync(ct);
        cards.Add(!d.Connected
            ? new("drive", "Google Drive backup", "Check", "Not connected.", "Drive", "Connect")
            : d.Error is { Length: > 0 } e
                ? new("drive", "Google Drive backup", "Problem", e, "Drive", "Reconnect Drive")
                : new("drive", "Google Drive backup", "OK", d.LastCopyText + (d.PdfsWaiting > 0 ? $" · {d.PdfsWaiting} PDFs waiting" : "")));

        var s = await status.GetAsync(ct);
        var syncAge = s.LastSuccessfulSyncUtc is { } ls ? clock.GetUtcNow().UtcDateTime - ls : (TimeSpan?)null;
        cards.Add(!s.TallyConnected
            ? new("tally", "Tally", "Problem", "Tally cannot be reached" + (s.TallyError is { Length: > 0 } te ? ": " + te : ".") + " Is Tally open on its PC?", "Sync", "Sync now")
            : s.DataIsStale || syncAge is null || syncAge > TimeSpan.FromHours(24)
                ? new("tally", "Tally", "Check", syncAge is null ? "Never synchronized." : $"Last sync {Ago(syncAge.Value)} ago.", "Sync", "Sync now")
                : new("tally", "Tally", "OK", $"{s.TallyCompany} · last sync {Ago(syncAge.Value)} ago" + (s.TallyBusy ? " · busy" : "")));

        // NW-1: a Public network on the server PC keeps every other PC out (the firewall opens only Private / Domain).
        if (NetworkProfileWatcher.CheckedUtc is not null)
            cards.Add(NetworkProfileWatcher.PublicNetworks is { Count: > 0 } open
                ? new("network", "Network (server PC)", "Problem",
                    $"This PC's network ({string.Join(", ", open)}) is set to Public, so other PCs cannot connect. On this PC: Settings → " +
                    "Network & Internet → the network → Properties → Network profile type: Private.")
                : new("network", "Network (server PC)", "OK", "Private network: other PCs can connect."));

        var dbFile = db.Database.GetDbConnection().DataSource;
        long dbBytes = 0;
        foreach (var f in new[] { dbFile, dbFile + "-wal" })
            if (!string.IsNullOrEmpty(f) && File.Exists(f)) dbBytes += new FileInfo(f).Length;
        var documents = await db.Quotations.CountAsync(ct);
        cards.Add(new("database", "Database", "OK", $"{dbBytes / 1024d / 1024:0.0} MB · {documents} documents · {s.ProductCount} items · {s.CustomerCount} customers"));

        try
        {
            var root = Path.GetPathRoot(Path.GetFullPath(options.Value.ResolveDataDirectory()))!;
            var free = new DriveInfo(root).AvailableFreeSpace / 1024d / 1024 / 1024;
            cards.Add(new("disk", "Disk space (server PC)", free < 2 ? "Problem" : free < 10 ? "Check" : "OK", $"{free:0.0} GB free on {root}"));
        }
        catch (Exception ex) when (ex is IOException or ArgumentException or UnauthorizedAccessException)
        {
            cards.Add(new("disk", "Disk space (server PC)", "Check", "Could not be read."));
        }

        var up = clock.GetUtcNow().UtcDateTime - clients.StartedUtc;
        var online = await db.ApiSessions.Where(x => x.LastSeenUtc > clock.GetUtcNow().UtcDateTime.AddMinutes(-10))
            .Select(x => x.UserId).Distinct().CountAsync(ct);
        cards.Add(new("server", "Server", "OK",
            $"Version {Assembly.GetExecutingAssembly().GetName().Version?.ToString(3)} · up {Ago(up)} · {online} user{(online == 1 ? "" : "s")} online · answers in {clients.AverageMs:0} ms"));

        cards.Add(s.GmailConnected
            ? new("gmail", "Gmail", "OK", "Connected" + (s.GmailAccount is { Length: > 0 } ga ? ": " + ga : "."))
            : new("gmail", "Gmail", "Check", "Not connected (only needed for e-mails and the AI Inbox)."));
        cards.Add(s.AiConfigured
            ? new("ai", "Claude AI", "OK", "Ready.")
            : new("ai", "Claude AI", "Check", "No AI key set (only needed for the AI Inbox and phone photos)."));

        var apps = clients.All;
        var newest = apps.Select(a => Version.TryParse(a.Version, out var v) ? v : null).Where(v => v is not null).DefaultIfEmpty(null).Max();
        var behind = newest is null ? 0 : apps.Count(a => Version.TryParse(a.Version, out var v) && v < newest);
        cards.Add(new("apps", "Apps on PCs", behind > 0 ? "Check" : "OK",
            apps.Count == 0 ? "No app seen since the server started." : $"{apps.Count} seen · " + (behind > 0 ? $"{behind} on an older version" : "all on the same version"),
            "Apps", "See list"));

        return new HealthCheckDto(cards, apps, Problems());
    }

    /// <summary>The last 10 warnings / errors of the newest server log.</summary>
    private List<string> Problems()
    {
        var logDir = Path.Combine(options.Value.ResolveDataDirectory(), "logs");
        if (!Directory.Exists(logDir)) return [];
        var file = Directory.EnumerateFiles(logDir, "*.log").OrderDescending().FirstOrDefault();
        if (file is null) return [];
        try
        {
            using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var reader = new StreamReader(stream);
            var lines = reader.ReadToEnd().Split('\n');
            return lines.Where(l => l.Contains("WRN", StringComparison.Ordinal) || l.Contains("ERR", StringComparison.Ordinal)
                                    || l.Contains("warn:", StringComparison.OrdinalIgnoreCase) || l.Contains("fail:", StringComparison.OrdinalIgnoreCase))
                .TakeLast(10).Select(l => Infrastructure.RedactingFormatter.Redact(l.Trim())).Reverse().ToList();
        }
        catch (IOException)
        {
            return [];
        }
    }
}
