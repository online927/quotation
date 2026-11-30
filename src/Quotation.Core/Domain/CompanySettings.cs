namespace Quotation.Core.Domain;

/// <summary>
/// Company details printed on the quotation. Every value is configurable from the
/// Settings screen; nothing company-specific is hard-coded in the application.
/// </summary>
public sealed class CompanySettings
{
    public string CompanyName { get; set; } = "";
    /// <summary>Address lines exactly as they should print under the company name.</summary>
    public List<string> AddressLines { get; set; } = [];
    public string Mobile { get; set; } = "";
    public string Phone { get; set; } = "";
    public string Gstin { get; set; } = "";
    public string StateName { get; set; } = "";
    public string StateCode { get; set; } = "";
    public string Email { get; set; } = "";
    public string Pan { get; set; } = "";
    public string MsmeNumber { get; set; } = "";
    public string Iec { get; set; } = "";

    public string BankAccountHolder { get; set; } = "";
    public string BankName { get; set; } = "";
    public string BankAccountNumber { get; set; } = "";
    public string BankBranch { get; set; } = "";
    public string BankIfsc { get; set; } = "";

    /// <summary>Optional logo file (PNG/JPG) stored on the server.</summary>
    public string? LogoPath { get; set; }

    public string AuthorisedSignatoryLabel { get; set; } = "Authorised Signatory";
    public string DefaultPreparedBy { get; set; } = "";
    public string DefaultVerifiedBy { get; set; } = "";

    public string Declaration { get; set; } =
        "We declare that this quotation shows the actual price of the goods described and that all particulars are true and correct.";
    public int QuotationValidityDays { get; set; } = 30;
    /// <summary>Text printed for validity; {days} and {date} are replaced.</summary>
    public string ValidityText { get; set; } = "This quotation is valid for {days} days from the date of issue.";
    public List<string> TermsAndConditions { get; set; } = [];
    public string DefaultPaymentTerms { get; set; } = "";
    public string DefaultTermsOfDelivery { get; set; } = "";
    public string FooterText { get; set; } = "This is a Computer Generated Document";
    /// <summary>Declaration printed on proforma invoices.</summary>
    public string ProformaDeclaration { get; set; } = "This is a Proforma invoice and not a Tax invoice";
    public string ProformaFooterText { get; set; } = "This is a Computer Generated Invoice";
    public string Jurisdiction { get; set; } = "";

    /// <summary>Width of the company seal on the PDF, in points (72 = 1 inch); the image keeps its proportions.</summary>
    public double SealWidth { get; set; } = 150;
    /// <summary>Moves the seal from its standard place over "Authorised Signatory" (points; right and down are positive).</summary>
    public double SealOffsetX { get; set; }
    public double SealOffsetY { get; set; }

    /// <summary>
    /// Round 40 (SL-1): the seal's own size and place on the Zoho layout. Empty (null) = the Tally width at the Zoho
    /// standard place (Round 41, SL-2: offsets 0 = bottom right, where the QR used to be).
    /// </summary>
    public double? ZohoSealWidth { get; set; }
    public double? ZohoSealOffsetX { get; set; }
    public double? ZohoSealOffsetY { get; set; }

    /// <summary>The Zoho seal's width and offsets (its own; while it has none, the Tally width at the standard place).</summary>
    public (double Width, double OffsetX, double OffsetY) ZohoSeal() =>
        (ZohoSealWidth ?? SealWidth, ZohoSealOffsetX ?? 0, ZohoSealOffsetY ?? 0);

    /// <summary>Round 41 (SL-2): how far the seal can be moved from its standard place (points, either way).</summary>
    public const double SealMoveLimit = 450;

    /// <summary>The company's UPI ID (e.g. tsaifuddin@okhdfcbank) for the "Pay by UPI" QR code.</summary>
    public string UpiId { get; set; } = "";
    /// <summary>Print a "Pay by UPI" QR code on quotations (not proforma invoices). Off at first.</summary>
    public bool UpiQrOnQuotations { get; set; }
    /// <summary>What the QR puts in the payment's note: the quotation number, the customer's order (PO) number, or both.</summary>
    public UpiNoteKind UpiNote { get; set; } = UpiNoteKind.Both;
}

/// <summary>The note of a "Pay by UPI" payment (it shows in the payer's app and with the payment in yours).</summary>
public enum UpiNoteKind
{
    QuotationNumber = 0,
    OrderNumber = 1,
    Both = 2,
}

