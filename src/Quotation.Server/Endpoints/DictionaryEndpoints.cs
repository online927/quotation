using Microsoft.EntityFrameworkCore;
using Quotation.Contracts;
using Quotation.Data;
using Quotation.Data.Entities;
using Quotation.Server.Infrastructure;

namespace Quotation.Server.Endpoints;

/// <summary>
/// SD-2 (Round 48): the shared spelling dictionary. A word added on one PC is accepted on every PC; the administrator can
/// remove wrong words. Only this app's data; Tally is not touched.
/// </summary>
public static class DictionaryEndpoints
{
    public const int MaxWordLength = 60;

    public static void MapDictionaryEndpoints(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/dictionary").RequireAuthorization();

        g.MapGet("/", async (QuotationDbContext db, CancellationToken ct) =>
            (await db.DictionaryWords.AsNoTracking().ToListAsync(ct))
                .OrderBy(w => w.Word, StringComparer.OrdinalIgnoreCase)
                .Select(w => new DictionaryWordDto(w.Word, w.AddedBy, w.AddedUtc)).ToList());

        g.MapPost("/", async (AddDictionaryWordsRequest req, QuotationDbContext db, HttpContext ctx, TimeProvider clock, CancellationToken ct) =>
        {
            var words = (req.Words ?? []).Select(w => (w ?? "").Trim()).Where(Valid).Distinct(StringComparer.OrdinalIgnoreCase).Take(2000).ToList();
            if (words.Count == 0) return Results.Ok(0);
            var have = (await db.DictionaryWords.AsNoTracking().Select(w => w.Word).ToListAsync(ct)).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var added = 0;
            foreach (var w in words.Where(w => !have.Contains(w)))
            {
                db.DictionaryWords.Add(new DictionaryWord { Word = w, AddedBy = ctx.User.UserName(), AddedUtc = clock.GetUtcNow().UtcDateTime });
                added++;
            }
            if (added > 0) await db.SaveChangesAsync(ct);
            return Results.Ok(added);
        });

        g.MapDelete("/{word}", async (string word, QuotationDbContext db, CancellationToken ct) =>
        {
            var removed = await db.DictionaryWords.Where(w => w.Word == word.Trim()).ExecuteDeleteAsync(ct);
            return removed > 0 ? Results.NoContent() : Results.NotFound();
        }).RequireAuthorization(SystemEndpoints.AdminPolicy);
    }

    /// <summary>A real word: letters (and an apostrophe or hyphen inside), not too long.</summary>
    public static bool Valid(string w) =>
        w.Length is > 0 and <= MaxWordLength && char.IsLetter(w[0]) && char.IsLetter(w[^1]) && w.All(c => char.IsLetter(c) || c is '\'' or '-');
}
