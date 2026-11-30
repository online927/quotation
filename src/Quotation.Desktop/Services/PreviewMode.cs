using System.Net;
using System.Text;
using System.Text.Json;
using Quotation.ApiClient;
using Quotation.Contracts;
using Quotation.Core.Domain;

namespace Quotation.Desktop.Services;

/// <summary>
/// Round 44 (PM-1): PREVIEW MODE. Typing "test" as the username on the sign-in screen opens the app with built-in SAMPLE
/// data only (made-up customers, items and quotations; company "Sample Company"); the server is never contacted. Every
/// change is refused here as a second guard behind the screens, which block clicks and typing.
/// </summary>
public static class PreviewMode
{
    public const string UserName = "test";
    public const string Refusal = "Preview mode: look around only — nothing can be changed.";
    public static bool IsPreviewName(string? username) => string.Equals(username?.Trim(), UserName, StringComparison.OrdinalIgnoreCase);

    /// <summary>An API client that answers from the sample data, without any network.</summary>
    public static QuotationApiClient CreateClient() =>
        new(new HttpClient(new Handler()) { BaseAddress = new Uri("http://preview.invalid/") }, "Preview");

    private sealed class Handler : HttpMessageHandler
    {
        private readonly PreviewData _data = new();

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            var path = request.RequestUri!.AbsolutePath.TrimStart('/').TrimEnd('/');
            var query = System.Web.HttpUtility.ParseQueryString(request.RequestUri.Query);
            object? body;
            if (request.Method == HttpMethod.Post && path == "api/auth/login") body = new LoginResponse("preview", DateTime.UtcNow.AddDays(1), _data.User);
            else if (request.Method == HttpMethod.Post && path is "api/auth/logout") body = true;
            else if (request.Method == HttpMethod.Post && path.EndsWith("/presence", StringComparison.Ordinal)) body = Array.Empty<string>();
            else if (request.Method != HttpMethod.Get) return Task.FromResult(Error(HttpStatusCode.Forbidden, Refusal));
            else body = _data.Get(path, query);
            if (body is null) return Task.FromResult(Error(HttpStatusCode.NotFound, "Not in the preview."));
            var json = JsonSerializer.Serialize(body, body.GetType(), QuotationApiClient.JsonOptions);
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(json, Encoding.UTF8, "application/json") });
        }

        private static HttpResponseMessage Error(HttpStatusCode code, string message) =>
            new(code)
            {
                Content = new StringContent(JsonSerializer.Serialize(new ApiError(message, null, ApiErrorCodes.Forbidden), QuotationApiClient.JsonOptions),
                    Encoding.UTF8, "application/json"),
            };
    }
}

/// <summary>Round 44 (PM-1): the made-up sample data of the preview (never real customers or prices).</summary>
public sealed class PreviewData
{
    public UserDto User { get; } = new UserDto(1, PreviewMode.UserName, "Preview", UserRole.Admin, true, false) { MakesDocuments = true };
    public List<CustomerSummaryDto> Customers { get; } = [];
    public List<ProductSummaryDto> Products { get; } = [];
    public List<QuotationDto> Quotations { get; } = [];
    private readonly AllSettingsDto _settings = new();

    private static readonly string[] CustomerNames =
    [
        "Alpha Engineering Works", "Bluestone Fabricators", "Crescent Tools & Dies", "Delta Precision Parts", "Evergreen Machining",
        "Falcon Auto Components", "Granite Industries", "Horizon Pumps", "Indigo Castings", "Jupiter Valves", "Kestrel Bearings",
        "Lotus Hydraulics", "Meridian Forgings", "Northstar Gears", "Orion Steel Works", "Pinnacle Moulds", "Quartz Instruments",
        "Riverside Motors", "Summit Fasteners", "Trident Machine Tools",
    ];
    private static readonly (string Name, string Brand, decimal Rate)[] ItemBase =
    [
        ("Digital Caliper 0-150mm", "Sample", 2450), ("Digital Caliper 0-300mm", "Sample", 5980), ("Outside Micrometer 0-25mm", "Sample", 3120),
        ("Outside Micrometer 25-50mm", "Sample", 3480), ("Bore Gauge 18-35mm", "Sample", 8900), ("Dial Indicator 0-10mm", "Sample", 2150),
        ("Height Gauge 0-300mm", "Sample", 14200), ("Universal Bevel Protractor", "Sample", 9600), ("Steel Rule 300mm", "Sample", 260),
        ("Feeler Gauge Set 0.05-1mm", "Sample", 540), ("Thread Pitch Gauge", "Sample", 690), ("Radius Gauge Set", "Sample", 820),
    ];

