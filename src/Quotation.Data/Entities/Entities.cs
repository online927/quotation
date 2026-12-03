using Quotation.Core.Domain;

namespace Quotation.Data.Entities;

/// <summary>Stock item synchronized from Tally. Tally is authoritative; never edited locally.</summary>
public class Product
{
    public int Id { get; set; }
    public string TallyGuid { get; set; } = "";
    public long AlterId { get; set; }
    public string Name { get; set; } = "";
    /// <summary>Aliases, newline separated.</summary>
    public string Aliases { get; set; } = "";
    public string PartNumber { get; set; } = "";
    public string Brand { get; set; } = "";
    public string Manufacturer { get; set; } = "";
    public string Model { get; set; } = "";
    /// <summary>Stock item description (may be multi-line).</summary>
    public string Description { get; set; } = "";
    public string StockGroup { get; set; } = "";
    public string Category { get; set; } = "";
    public string Unit { get; set; } = "";
    public string Hsn { get; set; } = "";
    public decimal? GstRate { get; set; }
    /// <summary>Where HSN/GST came from: Item, Group, Company, or empty if unknown.</summary>
    public string GstSource { get; set; } = "";
    public decimal? Rate { get; set; }
    public DateOnly? RateDate { get; set; }
    public string RateSource { get; set; } = "";
    /// <summary>Last rate the item was quoted/sold at (used when the Tally master has no selling price).</summary>
    public decimal? LastRate { get; set; }
    public DateOnly? LastRateDate { get; set; }
    /// <summary>Where the last rate came from, e.g. "TS Quotation TSQ2526-3403 · I3 PRECISION · 23-Oct-26".</summary>
    public string LastRateNote { get; set; } = "";
    /// <summary>
    /// The description last used for this item on a saved quotation (the app's own memory; never written to Tally).
    /// Offered instead of the Tally description the next time the item is picked.
    /// </summary>
    public string LastDescription { get; set; } = "";
    /// <summary>Round 38 (PL-1): the product's web page, loaded from the administrator's Excel (never written to Tally).</summary>
    public string Link { get; set; } = "";
    public string Moq { get; set; } = "";
    /// <summary>True when HSN/GST come from the stock group ("As per Company/Stock Group").</summary>
    public bool GstInherited { get; set; }
    /// <summary>Raw GST/HSN and price lists from Tally (JSON), so values can be re-resolved for any date offline.</summary>
    public string TallyDataJson { get; set; } = "";
    public bool IsDeleted { get; set; }
    public DateTime LastSyncedUtc { get; set; }
}

public class StockGroup
{
    public int Id { get; set; }
    public string TallyGuid { get; set; } = "";
    public long AlterId { get; set; }
    public string Name { get; set; } = "";
    public string Parent { get; set; } = "";
    public string Hsn { get; set; } = "";
    public decimal? GstRate { get; set; }
    /// <summary>Raw GST/HSN details (JSON) for inheritance resolution.</summary>
    public string TallyDataJson { get; set; } = "";
    public bool IsDeleted { get; set; }
    public DateTime LastSyncedUtc { get; set; }
}

public class Unit
{
    public int Id { get; set; }
    public string TallyGuid { get; set; } = "";
    public long AlterId { get; set; }
    public string Name { get; set; } = "";
    public string FormalName { get; set; } = "";
    public int DecimalPlaces { get; set; }
    public bool IsDeleted { get; set; }
    public DateTime LastSyncedUtc { get; set; }
}

/// <summary>Customer ledger synchronized from Tally.</summary>
public class Customer
{
    public int Id { get; set; }
    public string TallyGuid { get; set; } = "";
    public long AlterId { get; set; }
    public string Name { get; set; } = "";
    public string Aliases { get; set; } = "";
    public string MailingName { get; set; } = "";
    public string LedgerGroup { get; set; } = "";
    /// <summary>Address lines, newline separated.</summary>
    public string Address { get; set; } = "";
    public string StateName { get; set; } = "";
    public string StateCode { get; set; } = "";
    public string Pincode { get; set; } = "";
    public string Country { get; set; } = "";
    public string Gstin { get; set; } = "";
    public string GstRegistrationType { get; set; } = "";
    public string Pan { get; set; } = "";
    public string ContactPerson { get; set; } = "";
    public string Phone { get; set; } = "";
    public string Mobile { get; set; } = "";
    public string Email { get; set; } = "";
    /// <summary>Additional ship-to addresses from Tally (JSON list), offered as consignee choices.</summary>
    public string ShipToJson { get; set; } = "";
    public bool IsDeleted { get; set; }
    public DateTime LastSyncedUtc { get; set; }
}

