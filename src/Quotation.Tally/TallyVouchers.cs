using System.Globalization;
using System.Runtime.CompilerServices;
using System.Xml.Linq;

namespace Quotation.Tally;

/// <summary>A voucher type and the type it is derived from (e.g. "TS Quotation" → "Quotation").</summary>
public sealed record TallyVoucherTypeInfo(string Name, string Parent, string ReservedName);

/// <summary>One item line of a sales/quotation voucher: the rate at which an item was sold or quoted.</summary>
public sealed record TallyRateLine(
    DateOnly Date,
    string VoucherType,
    string VoucherNumber,
    string Party,
    long AlterId,
    string ItemName,
    decimal Rate,
    string Unit);

/// <summary>Round 36: one item line of a sales invoice (copy items from a Tally invoice).</summary>
public sealed record TallyInvoiceLine(string ItemName, decimal Quantity, string Unit, decimal Rate, decimal Amount);

/// <summary>Round 36: a customer's sales invoice as read from Tally (read only).</summary>
public sealed record TallyInvoice(DateOnly Date, string VoucherType, string Number, string Party, IReadOnlyList<TallyInvoiceLine> Lines)
{
    /// <summary>Round 44 (TI-1): buyer's order no. and date, reference no. and other references.</summary>
    public string OrderNo { get; init; } = "";
    public DateOnly? OrderDate { get; init; }
    public string Reference { get; init; } = "";
    public string OtherRef { get; init; } = "";
    public decimal Total => Lines.Sum(l => l.Amount);
}

/// <summary>Parses voucher types and the item lines of vouchers.</summary>
public static class TallyVoucherParser
{
    public static TallyVoucherTypeInfo ParseVoucherType(XElement e) => new(
        TallyCompanyService.NameOf(e),
        TallyText.Text(e, "PARENT"),
        TallyText.Clean(e.Attribute("RESERVEDNAME")?.Value));

    /// <summary>
    /// Item lines with a usable rate. Cancelled/deleted vouchers give none. Invoice-mode vouchers list items in
    /// ALLINVENTORYENTRIES (or INVENTORYENTRIES); accounting-mode vouchers under the ledger's INVENTORYALLOCATIONS.
    /// </summary>
    public static IReadOnlyList<TallyRateLine> ParseRateLines(XElement v)
    {
        if (TallyText.Bool(TallyText.Text(v, "ISCANCELLED")) || TallyText.Bool(TallyText.Text(v, "ISDELETED"))) return [];
        var date = TallyText.Date(TallyText.Text(v, "DATE"));
        if (date is null) return [];
        var type = TallyText.Text(v, "VOUCHERTYPENAME");
        if (type.Length == 0) type = TallyText.Clean(v.Attribute("VCHTYPE")?.Value);
        var number = TallyText.Text(v, "VOUCHERNUMBER");
        var party = TallyText.Text(v, "PARTYLEDGERNAME");
        if (party.Length == 0) party = TallyText.Text(v, "PARTYNAME");
        var alterId = TallyText.Long(TallyText.Text(v, "ALTERID"));

        var entries = v.Elements("ALLINVENTORYENTRIES.LIST").ToList();
        if (entries.Count == 0) entries = v.Elements("INVENTORYENTRIES.LIST").ToList();
        if (entries.Count == 0)
        {
            entries = v.Elements("LEDGERENTRIES.LIST").Concat(v.Elements("ALLLEDGERENTRIES.LIST"))
                .SelectMany(l => l.Elements("INVENTORYALLOCATIONS.LIST")).ToList();
        }

        var lines = new List<TallyRateLine>();
        foreach (var entry in entries)
        {
            var item = TallyText.Text(entry, "STOCKITEMNAME");
            if (item.Length == 0) continue;
            var rawRate = TallyText.Text(entry, "RATE");
            var rate = TallyText.Decimal(rawRate) is { } r ? Math.Abs(r) : 0m;
            var unit = TallyText.RateUnit(rawRate);
            if (rate == 0)
            {
                // Only an amount was entered: derive the rate from amount and billed quantity.
                var qty = Quantity(TallyText.Text(entry, "BILLEDQTY")) ?? Quantity(TallyText.Text(entry, "ACTUALQTY"));
                var amount = TallyText.Decimal(TallyText.Text(entry, "AMOUNT"));
                if (qty is { } q && q != 0 && amount is { } a) rate = Math.Round(Math.Abs(a / q), 2);
                if (unit.Length == 0) unit = QuantityUnit(TallyText.Text(entry, "BILLEDQTY"));
            }
            if (rate <= 0) continue;
            lines.Add(new TallyRateLine(date.Value, type, number, party, alterId, item, rate, unit));
        }
        return lines;
    }

