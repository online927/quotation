using Quotation.Contracts;

namespace Quotation.Server.Tests;

/// <summary>
/// Round 55: a PDF for the printer leaves out the items' catalogues (PO-1); a search for a quotation number shows the
/// matching quotation first (SN-1).
/// </summary>
public class Round55Tests : QuotationTestBase
{
    private static int Pages(byte[] pdf)
    {
        using var doc = UglyToad.PdfPig.PdfDocument.Open(pdf);
        return doc.NumberOfPages;
    }

    [Fact]
    public async Task A_pdf_for_the_printer_has_no_catalogues_but_copy_and_save_keep_them()
    {
        var request = await BevelRequest();
        var productId = request.Lines[0].ProductId!.Value;
        var draft = await Api.CreateQuotationAsync(request);
        await Api.UploadDatasheetAsync(productId, "sheet.pdf", await Api.PreviewPdfAsync(draft.Id));
        Assert.Equal(2, Pages(await Api.PreviewPdfAsync(draft.Id)));
        Assert.Equal(1, Pages(await Api.PreviewPdfAsync(draft.Id, forPrinter: true)));

        var q = await Api.CreateQuotationAsync(request);
        await Api.ApproveQuotationAsync(q.Id);
        Assert.Equal(2, Pages(await Api.QuotationPdfAsync(q.Id)));
        Assert.Equal(1, Pages(await Api.QuotationPdfAsync(q.Id, forPrinter: true)));
        Assert.Equal(2, Pages(await Api.QuotationPdfAsync(q.Id))); // the next copy / WhatsApp still has them
    }

    [Fact]
    public async Task A_search_for_a_number_shows_that_quotation_first_then_numbers_that_contain_it()
    {
        var request = await BevelRequest();
        var numbers = new List<string>();
        for (var i = 0; i < 12; i++)
        {
            var q = await Api.CreateQuotationAsync(request);
            numbers.Add((await Api.ApproveQuotationAsync(q.Id)).Number!);
        }
        var first = numbers[0]; // e.g. TSQ2627-1: the oldest, so newest-first would put -12, -11, -10 before it
        var list = await Api.QuotationsAsync(first);
        Assert.Equal(first, list[0].Number);
        Assert.Contains(list.Skip(1), r => r.Number == numbers[9]); // -10 contains -1, after it
        // case and dashes are forgiven for the exact match
        Assert.Equal(first, (await Api.QuotationsAsync(first.ToLowerInvariant()))[0].Number);
        Assert.Equal(first, (await Api.QuotationsAsync(first.Replace("-", "").ToLowerInvariant()))[0].Number); // no dash
        // Ctrl+F: the same order
        Assert.Equal(first, (await Api.FindAsync(first)).Documents[0].Number);
        // a word search keeps newest first
        var words = await Api.QuotationsAsync("bevel");
        Assert.Equal(numbers[^1], words[0].Number);
    }
}