/// <summary>Quotation behaviour settings.</summary>
public sealed class QuotationSettings
{
    /// <summary>
    /// Number pattern. Tokens: {FY} = 2526, {FY_LABEL} = 2025-26, {FYS2}/{FYE2} = 25/26,
    /// {FYS4}/{FYE4} = 2025/2026, {SEQ} or {SEQ:n} = sequence (optionally zero-padded to n digits).
    /// </summary>
    public string NumberPattern { get; set; } = "TSQ{FY}-{SEQ}";
    /// <summary>First sequence number used when a new financial year starts.</summary>
    public int DefaultStartSequence { get; set; } = 1;
    /// <summary>Number pattern of proforma invoices (same tokens), e.g. TSPI2526-12.</summary>
    public string ProformaNumberPattern { get; set; } = "TSPI{FY}-{SEQ}";
    public int ProformaDefaultStartSequence { get; set; } = 1;
    /// <summary>Financial year start month (4 = April).</summary>
    public int FinancialYearStartMonth { get; set; } = 4;

    /// <summary>As on the Tally print: SGST + CGST (or IGST) lines under the items, total including GST.</summary>
    public TaxPresentation TaxPresentation { get; set; } = TaxPresentation.ComputeTax;
    public bool RoundOffTotal { get; set; } = true;

    /// <summary>Users (not admins) may edit or cancel a quotation for this many days after it was first saved.</summary>
    public int UserEditDays { get; set; } = 7;

    /// <summary>Capitalise the first letter of each word while typing in the quotation's text boxes (like Tally).</summary>
    public bool TitleCase { get; set; } = true;

    /// <summary>Default packing &amp; forwarding: either a fixed amount or a percentage of the subtotal.</summary>
    public decimal DefaultPackingForwardingAmount { get; set; }
    public decimal DefaultPackingForwardingPercent { get; set; }

    /// <summary>
    /// No longer used (Round 37: Duplicate copies every rate exactly). Kept so saved settings still read.
    /// </summary>
    public bool RefreshRatesOnDuplicate { get; set; } = true;

    /// <summary>Round 37 (Settings → PDF): the note printed on a USD quotation's PDF.</summary>
    public string UsdPdfNote { get; set; } = UsdPdfNotes.Full;

    /// <summary>Round 38 (PL-1). No longer used: Round 39 (GR-2) each user's own gear switch decides. Kept so saved settings read.</summary>
    public bool ProductLinksOnPdf { get; set; } = true;

    /// <summary>Allow generating a quotation when the last Tally sync is stale (with warning + audit).</summary>
    public bool AllowStaleDataOverride { get; set; } = true;

    /// <summary>
    /// Users may look at everyone's quotations but change, approve, cancel, duplicate, print or seal only their own
    /// (administrator switch; off at first). Administrators always may.
    /// </summary>
    public bool UsersChangeOnlyTheirOwn { get; set; }

    /// <summary>Proforma invoices can be made (administrator switch; off at first). Proforma invoices already made stay in History.</summary>
    public bool ProformaEnabled { get; set; }

    /// <summary>Won / Lost / Follow-up on quotations (administrator switch; off by default).</summary>
    public bool TrackOutcomes { get; set; }
    /// <summary>Follow-up date = approval date + this many days.</summary>
    public int FollowUpDays { get; set; } = 3;

    /// <summary>WhatsApp button on approved quotations and proforma invoices (administrator switch; off by default).</summary>
    public bool WhatsAppButton { get; set; }

    /// <summary>
    /// Greetings for everyone (administrator switch; off by default): "Assalamu Alaikum" after signing in, "Alhamdulillah" when
    /// a quotation is approved, "JazakAllah Khair" when the app is closed.
    /// </summary>
    public bool Greetings { get; set; }

    /// <summary>The hidden XO game (Ctrl+Alt+Shift+X) for everyone (administrator switch; off by default).</summary>
    public bool XoGame { get; set; }

    /// <summary>Round 39 (Z8): internal notes on quotations (Settings → Features "Notes"; off by default).</summary>
    public bool InternalNotes { get; set; }

    /// <summary>
    /// Seal PIN (administrator switch; off by default, Round 35): On = users type their 4-digit seal PIN before sealing a PDF;
    /// Off = the Seal switch seals straight away (the seal picture is still needed).
    /// </summary>
    public bool SealPin { get; set; }

    /// <summary>
    /// Round 36 (administrator switch; off by default): "Copy from Tally invoice" on the quotation page reads the chosen
    /// customer's sales invoices of the last 12 months from Tally (read only, one customer, only when clicked).
    /// </summary>
    public bool CopyFromTallyInvoice { get; set; }

    /// <summary>
    /// Round 44 (TI-1, administrator switch; off by default): the "Invoices" page finds Tally sales invoices by PO / buyer's
    /// order no., references, invoice no., party, item or amount over 1–12 months (read only, only when Search is pressed).
    /// </summary>
    public bool InvoicesPage { get; set; }

