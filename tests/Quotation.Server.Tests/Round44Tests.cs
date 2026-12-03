using Quotation.ApiClient;
using Quotation.Contracts;
using Quotation.Core.Domain;

namespace Quotation.Server.Tests;

/// <summary>Round 44: team list for all, own seal only, duplicate's "prepared by", view-only users, Invoices page,
/// follow-ups, Excel export, Ctrl+K, health, product pictures, Mac update file.</summary>
public class Round44Tests : QuotationTestBase
{
    private async Task<(QuotationApiClient Api, UserDto User)> UserAsync(string name, UserRole role = UserRole.User)
    {
        var user = (await Api.UsersAsync()).FirstOrDefault(u => u.Username == name)
                   ?? await Api.CreateUserAsync(new CreateUserRequest(name, name.ToUpperInvariant(), name + "-pass", role));
        var api = Server.CreateApi();
        await api.LoginAsync(name, name + "-pass");
        return (api, user);
    }

    [Fact]
    public async Task Users_see_the_whole_most_quoted_list()
    {
        var (ravi, _) = await UserAsync("ravi");
        var (sana, _) = await UserAsync("sana");
        foreach (var api in new[] { ravi, sana })
        {
            Api = api;
            var q = await api.CreateQuotationAsync(await BevelRequest());
            await api.ApproveQuotationAsync(q.Id);
        }
        var stats = await ravi.DashboardStatsAsync("month");
        Assert.Equal(2, stats.Team.Count); // not only ravi's own row
        Assert.Single(stats.Team, t => t.Me);
    }

    [Fact]
    public async Task A_seal_goes_only_on_your_own_quotation_and_a_copy_is_prepared_by_who_made_it()
    {
        var (ravi, raviUser) = await UserAsync("ravi");
        var (sana, sanaUser) = await UserAsync("sana");
        await Api.UploadUserSealAsync(sanaUser.Id, Convert.FromBase64String(UsersDnuSealTests.Png));
        await Api.SetUserSealPinAsync(sanaUser.Id, "1234");
        var admin = Api;
        Api = ravi;
        var request = await BevelRequest();
        request.PreparedBy = "RAVI";
        var q = await ravi.CreateQuotationAsync(request);
        await ravi.ApproveQuotationAsync(q.Id);

        // SL-3: sana cannot put her seal on ravi's quotation (even with "users change only their own" off)
        var refused = await Assert.ThrowsAsync<ApiException>(() => sana.SealedPdfAsync(q.Id, "1234"));
        Assert.Equal(System.Net.HttpStatusCode.Forbidden, refused.Status);
        Assert.Contains("only ravi can seal it", refused.Message);
        Assert.NotEmpty(await sana.QuotationPdfAsync(q.Id)); // a plain PDF is fine

        // DP-1: sana's copy is prepared by sana
        var copy = await sana.DuplicateQuotationAsync(q.Id);
        Assert.Equal("SANA", copy.PreparedBy);
        var own = await ravi.DuplicateQuotationAsync(q.Id);
        Assert.Equal("RAVI", own.PreparedBy);
        Api = admin;
        Assert.NotNull(raviUser);
    }

    [Fact]
    public async Task A_view_only_user_reads_and_shares_but_changes_nothing()
    {
        var (ravi, _) = await UserAsync("ravi");
        Api = ravi;
        var q = await ravi.CreateQuotationAsync(await BevelRequest());
        await ravi.ApproveQuotationAsync(q.Id);
        Api = await Server.LoginAsAdminAsync();
        var (viewer, user) = await UserAsync("viewer", UserRole.ViewOnly);
        Assert.Equal("View only", user.RoleName);
        Assert.False(viewer.CurrentUser!.MakesDocuments);

        Assert.NotEmpty(await viewer.QuotationsAsync());
        Assert.NotEmpty(await viewer.QuotationPdfAsync(q.Id));
        var refused = await Assert.ThrowsAsync<ApiException>(() => viewer.DuplicateQuotationAsync(q.Id));
        Assert.Equal(System.Net.HttpStatusCode.Forbidden, refused.Status);
        Assert.Equal(UserRoles.ViewOnlyRefusal, refused.Message);
        await Assert.ThrowsAsync<ApiException>(() => viewer.CreateQuotationAsync(new SaveQuotationRequest()));
        // their own look still changes
        var me = await viewer.SetMyPreferencesAsync(new MyPreferencesDto(Theme: AppTheme.All[1]));
        Assert.Equal(AppTheme.All[1], me.Theme);

        // "test" is kept for the preview on the sign-in screen
        var reserved = await Assert.ThrowsAsync<ApiException>(() => Api.CreateUserAsync(new CreateUserRequest("Test", "x", "test-pass", UserRole.User)));
        Assert.Contains("kept for the preview", reserved.Message);
    }