    public PreviewData()
    {
        _settings.Company.CompanyName = "Sample Company";
        _settings.Company.AddressLines = ["1 Sample Street", "Sample City"];
        _settings.Quotation.TrackOutcomes = true;
        _settings.Quotation.ProformaEnabled = true;
        _settings.Quotation.WhatsAppButton = true;
        var states = new[] { ("Karnataka", "29"), ("Maharashtra", "27"), ("Tamil Nadu", "33"), ("Gujarat", "24") };
        for (var i = 0; i < CustomerNames.Length; i++)
        {
            var (state, code) = states[i % states.Length];
            Customers.Add(new CustomerSummaryDto(i + 1, CustomerNames[i], CustomerNames[i], $"Plot {10 + i}, Industrial Area\n{state}", state, code,
                "", "Purchase Manager", "", ""));
        }
        var id = 1;
        foreach (var size in new[] { "", " (Pro)", " (Economy)", " (Kit)", " (Spare)" })
            foreach (var (name, brand, rate) in ItemBase)
            {
                Products.Add(new ProductSummaryDto(id, name + size, $"SP-{100 + id}", brand, "Measuring Tools", "NOS", "90173010", 18m,
                    Math.Round(rate * (size.Length == 0 ? 1 : size.Contains("Pro") ? 1.4m : size.Contains("Economy") ? 0.8m : 1.1m), 0), ""));
                id++;
            }
        var today = DateOnly.FromDateTime(DateTime.Today);
        for (var n = 1; n <= 14; n++)
        {
            var proforma = n > 12;
            var customer = Customers[(n * 3) % Customers.Count];
            var status = n switch { <= 8 => QuotationStatus.Approved, 9 or 10 => QuotationStatus.Draft, 11 => QuotationStatus.Cancelled, _ => QuotationStatus.Approved };
            var q = new QuotationDto
            {
                Id = new Guid($"00000000-0000-0000-0000-{n:000000000000}"),
                Number = status == QuotationStatus.Draft ? null : proforma ? $"SPI-{n}" : $"SQ-{100 + n}",
                DocType = proforma ? DocumentType.ProformaInvoice : DocumentType.Quotation,
                Date = today.AddDays(-(n - 1) * 2),
                Status = status,
                CustomerId = customer.Id,
                Buyer = new PartyDto { Name = customer.Name, Address = customer.Address, StateName = customer.StateName, StateCode = customer.StateCode, ContactPerson = customer.ContactPerson },
                ConsigneeSameAsBuyer = true,
                PaymentTerms = "30 days", TermsOfDelivery = "Ex-works", PreparedBy = "Preview",
                CreatedBy = PreviewMode.UserName, CreatedUtc = DateTime.UtcNow.AddDays(-(n - 1) * 2), HasPdf = status == QuotationStatus.Approved,
                EverApproved = status is QuotationStatus.Approved, Owner = PreviewMode.UserName,
                ApprovedBy = status == QuotationStatus.Approved ? PreviewMode.UserName : null,
                Outcome = n == 2 ? QuotationOutcome.Won : n == 5 ? QuotationOutcome.Lost : QuotationOutcome.Open,
                EditableUntil = today,
            };
            for (var l = 0; l < 1 + n % 4; l++)
            {
                var p = Products[(n * 5 + l * 7) % Products.Count];
                var qty = 1 + (n + l) % 5;
                q.Lines.Add(new QuotationLineDto
                {
                    LineNo = l + 1, ProductId = p.Id, ItemName = p.Name, PartNumber = p.PartNumber, Hsn = p.Hsn, GstRate = p.GstRate,
                    Quantity = qty, Unit = p.Unit, Rate = p.Rate ?? 0, Amount = qty * (p.Rate ?? 0),
                });
            }
            q.Subtotal = q.Lines.Sum(l => l.Amount);
            q.TaxTotal = Math.Round(q.Subtotal * 0.18m, 2);
            q.GrandTotal = q.Subtotal + q.TaxTotal;
            q.TotalQuantity = q.Lines.Sum(l => l.Quantity);
            Quotations.Add(q);
        }
    }