/// <summary>Party block printed on a quotation (buyer or consignee). Stored as a snapshot.</summary>
public class PartySnapshot
{
    public string Name { get; set; } = "";
    public string Address { get; set; } = "";
    public string Gstin { get; set; } = "";
    public string StateName { get; set; } = "";
    public string StateCode { get; set; } = "";
    public string ContactPerson { get; set; } = "";
    public string Phone { get; set; } = "";
    public string Email { get; set; } = "";
}

public class QuotationHeader
{
    public Guid Id { get; set; }
    /// <summary>Null until a user saves/approves the quotation.</summary>
    public string? Number { get; set; }
    public DocumentType DocType { get; set; }
    public int? FinancialYearStart { get; set; }
    public int? Sequence { get; set; }
    public DateOnly Date { get; set; }
    public QuotationStatus Status { get; set; }
    public QuotationSource Source { get; set; }

    public int? CustomerId { get; set; }
    public PartySnapshot Buyer { get; set; } = new();
    public PartySnapshot Consignee { get; set; } = new();
    public bool ConsigneeSameAsBuyer { get; set; } = true;

    public string BuyersReference { get; set; } = "";
    public DateOnly? BuyersReferenceDate { get; set; }
    public string DispatchedThrough { get; set; } = "";
    public string PaymentTerms { get; set; } = "";
    public string OtherReferences { get; set; } = "";
    public string Destination { get; set; } = "";
    public string TermsOfDelivery { get; set; } = "";
    // Proforma invoice references (printed only on proforma invoices).
    public string DeliveryNote { get; set; } = "";
    public string DispatchDocNo { get; set; } = "";
    public DateOnly? DeliveryNoteDate { get; set; }
    public string Remarks { get; set; } = "";
    public string TermsAndConditions { get; set; } = "";

    /// <summary>GST presentation and round-off the totals were calculated with (fixed when the quotation is saved).</summary>
    public TaxPresentation TaxPresentation { get; set; }
    public bool RoundOffTotal { get; set; }
    /// <summary>"Without GST" quotation: 0 % on all lines and P&amp;F, no tax lines.</summary>
    public bool WithoutGst { get; set; }
    /// <summary>Round 38 (PL-1): print the "View product" links on this quotation's PDF.</summary>
    public bool ShowProductLinks { get; set; } = true;
    /// <summary>Round 39 (GR-2): print the "View product" links on the PDF being made now (the maker's own choice; not saved).</summary>
    [System.ComponentModel.DataAnnotations.Schema.NotMapped] public bool PrintLinks { get; set; } = true;
    /// <summary>Round 39 (GR-2): add the items' catalogues to the PDF being made now (the maker's own choice; not saved).</summary>
    [System.ComponentModel.DataAnnotations.Schema.NotMapped] public bool PrintCatalogues { get; set; } = true;
    /// <summary>Round 38 (Q10): the PC's key for this new quotation (a create sent again never makes a second copy).</summary>
    public Guid? ClientKey { get; set; }
    /// <summary>
    /// GST follows the buyer's state when the consignee is in another state (the usual "bill to – ship to" rule);
    /// false = the ship-to state, as for every quotation made before this choice existed.
    /// </summary>
    public bool GstByBuyer { get; set; }
    /// <summary>Round 36: "USD" = the rates and amounts are in US dollars (without GST); "" = rupees.</summary>
    public string Currency { get; set; } = "";
    /// <summary>Round 36: 1 USD = this many rupees when the quotation was made in USD.</summary>
    public decimal? ExchangeRate { get; set; }
    /// <summary>The PDF layout chosen for this quotation (Formater page: Tally or Zoho); null = the user's own layout.</summary>
    public string? PdfLayout { get; set; }

    public decimal PackingForwarding { get; set; }
    public decimal? PackingForwardingPercent { get; set; }
    /// <summary>SD-1: discount on the subtotal in rupees (worked out from the percent when one is given).</summary>
    public decimal SubtotalDiscount { get; set; }
    /// <summary>SD-1: discount on the subtotal in percent; null = an amount (or none).</summary>
    public decimal? SubtotalDiscountPercent { get; set; }
    public decimal Subtotal { get; set; }
    public decimal TaxTotal { get; set; }
    public decimal RoundOff { get; set; }
    public decimal GrandTotal { get; set; }
    public decimal TotalQuantity { get; set; }
    public string AmountInWords { get; set; } = "";