    [Fact]
    public async Task The_invoices_page_finds_invoices_by_po_and_is_off_at_first()
    {
        Quotation.Server.Endpoints.TallyInvoiceEndpoints.ClearCache();
        var off = await Assert.ThrowsAsync<ApiException>(() => Api.SearchInvoicesAsync("PO", 3));
        Assert.Equal(System.Net.HttpStatusCode.Forbidden, off.Status);
        var all = await Api.SettingsAsync();
        all.Quotation.InvoicesPage = true;
        await Api.SaveSettingsAsync(all);
        var v = Server.Tally.Data.AddVoucher("GST Sales", Today.AddDays(-5), "TS/2627/0042", "SONEPAR INDIA PRIVATE LIMITED",
            "187-901-10-UNIVERSAL BEVEL PROTRACTOR", 15000m, quantity: 2);
        v.OrderNo = "PO/4471-X";
        v.OrderDate = Today.AddDays(-9);
        v.OtherRef = "Mail of Rahul";
        Server.Tally.Data.AddVoucher("GST Sales", Today.AddDays(-150), "TS/2627/0001", "BHARAT PRECISION ENGINEERING", "-Rsk Spirit Level 200Mm", 9000m)
            .OrderNo = "PO/OLD-1";

        var found = Assert.Single(await Api.SearchInvoicesAsync("4471", 3));
        Assert.Equal("TS/2627/0042", found.Number);
        Assert.Equal("PO/4471-X", found.OrderNo);
        Assert.Equal(Today.AddDays(-9), found.OrderDate);
        Assert.Equal(30000m, found.Amount);
        Assert.NotNull(found.CustomerId);
        Assert.Empty(await Api.SearchInvoicesAsync("PO/OLD-1", 3));        // 5 months ago: not in 3 months
        Quotation.Server.Endpoints.TallyInvoiceEndpoints.ClearCache();
        Assert.Single(await Api.SearchInvoicesAsync("PO/OLD-1", 6));
        var pdf = await Api.InvoicePdfAsync("TS/2627/0042", Today.AddDays(-5), 3);
        Assert.StartsWith("%PDF", System.Text.Encoding.ASCII.GetString(pdf, 0, 4));

        // CI-1: the quotation's own invoice list by period
        all.Quotation.CopyFromTallyInvoice = true;
        await Api.SaveSettingsAsync(all);
        var sonepar = await Customer("SONEPAR INDIA PRIVATE LIMITED");
        Assert.Contains(await Api.TallyInvoicesAsync(sonepar.Id, 1), i => i.Number == "TS/2627/0042");
    }

    [Fact]
    public async Task Follow_ups_come_day_1_3_5_after_approval_and_can_be_logged()
    {
        var (ravi, _) = await UserAsync("ravi");
        Api = ravi;
        var q = await ravi.CreateQuotationAsync(await BevelRequest());
        await ravi.ApproveQuotationAsync(q.Id);
        var board = await ravi.FollowUpsAsync();
        var item = Assert.Single(board.Items);
        Assert.Equal([1, 3, 5], item.Steps.Select(s => s.Day));
        Assert.Equal("Upcoming", item.State);            // approved today: Day 1 is tomorrow
        Assert.Contains(q.Number ?? "", item.Message);

        await ravi.FollowUpActionAsync(q.Id, new FollowUpActionRequest("WhatsApp", 0));
        await ravi.FollowUpActionAsync(q.Id, new FollowUpActionRequest("Done", 1));
        await ravi.FollowUpActionAsync(q.Id, new FollowUpActionRequest("Note", -1, "Call after Diwali"));
        item = Assert.Single((await ravi.FollowUpsAsync()).Items);
        Assert.True(item.Steps[0].Done);
        Assert.True(item.Steps[1].Done);
        Assert.Equal(2, item.CurrentStep);
        Assert.Equal("Call after Diwali", item.LastNote);

        await ravi.FollowUpActionAsync(q.Id, new FollowUpActionRequest("Snooze", -1, null, Today.AddDays(4)));
        Assert.Equal("Snoozed", Assert.Single((await ravi.FollowUpsAsync()).Items).State);

        // Won from the page (outcome tracking is off): it leaves the list
        await ravi.FollowUpOutcomeAsync(q.Id, new SetOutcomeRequest(QuotationOutcome.Won));
        Assert.Empty((await ravi.FollowUpsAsync()).Items);
    }

