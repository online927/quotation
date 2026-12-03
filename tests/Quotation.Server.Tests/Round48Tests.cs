using Quotation.ApiClient;
using Quotation.Contracts;
using Quotation.Core.Domain;
using Quotation.Server.Endpoints;

namespace Quotation.Server.Tests;

/// <summary>
/// Round 48: renaming a user (BX-3, BX-12), search words (BX-8), an item deleted in Tally (BX-16), the history counts (QH-1),
/// the shared dictionary (SD-2) and the invoice file name (BX-23).
/// </summary>
public class Round48Tests : QuotationTestBase
{
    private async Task<(QuotationApiClient Api, UserDto User)> UserAsync(string name)
    {
        var user = await Api.CreateUserAsync(new CreateUserRequest(name, name.ToUpperInvariant(), name + "-pass", UserRole.User));
        var api = Server.CreateApi();
        await api.LoginAsync(name, name + "-pass");
        return (api, user);
    }

    [Fact]
    public async Task A_renamed_user_keeps_their_quotations_and_test_or_an_old_name_cannot_be_used()
    {
        var admin = Api;
        var (ravi, user) = await UserAsync("ravi");
        var q = await ravi.CreateQuotationAsync(await BevelRequest());
        Assert.Equal("ravi", (await admin.QuotationAsync(q.Id)).Owner);

        var refused = await Assert.ThrowsAsync<ApiException>(() => admin.UpdateUserAsync(user.Id, new UpdateUserRequest("test", "Test", UserRole.User, true)));
        Assert.Contains("preview", refused.Message);                                                            // BX-12

        await admin.UpdateUserAsync(user.Id, new UpdateUserRequest("ravik", "Ravi K", UserRole.User, true));      // BX-3
        var moved = await admin.QuotationAsync(q.Id);
        Assert.Equal("ravik", moved.Owner);
        Assert.Equal("ravik", moved.CreatedBy);
        var again = Server.CreateApi();
        await again.LoginAsync("ravik", "ravi-pass");
        Assert.Equal(q.Id, (await again.UpdateQuotationAsync(q.Id, Revise(await BevelRequest(3), moved.Revision))).Id); // still theirs

        // the old name of a deleted user with quotations is not given to someone new
        await admin.DeleteUserAsync(user.Id);
        var reuse = await Assert.ThrowsAsync<ApiException>(() => admin.CreateUserAsync(new CreateUserRequest("ravik", "New", "new-pass", UserRole.User)));
        Assert.Contains("deleted user", reuse.Message);
    }

    private static SaveQuotationRequest Revise(SaveQuotationRequest r, int revision)
    {
        r.Revision = revision;
        return r;
    }

    [Fact]
    public void Search_words_written_together_are_a_quantity_and_text()
    {
        var terms = QuotationEndpoints.SearchTerms("X500 qty 3 x-100 ×2");
        Assert.Equal(("X500", 500m, true), terms[0]);     // also searched as text (item codes)
        Assert.Equal(("qty 3", 3m, false), terms[1]);
        Assert.Equal(("x-100", (decimal?)null, false), terms[2]); // never a negative quantity
        Assert.Equal(("×2", 2m, true), terms[3]);
        Assert.Equal("Invoice TSC-1-2-3-x", "Invoice " + TallyInvoiceEndpoints.SafeFileName("TSC\\1:2/3*x"));      // BX-23
    }

    [Fact]
    public async Task An_item_deleted_in_Tally_does_not_block_approve()
    {
        var q = await Api.CreateQuotationAsync(await BevelRequest());
        var productId = q.Lines[0].ProductId!.Value;
        Server.Db(db => { db.Products.Single(p => p.Id == productId).IsDeleted = true; return db.SaveChanges(); });
        var approved = await Api.ApproveQuotationAsync(q.Id);
        Assert.True(approved.Status is QuotationStatus.Approved or QuotationStatus.Generated);
        Assert.Contains("no longer in Tally", approved.DataFreshnessWarning);
    }

    [Fact]
    public async Task History_counts_and_months_and_the_shared_dictionary()
    {
        for (var i = 0; i < 3; i++) await Api.CreateQuotationAsync(await BevelRequest(i + 1));
        var stats = await Api.QuotationStatsAsync();                                                                // QH-1
        Assert.NotNull(stats);
        Assert.Equal(3, stats!.Total);
        Assert.Contains(stats.Months, m => m.Year == Today.Year && m.Month == Today.Month && m.Count == 3);
        var page = await Api.QuotationsPageAsync(null, null, null, skip: 2, take: 300);
        Assert.Single(page);
        var month = new DateOnly(Today.Year, Today.Month, 1);
        Assert.Equal(3, (await Api.QuotationStatsAsync(from: month, to: month.AddMonths(1).AddDays(-1)))!.Total);
        Assert.Equal(0, (await Api.QuotationStatsAsync(from: month.AddMonths(-1), to: month.AddDays(-1)))!.Total);

        // SD-2: words from any user, shared; duplicates and non-words ignored; the administrator removes one
        var (ravi, _) = await UserAsync("ravi");
        Assert.Equal(2, await ravi.AddDictionaryWordsAsync(["Bevelled", "micrometre", "BEVELLED", "12mm", ""]));
        var words = (await Api.DictionaryAsync())!;
        Assert.Equal(["Bevelled", "micrometre"], words.Select(w => w.Word));
        Assert.Equal("ravi", words[0].AddedBy);
        await Assert.ThrowsAsync<ApiException>(() => ravi.RemoveDictionaryWordAsync("Bevelled"));
        await Api.RemoveDictionaryWordAsync("bevelled");
        Assert.Equal(["micrometre"], (await Api.DictionaryAsync())!.Select(w => w.Word));
    }
}
