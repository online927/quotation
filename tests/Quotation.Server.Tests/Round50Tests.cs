using Quotation.ApiClient;
using Quotation.Contracts;
using Quotation.Core.Domain;

namespace Quotation.Server.Tests;

/// <summary>Round 50 (PV-1): "Prepared by" is the user who made the quotation, "Verified by" the last other user who saved it.</summary>
public class Round50Tests : QuotationTestBase
{
    private async Task<QuotationApiClient> UserAsync(string name, string display)
    {
        await Api.CreateUserAsync(new CreateUserRequest(name, display, name + "-pass", UserRole.User));
        var api = Server.CreateApi();
        await api.LoginAsync(name, name + "-pass");
        return api;
    }

    private static SaveQuotationRequest Revise(SaveQuotationRequest r, int revision)
    {
        r.Revision = revision;
        return r;
    }

    [Fact]
    public async Task Prepared_by_is_the_maker_and_verified_by_is_the_other_user_who_saved_it()
    {
        // fixed names in Settings are not used any more
        var all = await Api.SettingsAsync();
        all.Company.DefaultPreparedBy = "Office";
        all.Company.DefaultVerifiedBy = "Manager";
        all.Quotation.UsersChangeOnlyTheirOwn = false;
        await Api.SaveSettingsAsync(all);
        var ravi = await UserAsync("ravi", "Ravi Kumar");
        var sameer = await UserAsync("sameer", "Sameer A");

        var request = await BevelRequest();
        request.PreparedBy = "Somebody typed";
        request.VerifiedBy = "Someone else";
        var q = await ravi.CreateQuotationAsync(request);
        Assert.Equal("Ravi Kumar", q.PreparedBy);
        Assert.Equal("", q.VerifiedBy);

        // Sameer edits Ravi's quotation: Verified by = Sameer, Prepared by stays Ravi
        var edited = await sameer.UpdateQuotationAsync(q.Id, Revise(await BevelRequest(3), q.Revision));
        Assert.Equal("Ravi Kumar", edited.PreparedBy);
        Assert.Equal("Sameer A", edited.VerifiedBy);

        // Ravi edits it again: the last other user stays as Verified by
        var again = await ravi.UpdateQuotationAsync(q.Id, Revise(await BevelRequest(4), edited.Revision));
        Assert.Equal("Ravi Kumar", again.PreparedBy);
        Assert.Equal("Sameer A", again.VerifiedBy);

        // both layouts print both names
        await ravi.ApproveQuotationAsync(q.Id);
        var tally = GstAndEditingRulesTests.PdfText(await ravi.QuotationPdfAsync(q.Id));
        Assert.Contains("Ravi Kumar", tally);
        Assert.Contains("Sameer A", tally);
        await ravi.SetMyPreferencesAsync(new MyPreferencesDto(PdfLayout: PdfLayouts.Zoho));
        var zoho = GstAndEditingRulesTests.PdfText(await ravi.QuotationPdfAsync(q.Id));
        Assert.Contains("Prepared by Ravi Kumar", zoho);
        Assert.Contains("Verified by Sameer A", zoho);
        Assert.DoesNotContain("Office", zoho);
    }

    [Fact]
    public void Old_quotations_get_the_maker_and_the_last_other_saver()
    {
        var names = new Dictionary<string, string> { ["ravi"] = "Ravi Kumar", ["sameer"] = "Sameer A" };
        var q = new Quotation.Data.Entities.QuotationHeader { CreatedBy = "ravi", UpdatedBy = "sameer", PreparedBy = "Office", VerifiedBy = "Manager" };
        Assert.Equal(("Ravi Kumar", "Sameer A"), Services.QuotationService.NamesOf(q, names));
        q.UpdatedBy = "ravi";
        Assert.Equal(("Ravi Kumar", ""), Services.QuotationService.NamesOf(q, names));
        q.CreatedBy = "olduser"; // a user that no longer exists keeps the stored name
        Assert.Equal(("olduser", "Ravi Kumar"), Services.QuotationService.NamesOf(q, names));
    }
}