    public string PreparedBy { get; set; } = "";
    public string VerifiedBy { get; set; } = "";

    public string? PdfPath { get; set; }
    public string? PdfError { get; set; }

    /// <summary>Set when the quotation was generated while Tally data was stale (override).</summary>
    public string? DataFreshnessWarning { get; set; }

    public Guid? DuplicatedFromId { get; set; }
    public int? SourceEmailId { get; set; }

    public string CreatedBy { get; set; } = "";
    public DateTime CreatedUtc { get; set; }
    public string? UpdatedBy { get; set; }
    public DateTime? UpdatedUtc { get; set; }
    public string? ApprovedBy { get; set; }
    public DateTime? ApprovedUtc { get; set; }
    public string? CancelledBy { get; set; }
    public DateTime? CancelledUtc { get; set; }

    /// <summary>Approved at least once (stays true when it is edited back to draft): then only an administrator cancels it.</summary>
    public bool EverApproved { get; set; }
    /// <summary>
    /// The user it belongs to when "users change only their own" is on: who made it, or, for a draft Gmail made, the first
    /// user who saved it. Null = <see cref="CreatedBy"/>.
    /// </summary>
    public string? Owner { get; set; }

    /// <summary>Won / Lost / still open (only used when outcome tracking is on).</summary>
    public QuotationOutcome Outcome { get; set; }
    public string LostReason { get; set; } = "";
    /// <summary>When to follow up with the customer (set at approval, may be changed).</summary>
    public DateOnly? FollowUpDate { get; set; }
    public string? OutcomeBy { get; set; }
    public DateTime? OutcomeUtc { get; set; }

    /// <summary>Deleted by an administrator: kept in the Deleted list for 30 days, then removed.</summary>
    public DateTime? DeletedUtc { get; set; }
    public string? DeletedBy { get; set; }
    /// <summary>The number a deleted quotation released (it was the latest one, so the next quotation reuses it).</summary>
    public string? DeletedNumber { get; set; }
    public int? DeletedSequence { get; set; }

    /// <summary>Optimistic concurrency token; incremented on every update.</summary>
    public int Revision { get; set; }

    public List<QuotationLine> Lines { get; set; } = [];
}

public class QuotationLine
{
    public int Id { get; set; }
    public Guid QuotationId { get; set; }
    public int LineNo { get; set; }
    public int? ProductId { get; set; }
    public string ItemName { get; set; } = "";
    /// <summary>Part number from Tally (printed in the "Part No." column of proforma invoices).</summary>
    public string PartNumber { get; set; } = "";
    /// <summary>Additional description lines printed under the item name (brand, model, MOQ …).</summary>
    public string Description { get; set; } = "";
    public string Hsn { get; set; } = "";
    /// <summary>Null when neither Tally nor the user supplied a GST rate.</summary>
    public decimal? GstRate { get; set; }
    public string DueOn { get; set; } = "";
    public decimal Quantity { get; set; }
    public string Unit { get; set; } = "";
    public decimal Rate { get; set; }
    /// <summary>Rate from Tally at the time the line was created, to show overrides.</summary>
    public decimal? TallyRate { get; set; }
    public decimal DiscountPercent { get; set; }
    public decimal Amount { get; set; }
}

public class NumberSeries
{
    public int Id { get; set; }
    public string SeriesKey { get; set; } = "QUOTATION";
    public int FinancialYearStart { get; set; }
    public int NextSequence { get; set; }
    public DateTime UpdatedUtc { get; set; }
}

public class EmailMessage
{
    public int Id { get; set; }
    public string GmailMessageId { get; set; } = "";
    public string ThreadId { get; set; } = "";
    public DateTime ReceivedUtc { get; set; }
    public string From { get; set; } = "";
    public string Subject { get; set; } = "";
    public string BodyText { get; set; } = "";
    public EmailProcessingStatus Status { get; set; }
    public Guid? QuotationId { get; set; }
    public string ProcessingResult { get; set; } = "";
    /// <summary>The AI analysis of this e-mail (AI Inbox entry).</summary>
    public int? AiRequestId { get; set; }
    public int Attempts { get; set; }
    public string? LastError { get; set; }
    public DateTime CreatedUtc { get; set; }
    public DateTime? UpdatedUtc { get; set; }
}

