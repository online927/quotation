using Quotation.ApiClient;
using Quotation.Contracts;
using Quotation.Core.Domain;
using Quotation.Server.Services;

namespace Quotation.Server.Tests;

/// <summary>Round 45: the customer's history card (CC-1), the consignee's phone (CN-1), the Skyscraper theme (PT-5) and the
/// network checks (NW-1).</summary>
public class Round45Tests : QuotationTestBase
{
    private async Task<QuotationApiClient> UserAsync(string name)
    {
        if ((await Api.UsersAsync()).All(u => u.Username != name))
            await Api.CreateUserAsync(new CreateUserRequest(name, name.ToUpperInvariant(), name + "-pass", UserRole.User));
        var api = Server.CreateApi();
        await api.LoginAsync(name, name + "-pass");
        return api;
    }

    [Fact]
    public async Task The_history_card_counts_this_years_quotations_and_shows_the_last_five()
    {
        var ravi = await UserAsync("ravi");
        Api = ravi;
        var ids = new List<Guid>();
        for (var i = 0; i < 6; i++)
        {
            var q = await ravi.CreateQuotationAsync(await BevelRequest(i + 1));
            await ravi.ApproveQuotationAsync(q.Id);
            ids.Add(q.Id);
        }
        await ravi.FollowUpOutcomeAsync(ids[0], new SetOutcomeRequest(QuotationOutcome.Won));
        await ravi.FollowUpOutcomeAsync(ids[1], new SetOutcomeRequest(QuotationOutcome.Won));
        await ravi.FollowUpOutcomeAsync(ids[2], new SetOutcomeRequest(QuotationOutcome.Lost, "Price"));
        await ravi.FollowUpActionAsync(ids[5], new FollowUpActionRequest("WhatsApp", 0));
        var draft = await ravi.CreateQuotationAsync(await BevelRequest()); // a draft is not counted
        var customer = (await Customer("SONEPAR INDIA PRIVATE LIMITED")).Id;

        var h = await ravi.CustomerHistoryAsync(customer);
        Assert.Equal(6, h.Quotations);
        Assert.Equal(2, h.Won);
        Assert.Equal(1, h.Lost);
        Assert.Equal(67, h.WinRate);
        Assert.True(h.QuotedValue > h.WonValue && h.WonValue > 0);
        Assert.Equal(5, h.Recent.Count);
        Assert.DoesNotContain(h.Recent, r => r.Id == draft.Id);
        Assert.Contains("UNIVERSAL BEVEL PROTRACTOR", h.Recent[0].Items);
        Assert.Contains(h.Recent, r => r.Result == "Open");
        Assert.Equal("187-901-10-UNIVERSAL BEVEL PROTRACTOR", Assert.Single(h.Often).Name);
        Assert.Equal(6, h.Often[0].Count);
        Assert.Equal("WhatsApp", h.LastContactKind);
        Assert.Equal("ravi", h.LastContactBy);
        Assert.NotNull(h.LastContactUtc);

        // another customer with nothing yet: an empty card, not an error
        var other = (await ravi.SearchCustomersAsync("a", 20)).First(c => c.Customer.Id != customer).Customer.Id;
        var empty = await ravi.CustomerHistoryAsync(other);
        Assert.Equal(0, empty.Quotations);
        Assert.Null(empty.WinRate);
        Assert.Empty(empty.Recent);
        var missing = await Assert.ThrowsAsync<ApiException>(() => ravi.CustomerHistoryAsync(999999));
        Assert.Equal(System.Net.HttpStatusCode.NotFound, missing.Status);
    }

    [Fact]
    public async Task The_consignees_phone_is_saved_printed_copied_and_found()
    {
        var ravi = await UserAsync("ravi");
        Api = ravi;
        var request = await BevelRequest();
        request.ConsigneeSameAsBuyer = false;
        request.Consignee = new PartyDto { Name = "Site Store", Address = "Plot 4, SIPCOT\nHosur", StateName = "Tamil Nadu", Phone = "98400 12345" };
        var q = await ravi.CreateQuotationAsync(request);
        Assert.Equal("98400 12345", (await ravi.QuotationAsync(q.Id)).Consignee.Phone);
        await ravi.ApproveQuotationAsync(q.Id);
        Assert.Contains("98400 12345", GstAndEditingRulesTests.PdfText(await ravi.QuotationPdfAsync(q.Id)));
        Assert.Equal("98400 12345", (await ravi.DuplicateQuotationAsync(q.Id)).Consignee.Phone);
        Assert.Contains(await ravi.QuotationsAsync(q: "98400 12345"), x => x.Id == q.Id);
    }

    [Fact]
    public void Skyscraper_is_a_theme_people_can_choose()
    {
        Assert.Contains(AppTheme.Skyscraper, AppTheme.All);
        Assert.Equal(AppTheme.Skyscraper, AppTheme.Normalize("Skyscraper"));
        Assert.False(AppTheme.IsDarkTheme(AppTheme.Skyscraper));
    }

    [Fact]
    public void A_public_network_on_the_server_pc_is_found()
    {
        Assert.Equal(["Wi-Fi 2"], NetworkProfileWatcher.Parse("Office|Private\r\nWi-Fi 2|Public\r\n"));
        Assert.Empty(NetworkProfileWatcher.Parse("Office|DomainAuthenticated\r\nLAN|Private"));
        Assert.Empty(NetworkProfileWatcher.Parse(""));
    }

    [Fact]
    public async Task A_client_tells_apart_why_the_server_cannot_be_reached()
    {
        Assert.Equal(ReachCase.AnswersNow, ServerReachability.Decide(PortAnswer.Accepted, true, false));
        Assert.Equal(ReachCase.NotStarted, ServerReachability.Decide(PortAnswer.Refused, true, false));
        Assert.Equal(ReachCase.NewAddress, ServerReachability.Decide(PortAnswer.NoAnswer, false, true));
        Assert.Equal(ReachCase.Blocked, ServerReachability.Decide(PortAnswer.NoAnswer, true, false));
        Assert.Equal(ReachCase.NotFound, ServerReachability.Decide(PortAnswer.NoAnswer, false, false));

        // A real closed port on this machine: "refused" → the server is not started.
        var free = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0);
        free.Start();
        var port = ((System.Net.IPEndPoint)free.LocalEndpoint).Port;
        free.Stop();
        Assert.Equal(PortAnswer.Refused, await ServerReachability.PortAsync(System.Net.IPAddress.Loopback, port, TimeSpan.FromSeconds(2), default));
        var result = await ServerReachability.CheckAsync(new Uri($"http://127.0.0.1:{port}"));
        Assert.Equal(ReachCase.NotStarted, result.Case);
    }
}