    /// <summary>Round 36: a sales invoice with its item lines (quantity, rate, amount); null when cancelled or without items.</summary>
    public static TallyInvoice? ParseInvoice(XElement v)
    {
        if (TallyText.Bool(TallyText.Text(v, "ISCANCELLED")) || TallyText.Bool(TallyText.Text(v, "ISDELETED"))) return null;
        if (TallyText.Date(TallyText.Text(v, "DATE")) is not { } date) return null;
        var type = TallyText.Text(v, "VOUCHERTYPENAME");
        if (type.Length == 0) type = TallyText.Clean(v.Attribute("VCHTYPE")?.Value);
        var party = TallyText.Text(v, "PARTYLEDGERNAME");
        if (party.Length == 0) party = TallyText.Text(v, "PARTYNAME");
        var entries = v.Elements("ALLINVENTORYENTRIES.LIST").ToList();
        if (entries.Count == 0) entries = v.Elements("INVENTORYENTRIES.LIST").ToList();
        if (entries.Count == 0)
            entries = v.Elements("LEDGERENTRIES.LIST").Concat(v.Elements("ALLLEDGERENTRIES.LIST")).SelectMany(l => l.Elements("INVENTORYALLOCATIONS.LIST")).ToList();
        var lines = new List<TallyInvoiceLine>();
        foreach (var entry in entries)
        {
            var item = TallyText.Text(entry, "STOCKITEMNAME");
            if (item.Length == 0) continue;
            var billed = TallyText.Text(entry, "BILLEDQTY");
            if (billed.Trim().Length == 0) billed = TallyText.Text(entry, "ACTUALQTY");
            var qty = Quantity(billed) is { } q ? Math.Abs(q) : 1m;
            var rawRate = TallyText.Text(entry, "RATE");
            var amount = TallyText.Decimal(TallyText.Text(entry, "AMOUNT")) is { } a ? Math.Abs(a) : 0m;
            var rate = TallyText.Decimal(rawRate) is { } r ? Math.Abs(r) : qty != 0 ? Math.Round(amount / qty, 2) : 0m;
            var unit = QuantityUnit(billed);
            if (unit.Length == 0) unit = TallyText.RateUnit(rawRate);
            lines.Add(new TallyInvoiceLine(item, qty, unit, rate, amount > 0 ? amount : Math.Round(rate * qty, 2)));
        }
        if (lines.Count == 0) return null;
        var orders = v.Elements("INVOICEORDERLIST.LIST").ToList();
        return new TallyInvoice(date, type, TallyText.Text(v, "VOUCHERNUMBER"), party, lines)
        {
            OrderNo = string.Join(", ", orders.Select(o => TallyText.Text(o, "BASICPURCHASEORDERNO")).Where(n => n.Length > 0)),
            OrderDate = orders.Select(o => TallyText.Date(TallyText.Text(o, "BASICORDERDATE"))).FirstOrDefault(d => d is not null),
            Reference = TallyText.Text(v, "REFERENCE"),
            OtherRef = TallyText.Text(v, "BASICORDERREF"),
        };
    }

    /// <summary>" 2 NOS" → 2.</summary>
    private static decimal? Quantity(string text)
    {
        var parts = TallyText.Clean(text).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return parts.Length > 0 && decimal.TryParse(parts[0], NumberStyles.Number, CultureInfo.InvariantCulture, out var q) ? q : null;
    }

    /// <summary>" 2 NOS" → "NOS".</summary>
    private static string QuantityUnit(string text)
    {
        var parts = TallyText.Clean(text).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return parts.Length > 1 ? parts[1] : "";
    }
}

/// <summary>Decides which voucher types give "last rates".</summary>
public static class TallyRateVoucherTypes
{
    /// <summary>Base types whose vouchers (and all types derived from them) carry selling rates.</summary>
    public static readonly string[] DefaultBaseTypes = ["Sales", "Quotation"];

