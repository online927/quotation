using Quotation.Contracts;
using Quotation.Core.Calculation;
using Quotation.Core.Domain;

namespace Quotation.Server.Tests;

/// <summary>Round 47: a discount on the subtotal (SD-1): saved, worked out before GST, printed on the Tally and Zoho PDFs.</summary>
public class Round47Tests : QuotationTestBase
{
    [Fact]
    public async Task A_percent_discount_on_the_subtotal_comes_off_before_gst_and_prints()
    {
        var request = await BevelRequest(2);
        request.SubtotalDiscountPercent = 5;
        var q = await Api.CreateQuotationAsync(request);
        var discount = QuotationCalculator.Round2(q.Subtotal * 5 / 100m);
        Assert.True(discount > 0);
        Assert.Equal(5m, q.SubtotalDiscountPercent);
        Assert.Equal(discount, q.SubtotalDiscount);
        foreach (var t in q.Taxes) Assert.Equal(q.Subtotal - discount, t.TaxableValue);
        Assert.Equal(q.Subtotal - discount + q.TaxTotal + q.RoundOff, q.GrandTotal);

        var tally = GstAndEditingRulesTests.PdfText(await Api.PreviewPdfAsync(q.Id));
        Assert.Contains("Discount (5%)", tally);
        Assert.Contains("(-)" + IndianFormat.Amount(discount), tally);
        Assert.Contains(IndianFormat.Amount(q.Subtotal - discount), tally);

        request.PdfLayout = PdfLayouts.Zoho;
        request.Revision = q.Revision;
        var zoho = await Api.UpdateQuotationAsync(q.Id, request);
        var text = GstAndEditingRulesTests.PdfText(await Api.PreviewPdfAsync(zoho.Id));
        Assert.Contains("Discount (5%)", text);
        Assert.Contains("(-)" + IndianFormat.Amount(discount), text);

        // Duplicate carries it
        var copy = await Api.DuplicateQuotationAsync(q.Id);
        Assert.Equal(5m, copy.SubtotalDiscountPercent);
    }

    [Fact]
    public async Task An_amount_discount_prints_as_Discount_and_none_prints_nothing()
    {
        var request = await BevelRequest(2);
        request.SubtotalDiscount = 500;
        var q = await Api.CreateQuotationAsync(request);
        Assert.Null(q.SubtotalDiscountPercent);
        Assert.Equal(500m, q.SubtotalDiscount);
        Assert.Equal(q.Subtotal - 500 + q.TaxTotal + q.RoundOff, q.GrandTotal);
        var text = GstAndEditingRulesTests.PdfText(await Api.PreviewPdfAsync(q.Id));
        Assert.Contains("Discount", text);
        Assert.Contains("(-)500.00", text);

        var plain = await Api.CreateQuotationAsync(await BevelRequest(2));
        Assert.Equal(0m, plain.SubtotalDiscount);
        Assert.DoesNotContain("Discount", GstAndEditingRulesTests.PdfText(await Api.PreviewPdfAsync(plain.Id)));
    }

    [Fact]
    public void The_calculator_shares_the_discount_over_the_gst_rates()
    {
        var r = QuotationCalculator.Calculate(new CalcInput(
            [new CalcLine(1, 1000, 0, 18), new CalcLine(1, 1000, 0, 12)],
            TaxPresentation: TaxPresentation.ComputeTax, SubtotalDiscountPercent: 10));
        Assert.Equal(200m, r.SubtotalDiscount);
        Assert.Equal(1800m, r.TaxableValue);
        Assert.Equal(1800m, r.Taxes.Where(t => t.Name == "CGST").Sum(t => t.TaxableValue));
        Assert.Equal(1800m + 900m * 0.18m + 900m * 0.12m, r.GrandTotal);
        var capped = QuotationCalculator.Calculate(new CalcInput([new CalcLine(1, 100, 0, 18)], SubtotalDiscountAmount: 500));
        Assert.Equal(100m, capped.SubtotalDiscount);
    }
}