public class SyncRun
{
    public int Id { get; set; }
    public SyncKind Kind { get; set; }
    public SyncStatus Status { get; set; }
    public DateTime StartedUtc { get; set; }
    public DateTime? FinishedUtc { get; set; }
    public int ProductsChanged { get; set; }
    public int CustomersChanged { get; set; }
    public int ProductsDeleted { get; set; }
    public int CustomersDeleted { get; set; }
    public long? MaxAlterId { get; set; }
    public string TriggeredBy { get; set; } = "";
    public string? Message { get; set; }
}

public class AppUser
{
    public int Id { get; set; }
    public string Username { get; set; } = "";
    public string DisplayName { get; set; } = "";
    public string PasswordHash { get; set; } = "";
    public UserRole Role { get; set; }
    public bool IsActive { get; set; } = true;
    public bool MustChangePassword { get; set; }
    /// <summary>"Without GST" for the next quotation this user saves (switches itself off afterwards).</summary>
    public bool WithoutGstNext { get; set; }
    /// <summary>Light, Dark, System (follows Windows) or a colour theme (Frost, Ocean …): the user's screens, on every PC.</summary>
    public string Theme { get; set; } = "Light";
    /// <summary>Tally or Zoho: the layout of the PDFs this user makes; null = the default in Settings.</summary>
    public string? PdfLayout { get; set; }
    /// <summary>Normal or Large text (My Settings > Appearance).</summary>
    public string TextSize { get; set; } = "Normal";
    /// <summary>Comfortable or Compact spacing.</summary>
    public string Spacing { get; set; } = "Comfortable";
    /// <summary>No animations and no glow shadows.</summary>
    public bool ReduceMotion { get; set; }
    /// <summary>"NumberFirst" (TSQ2627-5 Customer.pdf) or "CustomerFirst" (Customer TSQ2627-5.pdf).</summary>
    public string PdfFileOrder { get; set; } = "NumberFirst";
    /// <summary>This user's own seal picture is on the server (seal\user-{Id}.img). Administrators do not seal.</summary>
    public bool HasSealImage { get; set; }
    /// <summary>Hash of this user's own 4-digit seal PIN; null = not set.</summary>
    public string? SealPinHash { get; set; }
    /// <summary>Save as PDF also opens the PDF (My Settings; on by default).</summary>
    public bool OpenPdfAfterSave { get; set; } = true;
    /// <summary>Round 36: the next quotation this user saves is in US dollars (switches itself off afterwards).</summary>
    public bool UsdNext { get; set; }
    /// <summary>Round 36: 1 USD = this many rupees, for the USD quotation (My Settings).</summary>
    public decimal UsdRate { get; set; }
    /// <summary>Round 39 (GR-2): this user's PDFs carry the "View product" links (gear before the date; on by default).</summary>
    public bool ProductLinksOnPdf { get; set; } = true;
    /// <summary>Round 39 (GR-2): the items' catalogues / datasheets are added to this user's PDFs (on by default).</summary>
    public bool AttachCatalogues { get; set; } = true;
    /// <summary>Round 44 (AB-2): the Seal button as a stamp icon (true, default) or the old switch.</summary>
    public bool SealSimple { get; set; } = true;
    /// <summary>Round 44 (MC-1): a middle mouse click on the quotation page approves (on by default).</summary>
    public bool MiddleClickApproves { get; set; } = true;
    public DateTime CreatedUtc { get; set; }
    public DateTime? LastLoginUtc { get; set; }
}

public class ApiSession
{
    public int Id { get; set; }
    public int UserId { get; set; }
    public AppUser? User { get; set; }
    /// <summary>SHA-256 of the bearer token; the token itself is never stored.</summary>
    public string TokenHash { get; set; } = "";
    public string ClientMachine { get; set; } = "";
    public DateTime CreatedUtc { get; set; }
    public DateTime ExpiresUtc { get; set; }
    public DateTime LastSeenUtc { get; set; }
}

public class SettingEntry
{
    public string Key { get; set; } = "";
    public string Json { get; set; } = "";
    public DateTime UpdatedUtc { get; set; }
    public string UpdatedBy { get; set; } = "";
}

public class AuditEntry
{
    public long Id { get; set; }
    public DateTime AtUtc { get; set; }
    public string User { get; set; } = "";
    public string Machine { get; set; } = "";
    public string Action { get; set; } = "";
    public string EntityType { get; set; } = "";
    public string EntityId { get; set; } = "";
    public string Details { get; set; } = "";
}

