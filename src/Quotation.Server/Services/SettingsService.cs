using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Quotation.Contracts;
using Quotation.Core.Domain;
using Quotation.Data;
using Quotation.Data.Entities;
using Quotation.Server.Infrastructure;

namespace Quotation.Server.Services;

/// <summary>
/// Typed access to settings stored in the database. Secrets (API key, OAuth data) are stored
/// encrypted under separate keys and are never returned to clients.
/// </summary>
public sealed class SettingsService(IServiceScopeFactory scopes, ISecretProtector protector, TimeProvider clock)
{
    public const string CompanyKey = "company";
    public const string QuotationKey = "quotation";
    public const string TallyKey = "tally";
    public const string BackupKey = "backup";
    public const string AiKey = "ai";
    public const string GmailKey = "gmail";
    public const string SecretAiApiKey = "secret:ai.apikey";
    public const string SecretGmailClient = "secret:gmail.client";
    public const string SecretGmailToken = "secret:gmail.token";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private readonly Lock _gate = new();
    private readonly Dictionary<string, object> _cache = new();

    public event Action<string>? Changed;

    public CompanySettings Company => Get<CompanySettings>(CompanyKey);
    public QuotationSettings Quotation => Get<QuotationSettings>(QuotationKey);
    public TallySettings Tally => Get<TallySettings>(TallyKey);
    public AiSettings Ai => Get<AiSettings>(AiKey);
    public GmailSettings Gmail => Get<GmailSettings>(GmailKey);
    public BackupSettings Backup => Get<BackupSettings>(BackupKey);

    /// <summary>After a restore: every setting is read again from the database.</summary>
    public void ClearCache()
    {
        lock (_gate) _cache.Clear();
        foreach (var key in new[] { CompanyKey, QuotationKey, TallyKey, AiKey, GmailKey, BackupKey }) Changed?.Invoke(key);
    }

    public T Get<T>(string key) where T : class, new()
    {
        lock (_gate)
        {
            if (_cache.TryGetValue(key, out var cached)) return Clone((T)cached);
        }
        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<QuotationDbContext>();
        var entry = db.Settings.AsNoTracking().FirstOrDefault(s => s.Key == key);
        var value = entry is null ? new T() : JsonSerializer.Deserialize<T>(entry.Json, Json) ?? new T();
        lock (_gate) _cache[key] = value;
        return Clone(value);
    }

    public async Task SaveAsync<T>(string key, T value, string user, CancellationToken ct = default) where T : class
    {
        await WriteAsync(key, JsonSerializer.Serialize(value, Json), user, ct);
        lock (_gate) _cache[key] = value;
        Changed?.Invoke(key);
    }

    /// <summary>Removes a stored entry (e.g. the stars of a deleted user).</summary>
    public async Task RemoveAsync(string key, CancellationToken ct = default)
    {
        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<QuotationDbContext>();
        await db.Settings.Where(s => s.Key == key).ExecuteDeleteAsync(ct);
        lock (_gate) _cache.Remove(key);
        Changed?.Invoke(key);
    }

    public string? GetSecret(string key)
    {
        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<QuotationDbContext>();
        var entry = db.Settings.AsNoTracking().FirstOrDefault(s => s.Key == key);
        return entry is null || entry.Json.Length == 0 ? null : protector.Unprotect(entry.Json);
    }

    public bool HasSecret(string key)
    {
        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<QuotationDbContext>();
        return db.Settings.AsNoTracking().Any(s => s.Key == key && s.Json != "");
    }

    public async Task SetSecretAsync(string key, string? value, string user, CancellationToken ct = default)
    {
        await WriteAsync(key, string.IsNullOrEmpty(value) ? "" : protector.Protect(value), user, ct);
        Changed?.Invoke(key);
    }

    public AllSettingsDto GetAllForClient()
    {
        var ai = Ai;
        ai.ApiKey = null;
        ai.ApiKeyConfigured = HasSecret(SecretAiApiKey);
        var gmail = Gmail;
        gmail.ClientSecretJson = null;
        gmail.ClientSecretConfigured = HasSecret(SecretGmailClient);
        return new AllSettingsDto { Company = Company, Quotation = Quotation, Tally = Tally, Ai = ai, Gmail = gmail, Backup = Backup };
    }

    public async Task SaveAllFromClientAsync(AllSettingsDto dto, string user, CancellationToken ct)
    {
        // Round 40 (ST-1): GST is always computed and there is no default P&F any more (the rows left Settings).
        dto.Quotation.TaxPresentation = TaxPresentation.ComputeTax;
        dto.Quotation.DefaultPackingForwardingAmount = 0;
        dto.Quotation.DefaultPackingForwardingPercent = 0;
        // Round 40 (SL-1): a PC that does not know the Zoho seal numbers yet does not wipe them.
        var stored = Company;
        if (dto.Company.ZohoSealWidth is null && stored.ZohoSealWidth is not null)
            (dto.Company.ZohoSealWidth, dto.Company.ZohoSealOffsetX, dto.Company.ZohoSealOffsetY) =
                (stored.ZohoSealWidth, stored.ZohoSealOffsetX, stored.ZohoSealOffsetY);
        await SaveAsync(CompanyKey, dto.Company, user, ct);
        await SaveAsync(QuotationKey, dto.Quotation, user, ct);
        await SaveAsync(TallyKey, dto.Tally, user, ct);
        await SaveAsync(BackupKey, dto.Backup, user, ct);

        // Write-only secrets: only replaced when a new value is supplied.
        if (!string.IsNullOrWhiteSpace(dto.Ai.ApiKey)) await SetSecretAsync(SecretAiApiKey, dto.Ai.ApiKey.Trim(), user, ct);
        if (!string.IsNullOrWhiteSpace(dto.Gmail.ClientSecretJson)) await SetSecretAsync(SecretGmailClient, dto.Gmail.ClientSecretJson.Trim(), user, ct);

        var ai = dto.Ai; ai.ApiKey = null; ai.ApiKeyConfigured = false;
        var gmail = dto.Gmail; gmail.ClientSecretJson = null; gmail.ClientSecretConfigured = false;
        gmail.ConnectedAccount = Gmail.ConnectedAccount; // managed by the OAuth flow, not the client
        await SaveAsync(AiKey, ai, user, ct);
        await SaveAsync(GmailKey, gmail, user, ct);
    }