    [Fact]
    public async Task Lists_export_to_excel_and_ctrl_k_finds_customers_and_quotations()
    {
        var bytes = await Api.ExportXlsxAsync(new ExportRequest("Quotation History", ["Number", "Total"], [["TSQ2627-1", "31200.00"], ["007", "x"]]));
        using var zip = new System.IO.Compression.ZipArchive(new MemoryStream(bytes));
        var sheet = new StreamReader(zip.GetEntry("xl/worksheets/sheet1.xml")!.Open()).ReadToEnd();
        Assert.Contains("<v>31200.00</v>", sheet);       // a number
        Assert.Contains(">007<", sheet);                  // a code stays text
        Assert.Contains("Quotation History", new StreamReader(zip.GetEntry("xl/workbook.xml")!.Open()).ReadToEnd());

        var (ravi, _) = await UserAsync("ravi");
        Api = ravi;
        var q = await ravi.CreateQuotationAsync(await BevelRequest());
        var found = await ravi.FindAsync("sonepar");
        Assert.Contains(found.Customers, c => c.Name.StartsWith("SONEPAR", StringComparison.Ordinal));
        Assert.Contains(found.Documents, d => d.Id == q.Id);
    }

    [Fact]
    public async Task Health_shows_every_part_and_the_apps_seen()
    {
        var h = await Api.HealthCheckAsync();
        Assert.Contains(h.Cards, c => c.Key == "backup");
        Assert.Contains(h.Cards, c => c.Key == "tally" && c.State != "Problem");
        Assert.Contains(h.Cards, c => c.Key == "server" && c.State == "OK");
        Assert.All(h.Cards, c => Assert.Contains(c.State, new[] { "OK", "Check", "Problem" }));
    }

    [Fact]
    public async Task A_product_picture_is_optional_and_shrunk()
    {
        var product = await Product("187-901-10-UNIVERSAL BEVEL PROTRACTOR");
        Assert.False(product.HasPicture);
        Assert.Null(await Api.ProductPictureAsync(product.Id));
        var plainPdf = await PdfOfBevelAsync();

        await Assert.ThrowsAsync<ApiException>(() => Api.UploadProductPictureAsync(product.Id, [1, 2, 3])); // not a picture
        await Api.UploadProductPictureAsync(product.Id, Convert.FromBase64String(UsersDnuSealTests.Png));
        Assert.True((await Product("187-901-10-UNIVERSAL BEVEL PROTRACTOR")).HasPicture);
        var jpeg = await Api.ProductPictureAsync(product.Id);
        Assert.NotNull(jpeg);
        Assert.Equal(0xFF, jpeg![0]);
        Assert.Equal(0xD8, jpeg[1]);
        var withPicture = await PdfOfBevelAsync();
        Assert.True(withPicture.Length > plainPdf.Length);

        await Api.RemoveProductPictureAsync(product.Id);
        Assert.False((await Product("187-901-10-UNIVERSAL BEVEL PROTRACTOR")).HasPicture);
    }

    private async Task<byte[]> PdfOfBevelAsync()
    {
        var (ravi, _) = await UserAsync("ravi");
        var admin = Api;
        Api = ravi;
        var q = await ravi.CreateQuotationAsync(await BevelRequest());
        await ravi.ApproveQuotationAsync(q.Id);
        Api = admin;
        return await ravi.QuotationPdfAsync(q.Id);
    }

    [Fact]
    public void Macs_get_their_own_zipped_app()
    {
        Assert.Equal("Quotations-mac-arm64.zip", Quotation.Server.Endpoints.DiagnosticsEndpoints.ClientFile("mac-arm64"));
        Assert.Equal("Quotations-mac-x64.zip", Quotation.Server.Endpoints.DiagnosticsEndpoints.ClientFile("mac-x64"));
        Assert.Equal("Quotation-Setup.exe", Quotation.Server.Endpoints.DiagnosticsEndpoints.ClientFile(null));
    }
}