    private static QuotationSummaryDto Summary(QuotationDto q) => new(q.Id, q.Number, q.Date, q.Status, q.Source, q.Buyer.Name, q.Buyer.Gstin,
        q.Lines.FirstOrDefault()?.ItemName ?? "", q.Lines.Count, q.GrandTotal, q.CreatedBy, q.CreatedUtc, q.ApprovedBy, q.HasPdf, q.DocType,
        q.Outcome, q.FollowUpDate, q.Owner);

    private static SearchMatchDto Match => new(true, false, false, false, []);

    public object? Get(string path, System.Collections.Specialized.NameValueCollection query)
    {
        var q = (query["q"] ?? "").Trim();
        var today = DateOnly.FromDateTime(DateTime.Today);
        switch (path)
        {
            case "api/auth/me": return User;
            case "api/settings": return _settings;
            case "api/status": return Status();
            case "api/health": return new HealthDto("ok", "preview", DateTime.UtcNow);
            case "api/dashboard":
                return new DashboardDto(Quotations.Count(x => x.Date == today), Quotations.Count(x => x.Status == QuotationStatus.Draft), 0, 0, Status(), 1, true);
            case "api/dashboard/stats": return Stats(query["period"] ?? "month");
            case "api/quotations":
            {
                IEnumerable<QuotationDto> list = Quotations;
                if (Enum.TryParse<QuotationStatus>(query["status"], out var st)) list = list.Where(x => x.Status == st);
                if (Enum.TryParse<DocumentType>(query["type"], out var ty)) list = list.Where(x => x.DocType == ty);
                if (DateOnly.TryParse(query["from"], out var from)) list = list.Where(x => x.Date >= from);
                if (DateOnly.TryParse(query["to"], out var to)) list = list.Where(x => x.Date <= to);
                if (q.Length > 0) list = list.Where(x => (x.Number ?? "").Contains(q, StringComparison.OrdinalIgnoreCase) || x.Buyer.Name.Contains(q, StringComparison.OrdinalIgnoreCase));
                if (query["followUpDue"] == "true") list = list.Where(x => x.Status == QuotationStatus.Approved && x.Outcome == QuotationOutcome.Open).Take(1);
                return list.OrderByDescending(x => x.Date).Select(Summary).ToList();
            }
            case "api/quotations/next-number": return new NextNumberDto("2026-27", "SQ-115", 115, true);
            case "api/quotations/recent-items": return new RecentItemsDto([], []);
            case "api/customers/search":
                return Customers.Where(c => q.Length == 0 || c.Name.Contains(q, StringComparison.OrdinalIgnoreCase)).Take(50)
                    .Select(c => new CustomerSearchHitDto(c, 1, Match)).ToList();
            case "api/products/search":
                return Products.Where(p => q.Length == 0 || p.Name.Contains(q, StringComparison.OrdinalIgnoreCase)).Take(50)
                    .Select(p => new ProductSearchHitDto(p, 1, Match)).ToList();
            case "api/me/stars": return new StarsDto([], [], false);
            case "api/users": return new List<UserDto> { User, new(2, "sample.user", "Sample User", UserRole.User, true, false) };
            case "api/followups": return new FollowUpBoardDto(0, 0, 0, "", 0, 0, 1, Quotations[1].GrandTotal, 50, [], [1, 3, 5]);
            case "api/find":
                return new FindResultDto(Customers.Where(c => c.Name.Contains(q, StringComparison.OrdinalIgnoreCase)).Take(5).ToList(),
                    Quotations.Where(x => (x.Number ?? "").Contains(q, StringComparison.OrdinalIgnoreCase) || x.Buyer.Name.Contains(q, StringComparison.OrdinalIgnoreCase))
                        .Take(6).Select(Summary).ToList());
            case "api/diagnostics/check":
                return new HealthCheckDto([new("server", "Server", "OK", "Preview mode: sample data only.")], [], []);
            case "api/diagnostics/health": return new List<HealthWarningDto>();
            case "api/sync/state": return new SyncStateDto(false, null, null, null);
        }
        var parts = path.Split('/');
        if (parts is ["api", "quotations", var gid] && Guid.TryParse(gid, out var g)) return Quotations.FirstOrDefault(x => x.Id == g);
        if (parts is ["api", "quotations", _, "notes"]) return new List<QuotationNoteDto>();
        if (parts is ["api", "customers", var cid] && int.TryParse(cid, out var c)) return CustomerDetail(c);
        if (parts is ["api", "products", var pid] && int.TryParse(pid, out var pp)) return ProductDetail(pp);
        return null;
    }

