using Avalonia.Data.Converters;
using Quotation.Contracts;

namespace Quotation.Desktop.Controls;

/// <summary>
/// CA-1 (Round 52): the grey line under a customer in the Customer box suggestions: "State  GSTIN  ·  1st address line"
/// ("·" and the address only when the customer has an address).
/// </summary>
public static class CustomerHitText
{
    public static readonly IValueConverter Line = new FuncValueConverter<object?, string>(value => value switch
    {
        CustomerSearchHitDto hit => Of(hit.Customer),
        CustomerSummaryDto c => Of(c),
        _ => "",
    });

    public static string Of(CustomerSummaryDto c)
    {
        var head = string.Join("  ", new[] { c.StateName, c.Gstin }.Select(t => (t ?? "").Trim()).Where(t => t.Length > 0));
        var address = FirstLine(c.Address);
        if (address.Length == 0) return head;
        return head.Length == 0 ? address : head + "  ·  " + address;
    }

    public static string FirstLine(string? address) =>
        (address ?? "").Replace("\r", "").Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).FirstOrDefault() ?? "";
}
