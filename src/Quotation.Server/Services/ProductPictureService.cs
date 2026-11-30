using System.Collections.Concurrent;
using Microsoft.EntityFrameworkCore;
using Quotation.Data;
using Quotation.Data.Entities;
using SkiaSharp;

namespace Quotation.Server.Services;

/// <summary>
/// Round 44 (PI-1): optional product pictures, kept in this app's own database (never in Tally) and in memory. A picture
/// is shrunk on the server to a small JPEG (at most 240 × 240) so lists, quotations and PDFs stay light. A product
/// without a picture shows no box, icon or space anywhere.
/// </summary>
public sealed class ProductPictureService(IServiceScopeFactory scopes, TimeProvider clock)
{
    public const int MaxSide = 240;
    public const int MaxUploadBytes = 8 * 1024 * 1024;
    private readonly ConcurrentDictionary<int, byte[]> _pictures = new();
    private volatile bool _loaded;
    private readonly SemaphoreSlim _lock = new(1, 1);

    /// <summary>The product's picture (JPEG) or null.</summary>
    public byte[]? For(int? productId)
    {
        if (productId is not { } id) return null;
        EnsureLoaded();
        return _pictures.TryGetValue(id, out var jpeg) ? jpeg : null;
    }

    public bool Has(int productId)
    {
        EnsureLoaded();
        return _pictures.ContainsKey(productId);
    }

    private void EnsureLoaded()
    {
        if (_loaded) return;
        _lock.Wait();
        try
        {
            if (_loaded) return;
            using var scope = scopes.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<QuotationDbContext>();
            foreach (var p in db.ProductPictures.AsNoTracking().Select(p => new { p.ProductId, p.Jpeg }).ToList())
                _pictures[p.ProductId] = p.Jpeg;
            _loaded = true;
        }
        finally { _lock.Release(); }
    }

    /// <summary>A small JPEG from any PNG / JPEG / WebP / BMP; null when the file is not a picture.</summary>
    public static byte[]? Shrink(byte[] file)
    {
        try
        {
            using var original = SKBitmap.Decode(file);
            if (original is null || original.Width <= 0 || original.Height <= 0) return null;
            var scale = Math.Min(1.0, (double)MaxSide / Math.Max(original.Width, original.Height));
            var w = Math.Max(1, (int)Math.Round(original.Width * scale));
            var h = Math.Max(1, (int)Math.Round(original.Height * scale));
            using var surface = SKSurface.Create(new SKImageInfo(w, h, SKColorType.Rgba8888, SKAlphaType.Premul));
            var canvas = surface.Canvas;
            canvas.Clear(SKColors.White); // transparent parts become white (JPEG has no transparency)
            using var paint = new SKPaint { FilterQuality = SKFilterQuality.High, IsAntialias = true };
            canvas.DrawBitmap(original, new SKRect(0, 0, w, h), paint);
            using var image = surface.Snapshot();
            using var data = image.Encode(SKEncodedImageFormat.Jpeg, 85);
            return data.ToArray();
        }
        catch (Exception)
        {
            return null;
        }
    }

    public async Task<bool> SaveAsync(int productId, byte[] file, string user, CancellationToken ct)
    {
        var jpeg = Shrink(file);
        if (jpeg is null) return false;
        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<QuotationDbContext>();
        var row = await db.ProductPictures.FirstOrDefaultAsync(p => p.ProductId == productId, ct);
        if (row is null) db.ProductPictures.Add(row = new ProductPicture { ProductId = productId });
        row.Jpeg = jpeg;
        row.UploadedBy = user;
        row.UploadedUtc = clock.GetUtcNow().UtcDateTime;
        await db.SaveChangesAsync(ct);
        EnsureLoaded();
        _pictures[productId] = jpeg;
        return true;
    }

    public async Task RemoveAsync(int productId, CancellationToken ct)
    {
        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<QuotationDbContext>();
        await db.ProductPictures.Where(p => p.ProductId == productId).ExecuteDeleteAsync(ct);
        EnsureLoaded();
        _pictures.TryRemove(productId, out _);
    }
}
