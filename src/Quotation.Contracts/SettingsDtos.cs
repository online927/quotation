using Quotation.Core.Domain;

namespace Quotation.Contracts;

/// <summary>Connection to the TallyPrime XML/HTTP interface.</summary>
public sealed class TallySettings
{
    /// <summary>URL of a TallyPrime instance with the company open and the XML port enabled.</summary>
    public string Url { get; set; } = "http://localhost:9000";
    /// <summary>Exact company name as shown in Tally. Empty = use the company currently loaded.</summary>
    public string CompanyName { get; set; } = "";
    public int TimeoutSeconds { get; set; } = 120;
    /// <summary>Ledger groups (and their sub-groups) that contain customers.</summary>
    public List<string> CustomerGroups { get; set; } = ["Sundry Debtors"];
    /// <summary>StandardPrice (Standard Selling Price) or PriceLevel.</summary>
    public string RateSource { get; set; } = "StandardPrice";
    /// <summary>Price level name when RateSource = PriceLevel.</summary>
    public string PriceLevel { get; set; } = "";
    /// <summary>
    /// When an item has no selling price in its Tally master, use the last rate it was quoted or sold at
    /// (Tally sales/quotation vouchers and quotations approved in this app), as Tally itself does.
    /// </summary>
    public bool UseLastRate { get; set; } = true;
    /// <summary>
    /// Also read last rates from Tally's Sales and Quotation vouchers. Off: only quotations approved in this app are used,
    /// and Tally is not asked for vouchers at all (lighter syncs).
    /// </summary>
    public bool ReadLastRatesFromTally { get; set; }
    /// <summary>Voucher types to take last rates from. Empty = every Sales and Quotation type (incl. derived ones).</summary>
    public List<string> LastRateVoucherTypes { get; set; } = [];
    /// <summary>How far back to look for last rates.</summary>
    public int LastRateMonths { get; set; } = 12;
    public int IncrementalSyncMinutes { get; set; } = 180;
    /// <summary>Local time (HH:mm) of the nightly full sync. Empty disables it.</summary>
    public string NightlyFullSyncTime { get; set; } = "02:00";
    public int ConnectionCheckSeconds { get; set; } = 60;
    /// <summary>"Selected" requests only the needed fields; "All" requests every field (slower, for troubleshooting).</summary>
    public string FetchMode { get; set; } = "Selected";
    /// <summary>Tally field used as the product brand: Category, StockGroup or None.</summary>
    public string BrandField { get; set; } = "Category";
    /// <summary>Tally field used as the product manufacturer: Category, StockGroup or None.</summary>
    public string ManufacturerField { get; set; } = "None";
    /// <summary>Derive a part number from item names such as "187-901-10-UNIVERSAL BEVEL PROTRACTOR" when Tally has none.</summary>
    public bool DerivePartNumberFromName { get; set; } = true;
    /// <summary>
    /// Stock items whose Tally description is one of these words (or starts with it, e.g. "DNU - use 187-901") are not
    /// offered when making quotations ("Do Not Use").
    /// </summary>
    public List<string> HiddenProductMarkers { get; set; } = ["DNU"];
    /// <summary>Optional override of the active financial year start (e.g. 2025). Null = detect from Tally.</summary>
    public int? ActiveFinancialYearOverride { get; set; }
}

public sealed class AiSettings
{
    public bool Enabled { get; set; }
    public string Provider { get; set; } = "Claude";
    /// <summary>The Claude model id, typed by the administrator (BX-22: none written in the code; empty = AI not ready).</summary>
    public string Model { get; set; } = "";
    /// <summary>Write-only from the client: returned masked.</summary>
    public string? ApiKey { get; set; }
    public bool ApiKeyConfigured { get; set; }
    public int MaxCandidates { get; set; } = 8;
    /// <summary>Round 36: what the company sells, in a few words ("tools and instruments"), told to Claude with the company name.</summary>
    public string WhatWeSell { get; set; } = "";
}

/// <summary>Backups and updates (Settings > Backup &amp; updates, administrators).</summary>
public sealed class BackupSettings
{
    /// <summary>Hours between automatic database backups.</summary>
    public int EveryHours { get; set; } = 3;
    /// <summary>
    /// A second folder each backup is copied to, as seen from the server PC: a USB drive (E:\TSQ-Backups), another PC's shared
    /// folder (\\PC2\Backups) or a OneDrive / Google Drive folder that syncs to the cloud. Empty = no second copy.
    /// </summary>
    public string CopyFolder { get; set; } = "";
    /// <summary>Client PCs must install a newer version from the server before they can be used.</summary>
    public bool ClientsMustUpdate { get; set; }

    /// <summary>Google Drive backup: each database backup is also copied to the office Google Drive (same Google sign-in as Gmail).</summary>
    public bool DriveBackups { get; set; } = true;

    /// <summary>Google Drive backup: each approved PDF is also copied (a folder per month).</summary>
    public bool DrivePdfs { get; set; } = true;

    /// <summary>
    /// Round 36: the Google Drive folder the copies go to (typed in Settings → Backup &amp; updates). A new name = new copies
    /// go to the new folder; the old folder stays as it is.
    /// </summary>
    public string DriveFolder { get; set; } = DefaultDriveFolder;

    public const string DefaultDriveFolder = "TS Quotations";

    /// <summary>The folder name to use: the typed name without slashes and extra spaces, or the default when empty.</summary>
    public static string DriveFolderName(string? typed)
    {
        var name = string.Join(' ', (typed ?? "").Replace('/', ' ').Replace('\\', ' ').Split(' ', StringSplitOptions.RemoveEmptyEntries));
        return name.Length == 0 ? DefaultDriveFolder : name.Length > 100 ? name[..100].TrimEnd() : name;
    }
}

/// <summary>Google Drive backup (Settings → Backup &amp; updates): the Google account, the last copy and what went wrong.</summary>
public sealed record DriveBackupStatusDto(
    bool Connected,
    string? Account,
    DateTime? LastCopyLocal,
    string LastCopyText,
    string? Error,
    int PdfsWaiting);

public sealed class GmailSettings
{
    public bool Enabled { get; set; }
    /// <summary>Gmail search query that selects quotation requests.</summary>
    public string Query { get; set; } = "label:Quotations newer_than:14d";
    public int PollMinutes { get; set; } = 3;
    /// <summary>OAuth client secret JSON (desktop app type). Write-only.</summary>
    public string? ClientSecretJson { get; set; }
    public bool ClientSecretConfigured { get; set; }
    public string? ConnectedAccount { get; set; }
}

public sealed class AllSettingsDto
{
    public CompanySettings Company { get; set; } = new();
    public QuotationSettings Quotation { get; set; } = new();
    public TallySettings Tally { get; set; } = new();
    public AiSettings Ai { get; set; } = new();
    public GmailSettings Gmail { get; set; } = new();
    public BackupSettings Backup { get; set; } = new();
    /// <summary>At least one seal picture exists (for "Preview on a page" of the seal size and position).</summary>
    public bool SealImageConfigured { get; set; }
}

/// <summary>Size (points) and place of the seal on PDFs; a minus number moves it left / up.</summary>
/// <summary>The seal's size and place on PDFs; <paramref name="Layout"/> "Zoho" sets the Zoho layout's own (Round 40, SL-1).</summary>
public sealed record SealPositionDto(double Width, double OffsetX, double OffsetY, string Layout = "Tally");

/// <summary>Request for a PDF with the user's own seal.</summary>
public sealed record SealedPdfRequest(string Pin);
