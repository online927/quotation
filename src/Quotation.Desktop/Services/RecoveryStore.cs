using System.Text.Json;
using Quotation.ApiClient;
using Quotation.Contracts;

namespace Quotation.Desktop.Services;

/// <summary>The quotation someone was working on, kept on this PC while it had unsaved changes.</summary>
public sealed record RecoverySnapshot(string User, DateTime SavedAt, QuotationDto Quotation)
{
    /// <summary>BX-19 (Round 48): which open quotation screen this copy belongs to (one copy per screen); null = an older copy.</summary>
    public string? Key { get; init; }
}

/// <summary>
/// Unsaved work kept on the PC (next to the client settings, one file per user) every 30 seconds, so a power cut or a
/// crash does not lose it. Nothing goes to the server and no number is used until the user saves.
/// </summary>
public sealed class RecoveryStore(string folder)
{
    public static RecoveryStore For(ClientConfig config) =>
        new(Path.Combine(Path.GetDirectoryName(config.FilePath) is { Length: > 0 } dir ? dir : AppContext.BaseDirectory, "recovery"));

    private static string Safe(string text) => string.Concat(text.Select(c => char.IsLetterOrDigit(c) ? c : '_'));

    /// <summary>BX-19: one file per open quotation screen ("ravi__&lt;key&gt;.json"); "ravi.json" is a copy from before Round 48.</summary>
    private string FileFor(string user, string? key) =>
        Path.Combine(folder, Safe(user) + (string.IsNullOrEmpty(key) ? "" : "__" + Safe(key)) + ".json");

    public void Save(RecoverySnapshot snapshot)
    {
        try
        {
            Directory.CreateDirectory(folder);
            var file = FileFor(snapshot.User, snapshot.Key);
            File.WriteAllText(file + ".tmp", JsonSerializer.Serialize(snapshot, QuotationApiClient.JsonOptions));
            File.Move(file + ".tmp", file, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { /* best effort */ }
    }

    /// <summary>Every copy kept for this user, newest first.</summary>
    public List<RecoverySnapshot> LoadAll(string user)
    {
        var result = new List<RecoverySnapshot>();
        try
        {
            if (!Directory.Exists(folder)) return result;
            var files = Directory.GetFiles(folder, Safe(user) + "__*.json").ToList();
            var legacy = FileFor(user, null);
            if (File.Exists(legacy)) files.Add(legacy);
            foreach (var file in files)
            {
                try
                {
                    if (JsonSerializer.Deserialize<RecoverySnapshot>(File.ReadAllText(file), QuotationApiClient.JsonOptions) is { } snap)
                        result.Add(snap);
                }
                catch (JsonException) { }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        return result.OrderByDescending(r => r.SavedAt).ToList();
    }

    /// <summary>The newest copy for this user (null: none).</summary>
    public RecoverySnapshot? Load(string user) => LoadAll(user).FirstOrDefault();

    /// <summary>Removes the copy of one screen (and never another screen's copy).</summary>
    public void Delete(string user, string? key)
    {
        try { File.Delete(FileFor(user, key)); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }
}
