using PdfSharp.Drawing;

namespace Quotation.Pdf;

/// <summary>Round 44 (PI-1): draws a product's small JPEG picture in a square, keeping its shape.</summary>
public static class PdfPicture
{
    public static void Draw(XGraphics g, byte[] jpeg, double x, double y, double size)
    {
        try
        {
            using var image = XImage.FromStream(new MemoryStream(jpeg, writable: false));
            var w = image.PixelWidth;
            var h = image.PixelHeight;
            if (w <= 0 || h <= 0) return;
            var scale = Math.Min(size / w, size / h);
            var dw = w * scale;
            var dh = h * scale;
            g.DrawImage(image, x + (size - dw) / 2, y + (size - dh) / 2, dw, dh);
        }
        catch (Exception)
        {
            // A picture PdfSharp cannot read is left out (the row still prints).
        }
    }
}
