using System.Text.RegularExpressions;
using Quotation.Contracts;
using Quotation.Core.Calculation;
using Quotation.Core.Domain;
using Quotation.Data.Entities;
using Quotation.Pdf;

namespace Quotation.Server.Services;

/// <summary>The buyer's Tally ledger, for "Name and Address from Party master", the alias and the PAN.</summary>
public sealed record PartyMaster(string Name, string Alias, IReadOnlyList<string> AddressLines, string Pincode, string Pan)
{
    public static PartyMaster From(Customer c) => new(
        c.MailingName.Length > 0 ? c.MailingName : c.Name,
        c.Aliases.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).FirstOrDefault() ?? "",
        c.Address.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries),
        c.Pincode.Trim(), c.Pan.Trim());
}

/// <summary>Maps a saved quotation to the print model and renders the Tally-style PDF.</summary>
public sealed class PdfQuotationRenderer(ILogger<PdfQuotationRenderer> log, ProductLinkService? links = null, ProductPictureService? pictures = null)
    : IQuotationDocumentRenderer
{
    private readonly QuotationPdfRenderer _renderer = new();

    public byte[] Render(QuotationHeader q, CompanySettings company, QuotationSettings settings, PrintStamp? printed = null, byte[]? seal = null,
        PartyMaster? master = null) =>
        _renderer.Render(ToDocument(q, company, settings, watermark: null, printed: printed, master: master) with { Seal = seal });

    private readonly ModernPdfRenderer _modern = new();

    /// <summary>The Zoho layout (chosen per user in My Settings).</summary>
    public byte[] RenderModern(QuotationHeader q, CompanySettings company, QuotationSettings settings, PrintStamp? printed = null,
        byte[]? seal = null, PartyMaster? master = null) =>
        _modern.Render(ToDocument(q, company, settings, watermark: null, printed: printed, master: master) with { Seal = seal });

    /// <summary>The Zoho layout of an unapproved quotation, with a DRAFT watermark.</summary>
    public byte[] RenderModernPreview(QuotationHeader q, CompanySettings company, QuotationSettings settings, string provisionalNumber,
        PrintStamp? printed = null, PartyMaster? master = null) =>
        _modern.Render(ToDocument(q, company, settings, watermark: "DRAFT", provisionalNumber, printed, master));

    private readonly MinimalPdfRenderer _minimal = new();

    /// <summary>The Minimal layout (Round 35, chosen per user in My Settings).</summary>
    public byte[] RenderMinimal(QuotationHeader q, CompanySettings company, QuotationSettings settings, PrintStamp? printed = null,
        byte[]? seal = null, PartyMaster? master = null) =>
        _minimal.Render(ToDocument(q, company, settings, watermark: null, printed: printed, master: master) with { Seal = seal });

    /// <summary>An approved quotation in <paramref name="layout"/> (Tally, Zoho or Minimal).</summary>
    public byte[] RenderIn(string layout, QuotationHeader q, CompanySettings company, QuotationSettings settings, PrintStamp? printed = null,
        byte[]? seal = null, PartyMaster? master = null) => layout switch
    {
        PdfLayouts.Zoho => RenderModern(q, company, settings, printed, seal, master),
        PdfLayouts.Minimal => RenderMinimal(q, company, settings, printed, seal, master),
        _ => Render(q, company, settings, printed, seal, master),
    };

    /// <summary>A preview with a DRAFT watermark in <paramref name="layout"/> (Tally, Zoho or Minimal).</summary>
    public byte[] RenderPreviewIn(string layout, QuotationHeader q, CompanySettings company, QuotationSettings settings, string provisionalNumber,
        PrintStamp? printed = null, PartyMaster? master = null) => layout switch
    {
        PdfLayouts.Zoho => RenderModernPreview(q, company, settings, provisionalNumber, printed, master),
        PdfLayouts.Minimal => _minimal.Render(ToDocument(q, company, settings, watermark: "DRAFT", provisionalNumber, printed, master)),
        _ => RenderPreview(q, company, settings, provisionalNumber, printed, master),
    };

    public byte[] RenderPreview(QuotationHeader q, CompanySettings company, QuotationSettings settings, string provisionalNumber,
        PrintStamp? printed = null, PartyMaster? master = null) =>
        _renderer.Render(ToDocument(q, company, settings, watermark: "DRAFT", provisionalNumber, printed, master));

    public QuotationDocument ToDocument(QuotationHeader q, CompanySettings company, QuotationSettings settings, string? watermark,
        string? provisionalNumber = null, PrintStamp? printed = null, PartyMaster? master = null)
    {
        var lines = q.Lines.OrderBy(l => l.LineNo).Select(l => new PdfLine(
            l.LineNo,
            l.ItemName,
            WithDelivery(SplitLines(l.Description), l.DueOn),
            l.Hsn,
            q.WithoutGst ? 0m : l.GstRate,
            l.DueOn,
            l.Quantity,
            l.Unit,
            l.Rate,
            l.DiscountPercent,
            l.Amount,
            l.PartNumber)
        {
            // Round 38 (PL-1) / Round 39 (GR-2): a clickable "View product" line when the maker of the PDF has the links on.
            Link = q.PrintLinks && links is not null ? links.For(l.ProductId) : "",
            // Round 44 (PI-1): the product's picture, when it has one (none: nothing drawn, no space kept).
            Picture = pictures?.For(l.ProductId),
        }).ToList();

        var ordered = q.Lines.OrderBy(l => l.LineNo).ToList();
        // The quotation's own GST presentation and round off (fixed when it was saved), so reprints match its totals.
        var input = QuotationService.CalcInputOf(q, company.StateCode, usePercent: false);
        var interState = input.InterState;
        var calc = QuotationCalculator.Calculate(input);

        // As in Tally: one line per tax ledger (SGST, CGST or IGST), then the round off ("Less :" when negative).
        // A "Without GST" quotation has no tax lines and says so on the packing & forwarding line.
        var summary = new List<PdfSummaryRow>();
        // SD-1: the discount on the subtotal first ("Less : Discount (5%)"), then the value after it.
        if (calc.SubtotalDiscount != 0)
        {
            var label = q.SubtotalDiscountPercent is { } dp && dp > 0
                ? $"Discount ({dp.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture)}%)"
                : "Discount";
            summary.Add(new PdfSummaryRow(label, "", -calc.SubtotalDiscount, Less: true, ThenSubtotal: calc.Subtotal - calc.SubtotalDiscount));
        }
        if (calc.PackingForwarding != 0)
            summary.Add(new PdfSummaryRow(q.WithoutGst ? "Packing & Forwarding - Without GST" : "Packing & Forwarding", "", calc.PackingForwarding));
        foreach (var name in new[] { "SGST", "CGST", "IGST" })
        {
            var amount = calc.Taxes.Where(t => t.Name == name).Sum(t => t.Amount);
            if (amount != 0) summary.Add(new PdfSummaryRow(name, "", amount));
        }
        if (calc.RoundOff != 0) summary.Add(new PdfSummaryRow("Round Off", "", calc.RoundOff, Less: calc.RoundOff < 0));
        var hsn = q.DocType == DocumentType.ProformaInvoice && calc.Taxes.Count > 0 ? HsnSummary(ordered, calc, interState) : [];

        return new QuotationDocument
        {
            Title = Heading(q.DocType, settings),
            Kind = q.DocType,
            Printed = printed,
            DeliveryNote = q.DeliveryNote,
            DispatchDocNo = q.DispatchDocNo,
            DeliveryNoteDate = q.DeliveryNoteDate,
            HsnSummary = hsn,
            InterState = interState,
            TaxAmountInWords = hsn.Count == 0 ? "" : IndianFormat.AmountInWords(hsn.Sum(h => h.TotalTax), settings.CurrencyWordsPrefix),
            Company = company,
            Logo = LoadLogo(company.LogoPath),
            Number = q.Number ?? provisionalNumber ?? "(not numbered)",
            Date = q.Date,
            BuyersReference = q.BuyersReference,
            BuyersReferenceDate = q.BuyersReferenceDate,
            DispatchedThrough = q.DispatchedThrough,
            Destination = q.Destination,
            PaymentTerms = q.PaymentTerms,
            OtherReferences = q.OtherReferences,
            TermsOfDelivery = q.TermsOfDelivery,
            Buyer = ToParty(q.Buyer, settings.PartyPrint, master),
            Consignee = ShowsConsignee(q, settings.PartyPrint)
                ? q.ConsigneeSameAsBuyer ? ToParty(q.Buyer, settings.PartyPrint, master) : ToParty(q.Consignee, settings.PartyPrint, null)
                : null,
            BuyerCaption = settings.PartyPrint.EffectiveConsignee == ConsigneePrint.CombinedWhenSame && SameParty(q) ? "Buyer/Consignee" : "Buyer (Bill to)",
            ShrinkToFitOnePage = true, // Round 39: always (the Settings switch is gone)
            ShowPartNumber = q.DocType == DocumentType.ProformaInvoice ? settings.PartNumberOnProforma : settings.PartNumberOnQuotations,
            TaxLines = calc.Taxes.Select(t => new PdfTaxLine(t.Name, t.RatePercent, t.Amount)).ToList(),
            ModernTitle = string.IsNullOrWhiteSpace(settings.ModernHeading) ? "Quotation/Proforma" : settings.ModernHeading.Trim(),
            Lines = lines,
            Subtotal = calc.Subtotal,
            SummaryRows = summary,
            GrandTotal = calc.GrandTotal,
            TotalQuantity = calc.TotalQuantity,
            TotalQuantityUnit = calc.TotalQuantityUnit,
            AmountInWords = QuotationService.WordsOf(q, calc.GrandTotal, settings.CurrencyWordsPrefix),
            CurrencySymbol = q.Currency == Currencies.Usd ? "$" : "₹",
            Remarks = q.Currency == Currencies.Usd && q.ExchangeRate is { } usd && UsdPdfNotes.Text(settings.UsdPdfNote, usd) is { Length: > 0 } note
                ? note + (q.Remarks.Trim().Length > 0 ? "\n" + q.Remarks : "")
                : q.Remarks,
            TermsAndConditions = SplitLines(q.TermsAndConditions),
            PreparedBy = q.PreparedBy,
            VerifiedBy = q.VerifiedBy,
            Watermark = watermark,
        };
    }

    /// <summary>
    /// HSN/SAC-wise taxable value and tax, P&amp;F apportioned like the calculator does; the totals per GST rate are made
    /// to equal the calculator's tax lines exactly (the paise difference, if any, goes to the largest row of that rate).
    /// </summary>
    internal static List<PdfHsnRow> HsnSummary(List<QuotationLine> lines, CalcResult calc, bool interState)
    {
        var amounts = lines.Select(l => QuotationCalculator.LineAmount(l.Quantity, l.Rate, l.DiscountPercent)).ToList();
        var groups = lines.Select((l, i) => (Hsn: l.Hsn.Length > 0 ? l.Hsn : "—", Rate: l.GstRate ?? 0, Amount: amounts[i]))
            .GroupBy(x => (x.Hsn, x.Rate))
            .Select(g => (g.Key.Hsn, g.Key.Rate, Value: g.Sum(x => x.Amount)))
            .ToList();
        var rows = new List<PdfHsnRow>();
        foreach (var byRate in groups.GroupBy(g => g.Rate))
        {
            var taxLines = calc.Taxes.Where(t => t.RatePercent == (interState ? byRate.Key : byRate.Key / 2)).ToList();
            var rateTaxable = taxLines.Count > 0 ? taxLines[0].TaxableValue : byRate.Sum(g => g.Value);
            var rateValue = byRate.Sum(g => g.Value);
            var items = byRate.ToList();
            var start = rows.Count;
            var allocated = 0m;
            for (var i = 0; i < items.Count; i++)
            {
                var taxable = i == items.Count - 1 ? rateTaxable - allocated
                    : rateValue == 0 ? items[i].Value : QuotationCalculator.Round2(rateTaxable * items[i].Value / rateValue);
                allocated += taxable;
                var half = byRate.Key / 2;
                rows.Add(interState
                    ? new PdfHsnRow(items[i].Hsn, taxable, 0, 0, 0, 0, byRate.Key, QuotationCalculator.Round2(taxable * byRate.Key / 100))
                    : new PdfHsnRow(items[i].Hsn, taxable, half, QuotationCalculator.Round2(taxable * half / 100), half,
                        QuotationCalculator.Round2(taxable * half / 100), 0, 0));
            }
            if (byRate.Key <= 0 || rows.Count == start) continue;
            // Make the rows of this rate add up to the calculator's tax lines.
            var largest = rows.Skip(start).Select((r, i) => (r, i: i + start)).MaxBy(x => x.r.TaxableValue).i;
            var central = taxLines.Where(t => t.Name == "CGST").Sum(t => t.Amount) - rows.Skip(start).Sum(r => r.CentralAmount);
            var state = taxLines.Where(t => t.Name == "SGST").Sum(t => t.Amount) - rows.Skip(start).Sum(r => r.StateAmount);
            var integrated = taxLines.Where(t => t.Name == "IGST").Sum(t => t.Amount) - rows.Skip(start).Sum(r => r.IntegratedAmount);
            rows[largest] = rows[largest] with
            {
                CentralAmount = rows[largest].CentralAmount + central,
                StateAmount = rows[largest].StateAmount + state,
                IntegratedAmount = rows[largest].IntegratedAmount + integrated,
            };
        }
        return rows.Where(r => r.TaxableValue != 0 || r.TotalTax != 0).ToList();
    }

    /// <summary>A "PIN: 562111" line, as the app adds below the address when a customer is picked.</summary>
    private static readonly Regex PinLine = new(@"^PIN(\s*CODE)?\s*[:\-]?\s*(?<pin>\d{6})$", RegexOptions.IgnoreCase);

    /// <summary>The party block as set in Settings → Party Details (Tally's "Party Details" print options).</summary>
    internal static PdfParty ToParty(PartySnapshot p, PartyPrintSettings o, PartyMaster? master)
    {
        var fromMaster = o.NameAndAddressFromMaster && master is not null;
        var name = fromMaster && master!.Name.Length > 0 ? master.Name : p.Name;
        var address = fromMaster && (master!.AddressLines.Count > 0 || master.Pincode.Length > 0)
            ? master.AddressLines.ToList()
            : SplitLines(p.Address);
        var pins = new List<string>();
        if (fromMaster && master!.Pincode.Length > 0) pins.Add(master.Pincode);
        for (var i = address.Count - 1; i >= 0; i--)
        {
            if (PinLine.Match(address[i]) is not { Success: true } m) continue;
            pins.Add(m.Groups["pin"].Value);
            address.RemoveAt(i);
        }
        // An address taken unchanged from the Tally ledger (e.g. a quotation made by the AI) gets the ledger's PIN.
        if (pins.Count == 0 && master is { Pincode.Length: > 0 }
            && address.SequenceEqual(master.AddressLines, StringComparer.OrdinalIgnoreCase)) pins.Add(master.Pincode);
        var pin = pins.FirstOrDefault() ?? "";
        var last = address.Count - 1;
        if (o.ShowPinCode)
        {
            if (pin.Length > 0 && !address.Any(a => a.Contains(pin, StringComparison.Ordinal)))
            {
                if (last < 0) address.Add(pin);
                else address[last] += $" - {pin}";
            }
        }
        else if ((pin.Length > 0 ? pin : master?.Pincode ?? "") is { Length: > 0 } known && last >= 0
                 && address[last].EndsWith(known, StringComparison.Ordinal))
        {
            // Also drop a PIN typed at the end of the address ("Bangalore - 562111").
            address[last] = address[last][..^known.Length].TrimEnd(' ', '-', ',');
            address.RemoveAll(a => a.Length == 0);
        }
        if (o.AddressInContinuousLine && address.Count > 1) address = [string.Join(", ", address.Select(a => a.TrimEnd(',', ' ')))];

        var alias = master?.Alias ?? "";
        if (alias.Length > 0 && !alias.Equals(name, StringComparison.OrdinalIgnoreCase))
        {
            name = o.DisplayName switch
            {
                PartyDisplayName.AliasOnly => alias,
                PartyDisplayName.NameAndAlias => $"{name} ({alias})",
                PartyDisplayName.AliasAndName => $"{alias} ({name})",
                _ => name,
            };
        }
        var contact = o.ShowContactDetails;
        return new PdfParty(name, address,
            o.ShowGstin ? p.Gstin : "",
            o.ShowStateNameAndCode ? p.StateName : "",
            o.ShowStateNameAndCode ? p.StateCode : "",
            contact && o.ShowContactPerson ? p.ContactPerson : "",
            contact ? p.Phone : "",
            o.ShowEmail ? p.Email : "",
            o.ShowPan ? master?.Pan ?? "" : "",
            o.AddressHalfWidth);
    }

    /// <summary>The goods go to the buyer: "Same as buyer", or a consignee with the buyer's name and address.</summary>
    internal static bool SameParty(QuotationHeader q) =>
        q.ConsigneeSameAsBuyer
        || (Normalise(q.Consignee.Name) == Normalise(q.Buyer.Name) && Normalise(q.Consignee.Address) == Normalise(q.Buyer.Address));

    private static string Normalise(string? s) =>
        string.Join(' ', (s ?? "").Split((char[])[' ', '\n', '\r', ','], StringSplitOptions.RemoveEmptyEntries)).ToUpperInvariant();

    internal static bool ShowsConsignee(QuotationHeader q, PartyPrintSettings o) => o.EffectiveConsignee switch
    {
        ConsigneePrint.No => false,
        ConsigneePrint.Yes => true,
        _ => !SameParty(q),
    };

    /// <summary>The heading set in Settings → Quotation (the standard one when left empty).</summary>
    internal static string Heading(DocumentType type, QuotationSettings settings) => type == DocumentType.ProformaInvoice
        ? (string.IsNullOrWhiteSpace(settings.ProformaHeading) ? QuotationSettings.DefaultProformaHeading : settings.ProformaHeading.Trim())
        : (string.IsNullOrWhiteSpace(settings.QuotationHeading) ? QuotationSettings.DefaultQuotationHeading : settings.QuotationHeading.Trim());

    /// <summary>Round 35: a line's delivery time ("Ex-stock", "2–3 weeks") is printed as the last small line under the item.</summary>
    private static List<string> WithDelivery(List<string> description, string? dueOn)
    {
        if (!string.IsNullOrWhiteSpace(dueOn)) description.Add("Delivery: " + dueOn.Trim());
        return description;
    }

    private static List<string> SplitLines(string? s) =>
        string.IsNullOrWhiteSpace(s) ? [] : s.Replace("\r", "").Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0).ToList();

    private byte[]? LoadLogo(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return null;
        try
        {
            return File.Exists(path) ? File.ReadAllBytes(path) : null;
        }
        catch (Exception ex)
        {
            log.LogWarning("Logo {Path} could not be read: {Message}", path, ex.Message);
            return null;
        }
    }
}