    public const string UpgradeGstDefaultKey = "state:upgrade.gstdefault";
    public const string UpgradeSyncLastRateKey = "state:upgrade.sync3h.lastrate";
    public const string UpgradeRound40Key = "state:upgrade.r40.gst.pf";
    public const string UpgradeRound41Key = "state:upgrade.r41.zohoseal";
    public const string UpgradeRound50Key = "state:upgrade.r50.names";

    internal sealed class UpgradeDone
    {
        public bool Done { get; set; }
    }

    /// <summary>One-time changes of defaults for servers installed with an earlier version.</summary>
    public async Task ApplyUpgradesAsync(CancellationToken ct)
    {
        // GST lines (SGST + CGST or IGST) and round off became the default, as on the Tally print.
        if (!Get<UpgradeDone>(UpgradeGstDefaultKey).Done)
        {
            var quotation = Quotation;
            quotation.TaxPresentation = TaxPresentation.ComputeTax;
            quotation.RoundOffTotal = true;
            await SaveAsync(QuotationKey, quotation, "system", ct);
            await SaveAsync(UpgradeGstDefaultKey, new UpgradeDone { Done = true }, "system", ct);
        }

        // Syncs every 3 hours instead of 15 minutes, and no last rates read from Tally's vouchers (the app's own stay).
        if (!Get<UpgradeDone>(UpgradeSyncLastRateKey).Done)
        {
            var tally = Tally;
            if (tally.IncrementalSyncMinutes == 15) tally.IncrementalSyncMinutes = 180;
            tally.ReadLastRatesFromTally = false;
            await SaveAsync(TallyKey, tally, "system", ct);
            using (var scope = scopes.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<QuotationDbContext>();
                var fromTally = await db.Products
                    .Where(p => p.LastRate != null && !p.LastRateNote.Contains(LastRateService.AppNoteMarker)).ToListAsync(ct);
                foreach (var p in fromTally)
                {
                    p.LastRate = null;
                    p.LastRateDate = null;
                    p.LastRateNote = "";
                }
                await db.SaveChangesAsync(ct);
            }
            await SaveAsync(UpgradeSyncLastRateKey, new UpgradeDone { Done = true }, "system", ct);
        }

        // Round 40 (ST-1): GST always computed; no default packing & forwarding.
        if (!Get<UpgradeDone>(UpgradeRound40Key).Done)
        {
            var quotation = Quotation;
            quotation.TaxPresentation = TaxPresentation.ComputeTax;
            quotation.DefaultPackingForwardingAmount = 0;
            quotation.DefaultPackingForwardingPercent = 0;
            await SaveAsync(QuotationKey, quotation, "system", ct);
            await SaveAsync(UpgradeRound40Key, new UpgradeDone { Done = true }, "system", ct);
        }

        // Round 41 (SL-2): the Zoho seal's standard place moved to the bottom right; a Zoho seal moved before starts there.
        if (!Get<UpgradeDone>(UpgradeRound41Key).Done)
        {
            var company = Company;
            if (company.ZohoSealOffsetX is not null || company.ZohoSealOffsetY is not null)
            {
                company.ZohoSealOffsetX = 0;
                company.ZohoSealOffsetY = 0;
                await SaveAsync(CompanyKey, company, "system", ct);
            }
            await SaveAsync(UpgradeRound41Key, new UpgradeDone { Done = true }, "system", ct);
        }

        // Round 50 (PV-1): "Prepared by" = the user who made the quotation, "Verified by" = another user who changed and
        // saved it (the fixed names in Settings are no longer used). Old quotations get the real names once.
        if (!Get<UpgradeDone>(UpgradeRound50Key).Done)
        {
            using (var scope = scopes.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<QuotationDbContext>();
                var names = await db.Users.AsNoTracking().ToDictionaryAsync(u => u.Username.ToLowerInvariant(), u => u.DisplayName, ct);
                var all = await db.Quotations.ToListAsync(ct);
                foreach (var q in all)
                {
                    var (prepared, verified) = QuotationService.NamesOf(q, names);
                    q.PreparedBy = prepared;
                    q.VerifiedBy = verified;
                }
                await db.SaveChangesAsync(ct);
            }
            await SaveAsync(UpgradeRound50Key, new UpgradeDone { Done = true }, "system", ct);
        }
    }

    private async Task WriteAsync(string key, string json, string user, CancellationToken ct)
    {
        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<QuotationDbContext>();
        var entry = await db.Settings.FirstOrDefaultAsync(s => s.Key == key, ct);
        if (entry is null)
        {
            entry = new SettingEntry { Key = key };
            db.Settings.Add(entry);
        }
        entry.Json = json;
        entry.UpdatedBy = user;
        entry.UpdatedUtc = clock.GetUtcNow().UtcDateTime;
        await db.SaveChangesAsync(ct);
    }

    private static T Clone<T>(T value) =>
        JsonSerializer.Deserialize<T>(JsonSerializer.Serialize(value, Json), Json)!;
}