/// <summary>An AI analysis of a typed request or an e-mail, shown in the AI Inbox.</summary>
public class AiRequest
{
    public int Id { get; set; }
    public QuotationSource Source { get; set; }
    public int? EmailMessageId { get; set; }
    public string InputText { get; set; } = "";
    public string Subject { get; set; } = "";
    public string FromAddress { get; set; } = "";
    public DateTime? ReceivedUtc { get; set; }
    public AiRequestStatus Status { get; set; }
    public string Summary { get; set; } = "";
    /// <summary>Validated analysis (customer/line resolutions and candidates) as JSON.</summary>
    public string AnalysisJson { get; set; } = "";
    public Guid? QuotationId { get; set; }
    public string? Error { get; set; }
    public string Model { get; set; } = "";
    public long InputTokens { get; set; }
    public long OutputTokens { get; set; }
    public string CreatedBy { get; set; } = "";
    public DateTime CreatedUtc { get; set; }
    public DateTime? UpdatedUtc { get; set; }
    public string? UpdatedBy { get; set; }
}

/// <summary>
/// Formater page: a name typed for a customer or item, and the Tally ledger / item the user chose for it ("Use"), so the same
/// typing is matched the same way next time on every PC. Only this app's database; Tally is never changed.
/// </summary>
public class FormaterMatch
{
    public int Id { get; set; }
    /// <summary>"Customer" or "Product".</summary>
    public string Kind { get; set; } = "";
    /// <summary>The typed name, lower case with single spaces.</summary>
    public string Typed { get; set; } = "";
    public int TallyId { get; set; }
    public string CreatedBy { get; set; } = "";
    public DateTime CreatedUtc { get; set; }
}

/// <summary>
/// Round 36: a PDF datasheet uploaded for a Tally item (Products page). With <see cref="AddToPdf"/>, quoting the item adds
/// the datasheet's pages after the quotation's own pages. The file is kept in the data folder (datasheets\{ProductId}.pdf).
/// </summary>
public class ProductDatasheet
{
    public int Id { get; set; }
    public int ProductId { get; set; }
    /// <summary>The name of the file as uploaded ("Mitutoyo-187-901-datasheet.pdf").</summary>
    public string FileName { get; set; } = "";
    public int Pages { get; set; }
    public long Bytes { get; set; }
    public bool AddToPdf { get; set; } = true;
    public string UploadedBy { get; set; } = "";
    public DateTime UploadedUtc { get; set; }
}

/// <summary>
/// Round 44 (FU-1): one thing done to follow up an approved quotation: a step marked done, a WhatsApp / call / e-mail
/// logged for a step, the customer's reply, a note, or a snooze (until <see cref="Until"/>).
/// </summary>
public class FollowUpEntry
{
    public int Id { get; set; }
    public Guid QuotationId { get; set; }
    /// <summary>The step (0 = the first day, 1 = the second …); -1 = not for a step (a note, a reply, a snooze).</summary>
    public int Step { get; set; }
    /// <summary>Done, WhatsApp, Call, Email, Reply, Note or Snooze.</summary>
    public string Kind { get; set; } = "";
    public string Note { get; set; } = "";
    public DateOnly? Until { get; set; }
    public string UserName { get; set; } = "";
    public DateTime AtUtc { get; set; }
}

/// <summary>
/// Round 44 (PI-1): an optional small picture of a product (JPEG, shrunk on the server), kept by this app — never in Tally.
/// </summary>
public class ProductPicture
{
    public int Id { get; set; }
    public int ProductId { get; set; }
    public byte[] Jpeg { get; set; } = [];
    public string UploadedBy { get; set; } = "";
    public DateTime UploadedUtc { get; set; }
}

/// <summary>
/// Round 39 (Z8): an internal note on a quotation — only inside the app, never on the PDF, WhatsApp text or e-mail.
/// </summary>
public class QuotationNote
{
    public int Id { get; set; }
    public Guid QuotationId { get; set; }
    public string UserName { get; set; } = "";
    public string DisplayName { get; set; } = "";
    public string Text { get; set; } = "";
    public DateTime CreatedUtc { get; set; }
    public DateTime? EditedUtc { get; set; }
}

/// <summary>
/// SD-2 (Round 48): a word added with "Add to dictionary" on any PC; shared by every user (it is not underlined for anyone).
/// </summary>
public class DictionaryWord
{
    public int Id { get; set; }
    public string Word { get; set; } = "";
    public string AddedBy { get; set; } = "";
    public DateTime AddedUtc { get; set; }
}
