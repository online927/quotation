namespace Quotation.Core.Domain;

/// <summary>Lifecycle of a quotation. Only a user can move a quotation to Approved/Generated.</summary>
/// <summary>Kind of document: a quotation or a proforma invoice (both only in this app, never in Tally).</summary>
public enum DocumentType
{
    Quotation = 0,
    ProformaInvoice = 1,
}

public enum QuotationStatus
{
    Draft = 0,
    PendingReview = 1,
    Approved = 2,
    Generated = 3,
    Cancelled = 4,
}

/// <summary>What became of a sent quotation (Settings > Quotation > Track won / lost).</summary>
public enum QuotationOutcome
{
    Open = 0,
    Won = 1,
    Lost = 2,
}

/// <summary>Where a quotation came from.</summary>
public enum QuotationSource
{
    Manual = 0,
    Ai = 1,
    Gmail = 2,
    /// <summary>Made on the Formater page from pasted text; the customer and items may be typed (not in Tally).</summary>
    Formater = 3,
}

/// <summary>Processing state of an ingested e-mail.</summary>
public enum EmailProcessingStatus
{
    Unprocessed = 0,
    Processing = 1,
    DraftCreated = 2,
    Completed = 3,
    Failed = 4,
    Ignored = 5,
}

public enum UserRole
{
    User = 0,
    Admin = 1,
    /// <summary>Round 44 (RO-1): can look at everything and share approved PDFs, but cannot change anything.</summary>
    ViewOnly = 2,
}

/// <summary>How GST is presented on the quotation.</summary>
public enum TaxPresentation
{
    /// <summary>Show GST % per line only; totals are exclusive of GST (standard Tally quotation).</summary>
    RateOnly = 0,
    /// <summary>Compute CGST/SGST or IGST and include it in the grand total.</summary>
    ComputeTax = 1,
}

public enum SyncKind
{
    Full = 0,
    Incremental = 1,
    /// <summary>Complete read of last quoted/sold rates from Tally's vouchers.</summary>
    LastRates = 2,
}

public enum SyncStatus
{
    Running = 0,
    Succeeded = 1,
    Failed = 2,
    Skipped = 3,
}

/// <summary>State of an AI-analysed request (typed instruction or e-mail) in the AI Inbox.</summary>
public enum AiRequestStatus
{
    Processing = 0,
    ReadyForReview = 1,
    NeedsClarification = 2,
    NotAQuotation = 3,
    DraftCreated = 4,
    Dismissed = 5,
    Failed = 6,
}
