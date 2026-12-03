using Microsoft.EntityFrameworkCore;
using Quotation.Contracts;
using Quotation.Data;
using Quotation.Server.Auth;
using Quotation.Server.Services;
using Quotation.Tally;

namespace Quotation.Server.Endpoints;

/// <summary>
/// Round 36: "Copy from Tally invoice" (administrator switch, off at first). The chosen customer's sales invoices of the
/// last 12 months, read from Tally only when a user clicks the button: one request, one customer, through Tally's
/// voucher-type index. Tally is only read; nothing there is changed. Refused while Tally is busy, to keep it responsive.
/// </summary>
public static class TallyInvoiceEndpoints
{
    public const int Months = 12;

    public static void MapTallyInvoiceEndpoints(this WebApplication app)
    {
        app.MapGet("/api/customers/{id:int}/tally-invoices", async (int id, int? months, QuotationDbContext db, SettingsService settings,
            TallyGateway gateway, TimeProvider clock, ILoggerFactory logs, CancellationToken ct) =>
        {
            if (!settings.Quotation.CopyFromTallyInvoice)
                return Results.Json(new ApiError("Copy from Tally invoice is switched off. An administrator can switch it on in Settings → Features."), statusCode: 409);
            var customer = await db.Customers.AsNoTracking().FirstOrDefaultAsync(c => c.Id == id, ct);
            if (customer is null) return Results.NotFound(new ApiError("This customer is not in Tally now."));
            if (gateway.Load.IsBusy) return Results.Json(new ApiError("Tally is busy right now. Try again in a minute."), statusCode: 503);

            var today = DateOnly.FromDateTime(clock.GetLocalNow().DateTime);
            IReadOnlyList<TallyInvoice> invoices;
            try
            {
                var vouchers = new TallyVoucherService(gateway.CreateClient(TimeSpan.FromSeconds(45)));
                // CI-1: 1, 3, 6 or 12 months (the app's default is 3; older apps ask for none and get 12).
                invoices = await vouchers.GetPartyInvoicesAsync("Sales", customer.Name, today.AddMonths(-Period(months)), today, ct);
            }
            catch (Exception ex) when (ex is TallyException or HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested)
            {
                logs.CreateLogger("TallyInvoices").LogWarning("Reading Tally invoices failed: {Message}", ex.Message);
                return Results.Json(new ApiError("Tally could not be read just now: " + ex.Message), statusCode: 503);
            }

            var names = invoices.SelectMany(i => i.Lines).Select(l => l.ItemName).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            var products = (await db.Products.AsNoTracking().Where(p => !p.IsDeleted && names.Contains(p.Name)).ToListAsync(ct))
                .GroupBy(p => p.Name, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
            return Results.Ok(invoices.Take(50).Select(i => new TallyInvoiceDto(i.Number, i.Date, i.VoucherType, i.Total,
                i.Lines.Select(l => new TallyInvoiceLineDto(l.ItemName, l.Quantity, l.Unit, l.Rate,
                    products.TryGetValue(l.ItemName, out var p) ? CatalogEndpoints.ToSummary(p) : null)).ToList())).ToList());
        }).RequireAuthorization();

        MapInvoicesPage(app);
    }

    /// <summary>1, 3, 6 or 12 months (anything else: 12).</summary>
    public static int Period(int? months) => months is 1 or 3 or 6 or 12 ? months.Value : Months;

    // ---------------------------------------------------------------- Round 44 (TI-1): the Invoices page

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<int, (DateTime At, IReadOnlyList<TallyInvoice> List)> Cache = new();
    private static readonly SemaphoreSlim OneAtATime = new(1, 1);
    /// <summary>A search reuses what was read from Tally for the same period for 5 minutes, so Tally is read rarely.</summary>
    public static readonly TimeSpan CacheFor = TimeSpan.FromMinutes(5);

    public const string InvoicesOff = "The Invoices page is switched off. An administrator can switch it on in Settings → Features.";

    private static async Task<IReadOnlyList<TallyInvoice>> InvoicesAsync(int months, TallyGateway gateway, TimeProvider clock, CancellationToken ct)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        if (Cache.TryGetValue(months, out var hit) && now - hit.At < CacheFor) return hit.List;
        await OneAtATime.WaitAsync(ct);
        try
        {
            if (Cache.TryGetValue(months, out hit) && now - hit.At < CacheFor) return hit.List;
            if (gateway.Load.IsBusy) throw new TallyBusyException();
            var today = DateOnly.FromDateTime(clock.GetLocalNow().DateTime);
            var vouchers = new TallyVoucherService(gateway.CreateClient(TimeSpan.FromSeconds(90)));
            var list = await vouchers.GetInvoicesAsync("Sales", today.AddMonths(-months), today, ct);
            Cache[months] = (now, list);
            return list;
        }
        finally
        {
            OneAtATime.Release();
        }
    }

    /// <summary>Forgets what was read (tests).</summary>
    public static void ClearCache() => Cache.Clear();

    private sealed class TallyBusyException : Exception;

