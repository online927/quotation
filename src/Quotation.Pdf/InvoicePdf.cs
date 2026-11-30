using System.Globalization;
using PdfSharp.Drawing;
using PdfSharp.Pdf;

namespace Quotation.Pdf;

/// <summary>
/// Round 44 (TI-1): a simple one-page print of a Tally sales invoice from the data read from Tally (not Tally's own print):
/// company, invoice no. and date, party, buyer's order and references, the items and the total.
/// </summary>
public static class InvoicePdf
{
    public sealed record Line(string Item, decimal Quantity, string Unit, decimal Rate, decimal Amount);

    public static byte[] Render(string company, string number, DateOnly date, string party, string orderNo, DateOnly? orderDate,
        string reference, string otherRef, IReadOnlyList<Line> lines)
    {
        PdfFonts.EnsureInstalled();
        using var pdf = new PdfDocument();
        pdf.Info.Title = "Invoice " + number;
        pdf.Info.Creator = "Quotations";
        var page = pdf.AddPage();
        page.Width = XUnit.FromPoint(QuotationPdfRenderer.A4Width);
        page.Height = XUnit.FromPoint(QuotationPdfRenderer.A4Height);
        var g = XGraphics.FromPdfPage(page);
        XFont F(double s, bool b = false) => new(PdfFonts.Ubuntu, s, b ? XFontStyleEx.Bold : XFontStyleEx.Regular);
        var ink = XBrushes.Black;
        var grey = new XSolidBrush(XColor.FromArgb(0x66, 0x66, 0x66));
        var line = new XPen(XColor.FromArgb(0xDD, 0xDD, 0xDD), 0.7);
        const double left = 48, right = QuotationPdfRenderer.A4Width - 48;
        var y = 56.0;
        g.DrawString(company, F(15, true), ink, left, y);
        g.DrawString("SALES INVOICE (from Tally)", F(10, true), grey, new XRect(left, y - 12, right - left, 14), XStringFormats.TopRight);
        y += 28;
        void Pair(string label, string value, double x)
        {
            if (value.Length == 0) return;
            g.DrawString(label, F(8), grey, x, y);
            g.DrawString(value, F(10, true), ink, x, y + 13);
        }
        Pair("Invoice No.", number, left);
        Pair("Date", date.ToString("dd-MMM-yyyy", CultureInfo.InvariantCulture), left + 170);
        Pair("Buyer's Order No.", orderNo, left + 300);
        y += 34;
        Pair("Party", party, left);
        Pair("Order date", orderDate?.ToString("dd-MMM-yyyy", CultureInfo.InvariantCulture) ?? "", left + 300);
        y += 34;
        Pair("Reference", reference, left);
        Pair("Other references", otherRef, left + 300);
        y += 40;
        g.DrawLine(line, left, y, right, y);
        y += 14;
        double qtyR = 360, rateR = 440, amtR = right;
        g.DrawString("Sl", F(8.5, true), grey, left, y);
        g.DrawString("Item", F(8.5, true), grey, left + 24, y);
        g.DrawString("Qty", F(8.5, true), grey, new XRect(qtyR - 60, y - 9, 60, 12), XStringFormats.TopRight);
        g.DrawString("Rate", F(8.5, true), grey, new XRect(rateR - 70, y - 9, 70, 12), XStringFormats.TopRight);
        g.DrawString("Amount", F(8.5, true), grey, new XRect(amtR - 90, y - 9, 90, 12), XStringFormats.TopRight);
        y += 8;
        g.DrawLine(line, left, y, right, y);
        y += 14;
        var sl = 0;
        foreach (var l in lines)
        {
            if (y > QuotationPdfRenderer.A4Height - 90) break;
            sl++;
            var name = l.Item;
            while (name.Length > 4 && g.MeasureString(name, F(9.5)).Width > qtyR - 70 - (left + 24)) name = name[..^2];
            if (name != l.Item) name = name.TrimEnd() + "…";
            g.DrawString(sl.ToString(CultureInfo.InvariantCulture), F(9.5), ink, left, y);
            g.DrawString(name, F(9.5), ink, left + 24, y);
            g.DrawString($"{l.Quantity:0.###} {l.Unit}".Trim(), F(9.5), ink, new XRect(qtyR - 80, y - 10, 80, 13), XStringFormats.TopRight);
            g.DrawString(l.Rate.ToString("N2", CultureInfo.GetCultureInfo("en-IN")), F(9.5), ink, new XRect(rateR - 80, y - 10, 80, 13), XStringFormats.TopRight);
            g.DrawString(l.Amount.ToString("N2", CultureInfo.GetCultureInfo("en-IN")), F(9.5), ink, new XRect(amtR - 100, y - 10, 100, 13), XStringFormats.TopRight);
            y += 18;
        }
        g.DrawLine(line, left, y - 6, right, y - 6);
        y += 10;
        var total = lines.Sum(l => l.Amount);
        g.DrawString("Total (items, before tax)", F(10, true), ink, new XRect(rateR - 200, y - 10, 200, 14), XStringFormats.TopRight);
        g.DrawString("₹ " + total.ToString("N2", CultureInfo.GetCultureInfo("en-IN")), F(10, true), ink, new XRect(amtR - 120, y - 10, 120, 14), XStringFormats.TopRight);
        g.DrawString("Printed from the data read from Tally; Tally's own invoice print is the official copy.", F(7.5), grey, left,
            QuotationPdfRenderer.A4Height - 40);
        using var ms = new MemoryStream();
        pdf.Save(ms);
        return ms.ToArray();
    }
}