    private static SystemStatusDto Status() =>
        new(true, "Sample Company", null, DateTime.UtcNow, DateTime.UtcNow, false, "2026-27", "Preview", 60, 20, false, null, false, false);

    private DashboardStatsDto Stats(string period)
    {
        var approved = Quotations.Where(x => x.Status == QuotationStatus.Approved && x.DocType == DocumentType.Quotation).ToList();
        var value = approved.Sum(x => x.GrandTotal);
        var today = DateOnly.FromDateTime(DateTime.Today);
        return new DashboardStatsDto(period, today.AddDays(-30), today, value, value * 0.8m, approved.Count, approved.Count - 2,
            approved.Count == 0 ? 0 : value / approved.Count, 0, [10, 20, 15, 30, 25, 40], [1, 2, 1, 3, 2, 4], [10, 10, 15, 10, 12, 10],
            approved.Count > 0 ? new DashboardBiggestDto(approved[0].Id, approved[0].Number!, approved[0].Buyer.Name, approved[0].GrandTotal) : null,
            approved.GroupBy(x => x.Buyer.Name).Select(g => new DashboardCustomerDto(g.Key, g.First().CustomerId, g.Sum(x => x.GrandTotal), g.Count())).Take(5).ToList(),
            approved.GroupBy(x => x.Buyer.Name).Select(g => new DashboardCustomerDto(g.Key, g.First().CustomerId, g.Sum(x => x.GrandTotal), g.Count())).Take(5).ToList(),
            approved.SelectMany(x => x.Lines).GroupBy(l => l.ItemName).Select(g => new DashboardItemDto(g.Key, g.Count(), g.Sum(l => l.Amount))).Take(5).ToList(),
            [new DashboardTeamDto(1, PreviewMode.UserName, "Preview", approved.Count, value, true)],
            new DashboardOutcomesDto(1, 1, approved.Count - 2, Quotations[1].GrandTotal, 1),
            Enumerable.Range(0, 119).Select(d => new DashboardDayDto(today.AddDays(-d), (d * 7) % 3)).ToList(), 3, "Tuesday", "11–12", "");
    }

    private CustomerDetailDto? CustomerDetail(int id) => Customers.FirstOrDefault(c => c.Id == id) is { } c
        ? new CustomerDetailDto(c.Id, c.Name, [], c.MailingName, "Sundry Debtors", c.Address.Split('\n'), c.StateName, c.StateCode, "", "India", "", false,
            "Regular", "", c.ContactPerson, "", "", "", [], false, DateTime.UtcNow)
        : null;

    private ProductDetailDto? ProductDetail(int id) => Products.FirstOrDefault(p => p.Id == id) is { } p
        ? new ProductDetailDto(p.Id, p.Name, [], p.PartNumber, p.Brand, "", "", p.StockGroup, p.Unit, "", p.Hsn, p.GstRate, "Item", p.Rate,
            DateOnly.FromDateTime(DateTime.Today), "Tally selling price", false, DateTime.UtcNow)
        : null;
}