    /// <summary>Round 44 (FU-1): the follow-up days after approval (default Day 1, Day 3, Day 5).</summary>
    public List<int> FollowUpSteps { get; set; } = [1, 3, 5];
    /// <summary>Round 44 (FU-1): the message for each step ({contact} {number} {date} {amount} {company}); index = step.</summary>
    public List<string> FollowUpTexts { get; set; } =
    [
        "Dear {contact}, hope you received our quotation {number} dated {date}. Please let us know if you need anything.",
        "Dear {contact}, following up on our quotation {number} dated {date} ({amount}). Kindly share your feedback.",
        "Dear {contact}, a final reminder about our quotation {number} dated {date}. We would be glad to receive your order. — {company}",
    ];
    /// <summary>Round 44 (FU-1): after the last day: 0 = ask Won / Lost (default), N &gt; 0 = keep reminding every N days.</summary>
    public int FollowUpRepeatDays { get; set; }

    /// <summary>
    /// Round 36 (administrator switch; off by default): every evening at <see cref="EveningSummaryTime"/> a summary of the
    /// day (quotations and value, per user, won / lost, drafts, follow-ups tomorrow) goes to the administrator: by e-mail
    /// (the Gmail connection, to <see cref="EveningSummaryEmail"/>) and on the administrator's screen with a WhatsApp button.
    /// </summary>
    public bool EveningSummary { get; set; }
    /// <summary>"19:00" (the server PC's time).</summary>
    public string EveningSummaryTime { get; set; } = "19:00";
    /// <summary>The address the summary is e-mailed to; empty = no e-mail (only on the administrator's screen).</summary>
    public string EveningSummaryEmail { get; set; } = "";

    /// <summary>
    /// Stars (administrator switch; on by default): each user stars the items and customers they quote often (☆ / ★ in the
    /// search lists, PC and phone); starred ones come first in every search.
    /// </summary>
    public bool Stars { get; set; } = true;

    /// <summary>
    /// Festival looks (administrator switch; on by default): on Eid and Diwali the app wears a festival look (Eid: green
    /// night, gold crescent, lanterns and domes; Diwali: plum night, fireworks, rangoli and diyas) and greets everyone, then
    /// goes back to each user's own theme. PC, Mac and phone.
    /// </summary>
    public bool FestivalLooks { get; set; } = true;
    /// <summary>The message typed into WhatsApp. {number} = the quotation number, {customer} = the customer.</summary>
    public string WhatsAppMessage { get; set; } = "Dear Sir, please find our quotation {number} attached.";
    /// <summary>The message of the WhatsApp button in the To Follow Up list ({number}, {date}, {customer}).</summary>
    public string WhatsAppFollowUpMessage { get; set; } =
        "Dear Sir, following up on our quotation {number} dated {date}. Kindly let us know your feedback.";
    /// <summary>Tally data older than this (hours) is considered stale.</summary>
    public int StaleDataHours { get; set; } = 24;

    /// <summary>Require HSN/SAC for every line before a PDF can be generated.</summary>
    public bool RequireHsn { get; set; } = true;

    public string CurrencyWordsPrefix { get; set; } = "INR";

    /// <summary>Heading printed at the top of a quotation PDF (as typed).</summary>
    public string QuotationHeading { get; set; } = DefaultQuotationHeading;
    /// <summary>Heading printed at the top of a proforma invoice PDF (as typed).</summary>
    public string ProformaHeading { get; set; } = DefaultProformaHeading;
    /// <summary>PDF layout for users who have not chosen one in My Settings.</summary>
    public string DefaultPdfLayout { get; set; } = PdfLayouts.Tally;
    /// <summary>Heading of the Zoho PDF layout.</summary>
    public string ModernHeading { get; set; } = "Quotation/Proforma";
    public const string DefaultQuotationHeading = "QUOTATION";
    public const string DefaultProformaHeading = "PROFORMA INVOICE";

    /// <summary>"Part No." column on quotation PDFs.</summary>
    public bool PartNumberOnQuotations { get; set; } = true;
    /// <summary>"Part No." column on proforma invoice PDFs.</summary>
    public bool PartNumberOnProforma { get; set; } = true;

    /// <summary>A document just over one page is printed slightly smaller (down to 90 %) so it fits on one page.</summary>
    public bool ShrinkToFitOnePage { get; set; } = true;

    /// <summary>How the buyer and consignee are printed (like Tally's "Party Details" print options).</summary>
    public PartyPrintSettings PartyPrint { get; set; } = new();
}