    /// <summary>Does the invoice match every word of the search (PO, references, invoice no., party, item, amount)?</summary>
    public static bool Matches(TallyInvoice i, string query)
    {
        var words = query.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (words.Length == 0) return true;
        var amount = i.Total.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture);
        var text = string.Join(" | ", [i.Number, i.Party, i.OrderNo, i.Reference, i.OtherRef, amount, .. i.Lines.Select(l => l.ItemName)]);
        static string Plain(string s) => new(s.Where(char.IsLetterOrDigit).Select(char.ToLowerInvariant).ToArray());
        var plain = Plain(text);
        return words.All(w => text.Contains(w, StringComparison.OrdinalIgnoreCase) || (Plain(w).Length > 0 && plain.Contains(Plain(w), StringComparison.Ordinal)));
    }

    private static void MapInvoicesPage(WebApplication app)
    {
        var g = app.MapGroup("/api/invoices").RequireAuthorization();

        // Search: read from Tally only here (never while typing), one period, cached 5 minutes. Newest first, 200 at most.
        g.MapGet("/", async (string? q, int? months, QuotationDbContext db, SettingsService settings, TallyGateway gateway,
            TimeProvider clock, ILoggerFactory logs, CancellationToken ct) =>
        {
            if (!settings.Quotation.InvoicesPage) return Results.Json(new ApiError(InvoicesOff), statusCode: 403);
            IReadOnlyList<TallyInvoice> all;
            try
            {
                all = await InvoicesAsync(months is 1 or 3 or 6 or 12 ? months.Value : 3, gateway, clock, ct);
            }
            catch (TallyBusyException)
            {
                return Results.Json(new ApiError("Tally is busy right now. Try again in a minute."), statusCode: 503);
            }
            catch (Exception ex) when (ex is TallyException or HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested)
            {
                logs.CreateLogger("TallyInvoices").LogWarning("Reading Tally invoices failed: {Message}", ex.Message);
                return Results.Json(new ApiError("Tally could not be read just now: " + ex.Message), statusCode: 503);
            }
            var found = all.Where(i => Matches(i, q ?? "")).Take(200).ToList();
            var orders = found.Select(i => i.OrderNo).Where(o => o.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            var quotations = orders.Count == 0 ? [] : await db.Quotations.AsNoTracking()
                .Where(x => x.DeletedUtc == null && x.Number != null && (orders.Contains(x.BuyersReference) || orders.Contains(x.OtherReferences)))
                .Select(x => new { x.Id, x.Number, x.BuyersReference, x.OtherReferences }).ToListAsync(ct);
            var names = found.SelectMany(i => i.Lines).Select(l => l.ItemName).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            var products = (await db.Products.AsNoTracking().Where(p => !p.IsDeleted && names.Contains(p.Name)).ToListAsync(ct))
                .GroupBy(p => p.Name, StringComparer.OrdinalIgnoreCase).ToDictionary(x => x.Key, x => x.First(), StringComparer.OrdinalIgnoreCase);
            var parties = found.Select(i => i.Party).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            var customers = (await db.Customers.AsNoTracking().Where(c => parties.Contains(c.Name)).Select(c => new { c.Id, c.Name }).ToListAsync(ct))
                .GroupBy(c => c.Name, StringComparer.OrdinalIgnoreCase).ToDictionary(x => x.Key, x => x.First().Id, StringComparer.OrdinalIgnoreCase);
            return Results.Ok(found.Select(i =>
            {
                var match = i.OrderNo.Length == 0 ? null : quotations.FirstOrDefault(x =>
                    string.Equals(x.BuyersReference, i.OrderNo, StringComparison.OrdinalIgnoreCase) || string.Equals(x.OtherReferences, i.OrderNo, StringComparison.OrdinalIgnoreCase));
                return new InvoiceFoundDto(i.Number, i.Date, i.Party, i.OrderNo, i.OrderDate, i.Reference, i.OtherRef, i.Total,
                    i.Lines.Select(l => new TallyInvoiceLineDto(l.ItemName, l.Quantity, l.Unit, l.Rate,
                        products.TryGetValue(l.ItemName, out var p) ? CatalogEndpoints.ToSummary(p) : null)).ToList(),
                    match?.Id, match?.Number, customers.TryGetValue(i.Party, out var cid) ? cid : null);
            }).ToList());
        });

        // A simple print of one invoice (from the data already read; Tally is not read again within 5 minutes).
        g.MapGet("/pdf", async (string number, DateOnly date, int? months, SettingsService settings, TallyGateway gateway,
            TimeProvider clock, CancellationToken ct) =>
        {
            if (!settings.Quotation.InvoicesPage) return Results.Json(new ApiError(InvoicesOff), statusCode: 403);
            IReadOnlyList<TallyInvoice> all;
            try
            {
                all = await InvoicesAsync(months is 1 or 3 or 6 or 12 ? months.Value : 3, gateway, clock, ct);
            }
            catch (Exception ex) when (ex is TallyBusyException or TallyException or HttpRequestException or TimeoutException
                                           || (ex is OperationCanceledException && !ct.IsCancellationRequested))
            {
                // BX-23: a Tally time-out gives the same friendly answer as "Tally busy"
                return Results.Json(new ApiError("Tally could not be read just now."), statusCode: 503);
            }
            var i = all.FirstOrDefault(x => x.Number == number && x.Date == date);
            if (i is null) return Results.NotFound(new ApiError("This invoice was not found. Search again."));
            var bytes = Quotation.Pdf.InvoicePdf.Render(settings.Company.CompanyName, i.Number, i.Date, i.Party, i.OrderNo, i.OrderDate,
                i.Reference, i.OtherRef, i.Lines.Select(l => new Quotation.Pdf.InvoicePdf.Line(l.ItemName, l.Quantity, l.Unit, l.Rate, l.Amount)).ToList());
            return Results.File(bytes, "application/pdf", "Invoice " + SafeFileName(i.Number) + ".pdf");
        });
    }

    /// <summary>BX-23 (Round 48): every character Windows refuses in a file name becomes "-" (not only "/").</summary>
    public static string SafeFileName(string text)
    {
        var bad = new HashSet<char>(['\\', '/', ':', '*', '?', '"', '<', '>', '|']);
        var chars = text.Select(c => bad.Contains(c) || char.IsControl(c) ? '-' : c).ToArray();
        return new string(chars).Trim().TrimEnd('.');
    }
}