    /// <summary>
    /// The configured voucher types if any; otherwise every type that is, or is derived from, Sales or Quotation
    /// (e.g. "GST Sales", "TS Quotation").
    /// </summary>
    public static IReadOnlyList<string> Select(IEnumerable<TallyVoucherTypeInfo> all, IReadOnlyCollection<string> configured)
    {
        var types = all.Where(t => t.Name.Length > 0).GroupBy(t => t.Name, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
        var wanted = configured.Where(c => !string.IsNullOrWhiteSpace(c)).Select(c => c.Trim()).ToList();
        if (wanted.Count > 0)
        {
            return wanted.Select(w => types.TryGetValue(w, out var t) ? t.Name : w).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        }
        return types.Values.Where(t => DefaultBaseTypes.Contains(BaseType(t, types), StringComparer.OrdinalIgnoreCase))
            .Select(t => t.Name).OrderBy(n => n, StringComparer.OrdinalIgnoreCase).ToList();
    }

    /// <summary>
    /// The fewest voucher types to request so that every selected type is covered: a selected type whose parent is
    /// also selected comes with its parent (requests include derived types).
    /// </summary>
    public static IReadOnlyList<string> RequestRoots(IEnumerable<TallyVoucherTypeInfo> all, IReadOnlyList<string> selected)
    {
        var types = all.Where(t => t.Name.Length > 0).GroupBy(t => t.Name, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
        var chosen = selected.ToHashSet(StringComparer.OrdinalIgnoreCase);
        return selected.Where(name =>
        {
            var current = types.TryGetValue(name, out var t) ? t : null;
            for (var depth = 0; current is not null && depth < 20; depth++)
            {
                if (current.Parent.Length == 0 || current.Parent.Equals(current.Name, StringComparison.OrdinalIgnoreCase)) break;
                if (chosen.Contains(current.Parent)) return false;
                current = types.TryGetValue(current.Parent, out var p) ? p : null;
            }
            return true;
        }).ToList();
    }

    private static string BaseType(TallyVoucherTypeInfo type, Dictionary<string, TallyVoucherTypeInfo> all)
    {
        var current = type;
        for (var depth = 0; depth < 20; depth++)
        {
            if (current.ReservedName.Length > 0) return current.ReservedName;
            if (current.Parent.Length == 0 || current.Parent.Equals(current.Name, StringComparison.OrdinalIgnoreCase) ||
                !all.TryGetValue(current.Parent, out var parent))
            {
                return current.Parent.Length > 0 ? current.Parent : current.Name;
            }
            current = parent;
        }
        return current.Name;
    }
}

/// <summary>
/// Reads voucher types and sales/quotation item rates from Tally (export only). Vouchers are requested per voucher
/// type through Tally's own index ("Child Of"), for a limited date range, so Tally never scans every voucher.
/// </summary>
public sealed class TallyVoucherService(TallyXmlClient client)
{
    internal static readonly string[] VoucherMethods =
    [
        "Date", "GUID", "AlterID", "VoucherTypeName", "VoucherNumber", "PartyLedgerName", "IsCancelled", "IsDeleted",
        "AllInventoryEntries",
    ];

    /// <summary>Round 44 (TI-1): the same, plus the order details printed on an invoice.</summary>
    internal static readonly string[] InvoiceMethods = [.. VoucherMethods, "Reference", "BasicOrderRef", "InvoiceOrderList"];

    public async Task<IReadOnlyList<TallyVoucherTypeInfo>> GetVoucherTypesAsync(CancellationToken ct = default)
    {
        var request = TallyRequestBuilder.Collection(new TallyCollectionRequest
        {
            Name = "QtVoucherTypes",
            Type = "VoucherType",
            NativeMethods = ["Name", "Parent"],
        }, client.Options.CompanyName);
        var list = new List<TallyVoucherTypeInfo>();
        await foreach (var e in client.StreamObjectsAsync(request, "VOUCHERTYPE", ct)) list.Add(TallyVoucherParser.ParseVoucherType(e));
        return list;
    }

    /// <summary>
    /// Item lines of the vouchers of <paramref name="voucherType"/> and the types derived from it, dated
    /// <paramref name="from"/>..<paramref name="to"/> (Tally's period), optionally only those altered after an AlterID.
    /// </summary>
    public async Task<IReadOnlyList<TallyRateLine>> GetRateLinesAsync(string voucherType, DateOnly from, DateOnly to,
        long? changedAfterAlterId = null, CancellationToken ct = default)
    {
        var filters = new Dictionary<string, string>();
        if (changedAfterAlterId is > 0) filters["QtRateChanged"] = $"$AlterID > {changedAfterAlterId.Value}";
        var request = TallyRequestBuilder.Collection(new TallyCollectionRequest
        {
            Name = "QtRateVouchers",
            Type = "Vouchers : VoucherType",
            ChildOf = voucherType,
            BelongsTo = true,
            NativeMethods = VoucherMethods,
            Filters = filters,
        }, client.Options.CompanyName, new Dictionary<string, string>
        {
            ["SVFROMDATE"] = from.ToString("yyyyMMdd", CultureInfo.InvariantCulture),
            ["SVTODATE"] = to.ToString("yyyyMMdd", CultureInfo.InvariantCulture),
        });
        var lines = new List<TallyRateLine>();
        await foreach (var v in client.StreamObjectsAsync(request, "VOUCHER", ct)) lines.AddRange(TallyVoucherParser.ParseRateLines(v));
        return lines;
    }

    /// <summary>
    /// Round 36: one customer's invoices of <paramref name="voucherType"/> (and its derived types, e.g. Sales → "GST Sales")
    /// dated <paramref name="from"/>..<paramref name="to"/>, newest first. One request through Tally's voucher-type index,
    /// filtered to the party, so Tally reads little. Export only: nothing in Tally is changed.
    /// </summary>
    public async Task<IReadOnlyList<TallyInvoice>> GetPartyInvoicesAsync(string voucherType, string party, DateOnly from, DateOnly to,
        CancellationToken ct = default)
    {
        var request = TallyRequestBuilder.Collection(new TallyCollectionRequest
        {
            Name = "QtPartyInvoices",
            Type = "Vouchers : VoucherType",
            ChildOf = voucherType,
            BelongsTo = true,
            NativeMethods = InvoiceMethods,
            Filters = new Dictionary<string, string> { ["QtParty"] = "$PartyLedgerName = " + TallyText.TdlString(party) },
        }, client.Options.CompanyName, new Dictionary<string, string>
        {
            ["SVFROMDATE"] = from.ToString("yyyyMMdd", CultureInfo.InvariantCulture),
            ["SVTODATE"] = to.ToString("yyyyMMdd", CultureInfo.InvariantCulture),
        });
        var list = new List<TallyInvoice>();
        await foreach (var v in client.StreamObjectsAsync(request, "VOUCHER", ct))
            if (TallyVoucherParser.ParseInvoice(v) is { } invoice && invoice.Party.Equals(party, StringComparison.OrdinalIgnoreCase)
                && invoice.Date >= from && invoice.Date <= to)
                list.Add(invoice);
        return list.OrderByDescending(i => i.Date).ThenByDescending(i => i.Number, StringComparer.Ordinal).ToList();
    }

    /// <summary>
    /// Round 44 (TI-1, Invoices page): every party's invoices of <paramref name="voucherType"/> (and derived types) dated
    /// <paramref name="from"/>..<paramref name="to"/>, newest first. One request through Tally's voucher-type index for the
    /// period only, made when someone presses Search (never while typing). Export only: nothing in Tally is changed.
    /// </summary>
    public async Task<IReadOnlyList<TallyInvoice>> GetInvoicesAsync(string voucherType, DateOnly from, DateOnly to, CancellationToken ct = default)
    {
        var request = TallyRequestBuilder.Collection(new TallyCollectionRequest
        {
            Name = "QtInvoices",
            Type = "Vouchers : VoucherType",
            ChildOf = voucherType,
            BelongsTo = true,
            NativeMethods = InvoiceMethods,
        }, client.Options.CompanyName, new Dictionary<string, string>
        {
            ["SVFROMDATE"] = from.ToString("yyyyMMdd", CultureInfo.InvariantCulture),
            ["SVTODATE"] = to.ToString("yyyyMMdd", CultureInfo.InvariantCulture),
        });
        var list = new List<TallyInvoice>();
        await foreach (var v in client.StreamObjectsAsync(request, "VOUCHER", ct))
            if (TallyVoucherParser.ParseInvoice(v) is { } invoice && invoice.Date >= from && invoice.Date <= to)
                list.Add(invoice);
        return list.OrderByDescending(i => i.Date).ThenByDescending(i => i.Number, StringComparer.Ordinal).ToList();
    }
}
