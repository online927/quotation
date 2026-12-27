using Quotation.Contracts;
using Quotation.Core.Domain;
using Quotation.Core.Formater;
using Quotation.Desktop.Services;
using Quotation.Mobile.ViewModels;

namespace Quotation.Mobile.Services;

/// <summary>What an enquiry (typed, pasted, spoken or from a photo) says, with the customer and items found in Tally.</summary>
public sealed record EnquiryResult(FormaterParse Parse, CustomerSummaryDto? Customer, IReadOnlyList<MessageLine> Lines, IReadOnlyList<string> Notes);

/// <summary>Reads an enquiry with the same rules as the PC's Formater (New from a message, and the New quotation page).</summary>
public sealed class EnquiryReader(PhoneSession session)
{
    private readonly Dictionary<(string Kind, string Typed), FormaterMatchDto> _remembered = [];
    private bool _rememberedLoaded;

    public async Task<EnquiryResult> ReadAsync(FormaterParse parse)
    {
        var api = session.Api;
        if (!_rememberedLoaded)
        {
            foreach (var m in await api.FormaterMatchesAsync()) _remembered[(m.Kind, m.Typed)] = m;
            _rememberedLoaded = true;
        }
        CustomerSummaryDto? customer = null;
        if (parse.BuyerName.Length > 0)
        {
            var hits = await api.SearchCustomersAsync(parse.BuyerName, 6);
            (customer, _, _) = FormaterMatching.Decide(parse.BuyerName, hits, h => h.Customer.Id, h => h.Match, h => h.Score, [],
                Remembered(FormaterMatchDto.Customer, parse.BuyerName), h => h.Customer);
        }
        var withoutGst = parse.GstMode == FormaterGst.None;
        var typedRate = parse.GstPercent is > 0 and var g ? g : 18m;
        var lines = new List<MessageLine>();
        var notes = new List<string>();
        foreach (var item in parse.Items)
        {
            var hits = (await api.SearchProductsAsync(item.Name, 6)).Where(h => !h.Product.Hidden).ToList();
            var (product, suggestion, _) = FormaterMatching.Decide(item.Name, hits, h => h.Product.Id, h => h.Match, h => h.Score, [],
                Remembered(FormaterMatchDto.Product, item.Name), h => h.Product);
            var rate = item.Rate > 0 ? item.Rate : product?.Rate ?? 0;
            lines.Add(new MessageLine(lines.Count + 1, item, product, rate, withoutGst ? 0 : product?.GstRate ?? typedRate));
            if (product is null)
                notes.Add($"Item {lines.Count} is not in Tally: printed as typed" + (suggestion is not null ? $" (Tally has \"{suggestion.Name}\")." : "."));
        }
        if (parse.BuyerName.Length > 0 && customer is null) notes.Add("The customer is not in Tally: printed as typed.");
        return new EnquiryResult(parse, customer, lines, notes);
    }

    private int? Remembered(string kind, string typed) =>
        _remembered.TryGetValue((kind, FormaterMatchDto.Normalize(typed)), out var m) ? m.TallyId : null;

    public static PartyDto Buyer(CustomerSummaryDto c) => new()
    {
        Name = c.MailingName.Length > 0 ? c.MailingName : c.Name, Address = c.Address, Gstin = c.Gstin, StateName = c.StateName,
        StateCode = c.StateCode, ContactPerson = c.ContactPerson, Phone = c.Phone, Email = c.Email,
    };

    public static PartyDto Buyer(FormaterParse p) => new()
    {
        Name = p.BuyerName, Address = string.Join(Environment.NewLine, p.Address), Gstin = p.Gstin,
        StateName = IndianStates(p.StateCode), StateCode = p.StateCode, Phone = p.Phone, Email = p.Email,
    };

    private static string IndianStates(string code) => Quotation.Core.Gst.IndianStates.NameForCode(code) ?? "";
}
