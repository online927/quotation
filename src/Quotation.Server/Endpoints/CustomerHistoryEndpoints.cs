using Microsoft.EntityFrameworkCore;
using Quotation.Contracts;
using Quotation.Core.Domain;
using Quotation.Data;
using Quotation.Server.Services;

namespace Quotation.Server.Endpoints;

/// <summary>
/// CC-1: the customer's history card behind the ⓘ after the customer's name — only this app's own quotations and
/// follow-ups (Tally is not read).
/// </summary>
public static class CustomerHistoryEndpoints
{
    public static void MapCustomerHistoryEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/customers/{id:int}/history", async (int id, QuotationDbContext db, FinancialYearService fy, SettingsService settings,
            CancellationToken ct) =>
        {
            var customer = await db.Customers.AsNoTracking().FirstOrDefaultAsync(c => c.Id == id, ct);
            if (customer is null) return Results.NotFound();
            return Results.Ok(await BuildAsync(db, customer, fy.Today(), settings.Quotation.FinancialYearStartMonth, ct));
        }).RequireAuthorization();
    }

    public static async Task<CustomerHistoryDto> BuildAsync(QuotationDbContext db, Data.Entities.Customer customer, DateOnly today, int fyStartMonth,
        CancellationToken ct)
    {
        var year = FinancialYear.For(today, fyStartMonth);
        var mine = db.Quotations.AsNoTracking().Where(q => q.CustomerId == customer.Id && q.DeletedUtc == null && q.Number != null);
        var sent = mine.Where(q => q.Status == QuotationStatus.Approved || q.Status == QuotationStatus.Generated);
        var thisYear = await sent.Where(q => q.DocType == DocumentType.Quotation && q.Date >= year.StartDate && q.Date <= year.EndDate)
            .Select(q => new { q.GrandTotal, q.Outcome, q.Currency, q.ExchangeRate }).ToListAsync(ct);
        static decimal Rupees(decimal total, string currency, decimal? rate) => currency == "USD" ? total * (rate ?? 0) : total;
        var won = thisYear.Where(q => q.Outcome == QuotationOutcome.Won).ToList();
        var lost = thisYear.Count(q => q.Outcome == QuotationOutcome.Lost);

        var recent = await mine.Where(q => q.Status != QuotationStatus.Draft && q.Status != QuotationStatus.PendingReview)
            .OrderByDescending(q => q.Date).ThenByDescending(q => q.Sequence).Take(5)
            .Select(q => new
            {
                q.Id, q.Number, q.Date, q.DocType, q.Status, q.Outcome, q.GrandTotal, q.Currency,
                Items = q.Lines.OrderBy(l => l.LineNo).Select(l => l.ItemName).Take(3).ToList(),
                LineCount = q.Lines.Count,
            })
            .ToListAsync(ct);
        var rows = recent.Select(q => new CustomerHistoryRowDto(q.Id, q.Number!, q.Date, q.DocType,
            q.Status == QuotationStatus.Cancelled ? "Cancelled" : q.DocType == DocumentType.ProformaInvoice ? "Proforma" : q.Outcome.ToString(),
            q.GrandTotal, q.Currency, string.Join(", ", q.Items) + (q.LineCount > 3 ? $" +{q.LineCount - 3}" : ""))).ToList();

        var often = await sent.Where(q => q.DocType == DocumentType.Quotation)
            .SelectMany(q => q.Lines).Where(l => l.ItemName != "")
            .GroupBy(l => l.ItemName).Select(g => new { Name = g.Key, Count = g.Count() })
            .OrderByDescending(g => g.Count).ThenBy(g => g.Name).Take(3).ToListAsync(ct);

        var ids = mine.Select(q => q.Id);
        var contact = await db.FollowUps.AsNoTracking().Where(f => ids.Contains(f.QuotationId) && (f.Kind == "WhatsApp" || f.Kind == "Call"
                || f.Kind == "Email" || f.Kind == "Reply" || f.Kind == "Done"))
            .OrderByDescending(f => f.AtUtc).Select(f => new { f.Kind, f.UserName, f.AtUtc }).FirstOrDefaultAsync(ct);

        return new CustomerHistoryDto(
            customer.Id, customer.MailingName.Length > 0 ? customer.MailingName : customer.Name, customer.StateName, customer.Gstin,
            City(customer), year.Label,
            thisYear.Count, thisYear.Sum(q => Rupees(q.GrandTotal, q.Currency, q.ExchangeRate)),
            won.Count, won.Sum(q => Rupees(q.GrandTotal, q.Currency, q.ExchangeRate)), lost,
            won.Count + lost == 0 ? null : (int)Math.Round(100m * won.Count / (won.Count + lost)),
            rows, often.Select(o => new CustomerOftenItemDto(o.Name, o.Count)).ToList(),
            contact?.AtUtc, contact?.Kind, contact?.UserName);
    }

    /// <summary>The town: the last address line that is not the PIN / state / country line.</summary>
    private static string City(Data.Entities.Customer c)
    {
        var lines = c.Address.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
        for (var i = lines.Count - 1; i >= 0; i--)
        {
            var line = lines[i].TrimEnd(',', '.', ' ');
            if (line.Length == 0 || line.Any(char.IsDigit) || line.Equals(c.StateName, StringComparison.OrdinalIgnoreCase)
                || line.Equals(c.Country, StringComparison.OrdinalIgnoreCase) || line.Equals("India", StringComparison.OrdinalIgnoreCase)) continue;
            return line.Length <= 40 ? line : "";
        }
        return "";
    }
}
