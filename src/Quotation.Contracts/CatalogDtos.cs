using Quotation.Core.Domain;
namespace Quotation.Contracts;

public sealed record ProductSummaryDto(
    int Id,
    string Name,
    string PartNumber,
    string Brand,
    string StockGroup,
    string Unit,
    string Hsn,
    decimal? GstRate,
    decimal? Rate,
    string Description,
    /// <summary>Empty when <see cref="Rate"/> is the Tally selling price; otherwise where the last rate came from.</summary>
    string RateNote = "",
    /// <summary>Marked "Do Not Use" in its Tally description (e.g. DNU): not offered when making quotations.</summary>
    bool Hidden = false)
{
    /// <summary>Round 38 (PL-1): the product's web page from the loaded links ("" = none).</summary>
    public string Link { get; init; } = "";
    /// <summary>Round 44 (PI-1): the product has a picture (GET api/products/{id}/picture); false = nothing shown at all.</summary>
    public bool HasPicture { get; init; }
}

/// <summary>Round 38 (PL-1): one row of the product links Excel (product code, web link).</summary>
public sealed record ProductLinkRowDto(string Code, string Url);

/// <summary>Round 38 (PL-1): what loading the product links did.</summary>
public sealed record ProductLinksResultDto(int Rows, int Linked, IReadOnlyList<string> NotFound, IReadOnlyList<string> BadLinks);

public sealed record SearchMatchDto(bool AllTermsMatched, bool ExactName, bool ExactIdentifier, bool UsedFuzzy, IReadOnlyList<string> MatchedFields);

public sealed record ProductSearchHitDto(ProductSummaryDto Product, double Score, SearchMatchDto Match)
{
    /// <summary>Starred by this user (shown first in searches when Stars is on).</summary>
    public bool IsStarred { get; init; }

    /// <summary>A heading over this row in a pick list ("★ YOUR STARRED …" / "OTHER MATCHES"; set by the app, not sent).</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public string? Heading { get; init; }

    /// <summary>Shown wherever a hit is displayed as text, so a raw record dump never reaches the user.</summary>
    public override string ToString() => Product.Name;
}

public sealed record ProductDetailDto(
    int Id,
    string Name,
    IReadOnlyList<string> Aliases,
    string PartNumber,
    string Brand,
    string Manufacturer,
    string Category,
    string StockGroup,
    string Unit,
    string Description,
    string Hsn,
    decimal? GstRate,
    string GstSource,
    decimal? Rate,
    DateOnly? RateDate,
    string RateSource,
    bool IsDeleted,
    DateTime LastSyncedUtc,
    bool Hidden = false);

public sealed record AddressDto(string Name, IReadOnlyList<string> Lines, string StateName, string StateCode, string Pincode);

public sealed record CustomerSummaryDto(
    int Id,
    string Name,
    string MailingName,
    string Address,
    string StateName,
    string StateCode,
    string Gstin,
    string ContactPerson,
    string Phone,
    string Email);

public sealed record CustomerSearchHitDto(CustomerSummaryDto Customer, double Score, SearchMatchDto Match)
{
    /// <summary>Starred by this user (shown first in searches when Stars is on).</summary>
    public bool IsStarred { get; init; }

    /// <summary>A heading over this row in a pick list ("★ YOUR STARRED …" / "OTHER MATCHES"; set by the app, not sent).</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public string? Heading { get; init; }

    /// <summary>Shown wherever a hit is displayed as text, so a raw record dump never reaches the user.</summary>
    public override string ToString() => Customer.Name;
}

public sealed record CustomerDetailDto(
    int Id,
    string Name,
    IReadOnlyList<string> Aliases,
    string MailingName,
    string LedgerGroup,
    IReadOnlyList<string> AddressLines,
    string StateName,
    string StateCode,
    string Pincode,
    string Country,
    string Gstin,
    bool GstinValid,
    string GstRegistrationType,
    string Pan,
    string ContactPerson,
    string Phone,
    string Mobile,
    string Email,
    IReadOnlyList<AddressDto> ShipToAddresses,
    bool IsDeleted,
    DateTime LastSyncedUtc);

/// <summary>Formater page: a typed customer or item name and the Tally ledger / item chosen for it ("Use"), for every PC.</summary>
public sealed record FormaterMatchDto(string Kind, string Typed, int TallyId, string TallyName = "")
{
    public const string Customer = "Customer", Product = "Product";

    /// <summary>The key a typed name is remembered by: lower case, single spaces.</summary>
    public static string Normalize(string typed) =>
        string.Join(' ', typed.Trim().ToLowerInvariant().Split(' ', StringSplitOptions.RemoveEmptyEntries));
}

/// <summary>The items and customers a user starred (Settings > Quotation > Stars, administrator switch).</summary>
public sealed record StarsDto(IReadOnlyList<int> ProductIds, IReadOnlyList<int> CustomerIds, bool Enabled = true);

/// <summary>Star (On) or unstar an item ("product") or a customer ("customer").</summary>
public sealed record StarRequest(string Kind, int Id, bool On);

/// <summary>Round 36: a customer's sales invoice from Tally (copy items from a Tally invoice).</summary>
public sealed record TallyInvoiceDto(string Number, DateOnly Date, string VoucherType, decimal Total, IReadOnlyList<TallyInvoiceLineDto> Lines);

/// <summary>
/// Round 36: one item of a Tally invoice: the quantity and rate on the invoice, and the item as it is in Tally today
/// (<see cref="Product"/> null = not in Tally now, skipped).
/// </summary>
public sealed record TallyInvoiceLineDto(string ItemName, decimal Quantity, string Unit, decimal InvoiceRate, ProductSummaryDto? Product);

/// <summary>Round 36: the PDF datasheet of an item (Products page).</summary>
public sealed record DatasheetDto(int ProductId, string FileName, int Pages, long Bytes, bool AddToPdf, string UploadedBy, DateTime UploadedUtc);

/// <summary>
/// Round 44 (TI-1): one Tally sales invoice found on the Invoices page: party, buyer's order no. and date, references,
/// amount and items, plus the app's quotation whose buyer's / other reference equals that order no. (if any).
/// </summary>
public sealed record InvoiceFoundDto(string Number, DateOnly Date, string Party, string OrderNo, DateOnly? OrderDate,
    string Reference, string OtherRef, decimal Amount, IReadOnlyList<TallyInvoiceLineDto> Lines,
    Guid? QuotationId = null, string? QuotationNumber = null, int? CustomerId = null);

/// <summary>CC-1: one of the customer's last quotations / proformas on the history card.</summary>
public sealed record CustomerHistoryRowDto(Guid Id, string Number, DateOnly Date, DocumentType DocType, string Result, decimal GrandTotal,
    string Currency, string Items);

/// <summary>CC-1: an item quoted often to this customer.</summary>
public sealed record CustomerOftenItemDto(string Name, int Count);

/// <summary>CC-1: the customer's history card (this app's own quotations and follow-ups; Tally is not read).</summary>
public sealed record CustomerHistoryDto(
    int CustomerId, string Name, string StateName, string Gstin, string City, string YearLabel,
    int Quotations, decimal QuotedValue, int Won, decimal WonValue, int Lost, int? WinRate,
    IReadOnlyList<CustomerHistoryRowDto> Recent, IReadOnlyList<CustomerOftenItemDto> Often,
    DateTime? LastContactUtc, string? LastContactKind, string? LastContactBy);