/// <summary>Round 37: the note on a USD quotation's PDF (Settings → PDF).</summary>
public static class UsdPdfNotes
{
    /// <summary>"Amounts in US dollars (USD), without GST. 1 USD = ₹ 84.20."</summary>
    public const string Full = "Full";
    /// <summary>"Amounts in US dollars (USD)." (no rupee rate)</summary>
    public const string DollarsOnly = "DollarsOnly";
    /// <summary>No note.</summary>
    public const string None = "None";

    public static readonly string[] All = [Full, DollarsOnly, None];

    /// <summary>The note's text ("" for none).</summary>
    public static string Text(string? choice, decimal exchangeRate) => choice switch
    {
        DollarsOnly => "Amounts in US dollars (USD).",
        None => "",
        _ => $"Amounts in US dollars (USD), without GST. 1 USD = ₹ {exchangeRate.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture)}.",
    };
}

/// <summary>The PDF layouts each user can choose in My Settings.</summary>
public static class PdfLayouts
{
    /// <summary>Like the TallyPrime print (boxes, amount in words, HSN table on proforma invoices).</summary>
    public const string Tally = "Tally";
    /// <summary>T.SAIFUDDIN &amp; CO's modern design (logo banner, maroon corners), docs/templates/modern-z.</summary>
    public const string Zoho = "Zoho";
    /// <summary>Round 35: white space, thin lines, small grey labels (design B).</summary>
    public const string Minimal = "Minimal";

    public static readonly string[] All = [Tally, Zoho, Minimal];

    public static bool IsValid(string? layout) => layout is Tally or Zoho or Minimal;
}

/// <summary>When the "Consignee (Ship to)" block is printed.</summary>
public enum ConsigneePrint
{
    /// <summary>Always a separate consignee block.</summary>
    Yes,
    /// <summary>Never; the buyer block only.</summary>
    No,
    /// <summary>Only when the goods go elsewhere than the buyer's address.</summary>
    OnlyWhenDifferent,
    /// <summary>One block captioned "Buyer/Consignee" when they are the same, otherwise two blocks.</summary>
    CombinedWhenSame,
}

/// <summary>Tally's "Display name for Parties".</summary>
public enum PartyDisplayName
{
    NameOnly,
    AliasOnly,
    /// <summary>Name (Alias)</summary>
    NameAndAlias,
    /// <summary>Alias (Name)</summary>
    AliasAndName,
}

/// <summary>
/// Party details on the PDF, as Tally's print configuration "Party Details". The defaults are T.Saifuddin &amp; Co.'s
/// Tally settings. They apply to the buyer and to the consignee.
/// </summary>
public sealed class PartyPrintSettings
{
    /// <summary>The Contact (phone) line. Before Round 18 it also switched the E-Mail line.</summary>
    public bool ShowContactDetails { get; set; } = true;
    /// <summary>The contact person's name before the phone number ("Contact : Mr. X, 98…"), with the Contact line.</summary>
    public bool ShowContactPerson { get; set; }
    /// <summary>The E-Mail line; not saved yet (settings from before Round 18) = as <see cref="ShowContactDetails"/>.</summary>
    public bool? ShowContactEmail { get; set; }
    /// <summary>The E-Mail line is printed.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public bool ShowEmail
    {
        get => ShowContactEmail ?? ShowContactDetails;
        set => ShowContactEmail = value;
    }
    /// <summary>Name and address from the Tally ledger instead of what was typed on the quotation.</summary>
    public bool NameAndAddressFromMaster { get; set; }
    /// <summary>The address on one line, separated by commas.</summary>
    public bool AddressInContinuousLine { get; set; }
    public PartyDisplayName DisplayName { get; set; } = PartyDisplayName.NameOnly;
    /// <summary>GSTIN/UIN line (Tally: "Show Buyer's Tax Registration No." and "Show Buyer's GSTIN").</summary>
    public bool ShowGstin { get; set; } = true;
    /// <summary>PAN/IT No. line, from the Tally ledger.</summary>
    public bool ShowPan { get; set; }
    public bool ShowStateNameAndCode { get; set; } = true;
    /// <summary>When the "Consignee (Ship to)" block is printed.</summary>
    public ConsigneePrint Consignee { get; set; } = ConsigneePrint.CombinedWhenSame;
    /// <summary>Settings saved before <see cref="Consignee"/> existed: false meant no consignee block.</summary>
    public bool? ShowConsignee { get; set; }

    /// <summary>The consignee choice, honouring an older "Show Consignee details: No".</summary>
    public ConsigneePrint EffectiveConsignee => ShowConsignee == false ? ConsigneePrint.No : Consignee;
    /// <summary>PIN code at the end of the address ("Bangalore - 562111").</summary>
    public bool ShowPinCode { get; set; } = true;
    /// <summary>The address wraps within half the width of the box (name, GSTIN, state and contact keep the full width).</summary>
    public bool AddressHalfWidth { get; set; }
}
