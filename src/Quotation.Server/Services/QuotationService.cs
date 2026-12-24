using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Quotation.Contracts;
using Quotation.Core.Calculation;
using Quotation.Core.Domain;
using Quotation.Core.Gst;
using Quotation.Core.Validation;
using Quotation.Data;
using Quotation.Data.Entities;
using Quotation.Tally;

namespace Quotation.Server.Services;

/// <summary>Business error with an HTTP status and machine-readable code.</summary>
public sealed class QuotationException(int status, string code, string message, IReadOnlyList<string>? details = null) : Exception(message)
{
    public int Status { get; } = status;
    public string Code { get; } = code;
    public IReadOnlyList<string> Details { get; } = details ?? [];
}

/// <summary>Produces the PDF file for an approved quotation (implemented by the PDF engine).</summary>
public interface IQuotationDocumentRenderer
{
    /// <summary>Renders the quotation and returns the PDF bytes; <paramref name="printed"/> adds "Printed on … By: …".</summary>
    byte[] Render(QuotationHeader quotation, CompanySettings company, QuotationSettings settings, Quotation.Pdf.PrintStamp? printed = null,
        byte[]? seal = null, PartyMaster? master = null);

    /// <summary>The Zoho layout (chosen per user in My Settings).</summary>
    byte[] RenderModern(QuotationHeader quotation, CompanySettings company, QuotationSettings settings, Quotation.Pdf.PrintStamp? printed = null,
        byte[]? seal = null, PartyMaster? master = null);

    /// <summary>The Minimal layout (Round 35); a renderer without it prints the Tally layout.</summary>
    byte[] RenderMinimal(QuotationHeader quotation, CompanySettings company, QuotationSettings settings, Quotation.Pdf.PrintStamp? printed = null,
        byte[]? seal = null, PartyMaster? master = null) => Render(quotation, company, settings, printed, seal, master);
}

public sealed record UserContext(string UserName, string DisplayName, string Machine, bool IsAdmin = false)
{
    /// <summary>RO-1: a view-only user (reads and shares approved PDFs, changes nothing).</summary>
    public bool IsViewOnly { get; init; }
}

/// <summary>
/// Quotation lifecycle: create/update drafts, approve (validate → freshness check → number →
/// PDF), cancel and duplicate. Tally values (item name, HSN, GST, unit, buyer GSTIN/state) are
/// always taken from the synchronized Tally data, never from the client or the AI.
/// </summary>
public sealed class QuotationService(
    QuotationDbContext db,
    SettingsService settings,
    FinancialYearService fy,
    NumberingService numbering,
    AuditService audit,
    RuntimeStatus runtime,
    StatusService status,
    TallySyncService sync,
    LastRateService lastRates,
    CatalogSearchService catalog,
    ProductLinkService links,
    IQuotationDocumentRenderer renderer,
    PdfStorage pdfStorage,
    TimeProvider clock,
    ILogger<QuotationService> log,
    Microsoft.Extensions.Options.IOptions<ServerOptions> serverOptions)
{
    public const string AdminsDoNotMakeDocuments = "Administrators do not make quotations.";
    public const string OnlyAdminCancelsApproved = "Only the administrator can cancel a quotation that has been approved.";

    /// <summary>The documents Gmail makes belong to nobody until a user saves one.</summary>
    public const string GmailUserName = "gmail";

    /// <summary>Who a document belongs to (null: a Gmail draft nobody has saved yet).</summary>
    public static string? OwnerOf(QuotationHeader q) =>
        q.Owner ?? (string.Equals(q.CreatedBy, GmailUserName, StringComparison.OrdinalIgnoreCase) ? null : q.CreatedBy);

    /// <summary>
    /// With "users change only their own" on (Settings → Quotation), a user may look at someone else's document but not
    /// change, approve, cancel, duplicate, convert, print or seal it; administrators always may.
    /// </summary>
    private void EnsureOwner(QuotationHeader q, UserContext user)
    {
        if (user.IsAdmin || !settings.Quotation.UsersChangeOnlyTheirOwn) return;
        var owner = OwnerOf(q);
        if (owner is null || string.Equals(owner, user.UserName, StringComparison.OrdinalIgnoreCase)) return;
        throw new QuotationException(403, ApiErrorCodes.Forbidden,
            $"{q.Number ?? "This document"} belongs to {owner}: only {owner} or the administrator can change it.");
    }

    /// <summary>Administrators open, cancel and delete documents but do not make, change or approve them.</summary>
    private void EnsureMaker(UserContext user)
    {
        if (user.IsAdmin && !serverOptions.Value.AdministratorsMakeDocuments)
            throw new QuotationException(403, ApiErrorCodes.Forbidden, AdminsDoNotMakeDocuments);
    }

    public async Task<QuotationDto> GetAsync(Guid id, CancellationToken ct) => await WithNoticesAsync(await LoadAsync(id, ct), ct);

    /// <summary>The quotation plus a warning about items marked "Do Not Use" (DNU) in Tally since it was made.</summary>
    public async Task<QuotationDto> WithNoticesAsync(QuotationHeader q, CancellationToken ct)
    {
        var dto = ToDto(q);
        var ids = q.Lines.Where(l => l.ProductId is not null).Select(l => l.ProductId!.Value).ToList();
        if (ids.Count == 0) return dto;
        var hidden = (await db.Products.AsNoTracking().Where(p => ids.Contains(p.Id)).Select(p => new { p.Id, p.Description }).ToListAsync(ct))
            .Where(p => catalog.IsHidden(p.Description)).Select(p => p.Id).ToHashSet();
        dto.DoNotUseItems = q.Lines.OrderBy(l => l.LineNo).Where(l => l.ProductId is { } id && hidden.Contains(id))
            .Select(l => $"Line {l.LineNo}: {l.ItemName}").ToList();
        return dto;
    }

    public async Task<QuotationHeader> LoadAsync(Guid id, CancellationToken ct) =>
        await db.Quotations.Include(q => q.Lines).FirstOrDefaultAsync(q => q.Id == id, ct)
        ?? throw new QuotationException(404, "NOT_FOUND", "Quotation not found.");

    /// <summary>Creates a quotation. User-created quotations get their number immediately.</summary>
    public async Task<QuotationDto> CreateAsync(SaveQuotationRequest request, QuotationSource source, UserContext user,
        CancellationToken ct, bool assignNumber = true, int? sourceEmailId = null, Guid? duplicatedFrom = null)
    {
        EnsureMaker(user);
        // Round 38 (Q10): the same new quotation sent again (its answer was lost while the server could not be reached).
        if (request.ClientKey is { } key
            && await db.Quotations.AsNoTracking().Where(x => x.ClientKey == key && x.CreatedBy == user.UserName).Select(x => (Guid?)x.Id).FirstOrDefaultAsync(ct) is { } sent)
            return await GetAsync(sent, ct);
        if (request.DocType == DocumentType.ProformaInvoice && !settings.Quotation.ProformaEnabled)
            throw new QuotationException(409, ApiErrorCodes.InvalidState,
                "Proforma invoices are switched off. An administrator can switch them on in Settings → Quotation.");
        var now = clock.GetUtcNow().UtcDateTime;
        var q = new QuotationHeader
        {
            Id = Guid.NewGuid(),
            Status = source is QuotationSource.Manual or QuotationSource.Formater ? QuotationStatus.Draft : QuotationStatus.PendingReview,
            Source = source,
            CreatedBy = user.UserName,
            CreatedUtc = now,
            SourceEmailId = sourceEmailId,
            DuplicatedFromId = duplicatedFrom,
            DocType = request.DocType,
            WithoutGst = request.WithoutGst,
            ShowProductLinks = request.ShowProductLinks,
            ClientKey = request.ClientKey,
        };
        // A USD quotation (made from the switch, duplicated, or converted to a proforma invoice: Round 37 keeps it in dollars).
        if (Currencies.IsUsd(request.Currency))
        {
            if (request.ExchangeRate is not { } usdRate || usdRate < Currencies.MinUsdRate || usdRate > Currencies.MaxUsdRate)
                throw new QuotationException(400, ApiErrorCodes.Validation,
                    $"Type the rupees for 1 USD in My Settings, between ₹ {Currencies.MinUsdRate} and ₹ {Currencies.MaxUsdRate} (e.g. 84.20).");
            q.Currency = Currencies.Usd;
            q.ExchangeRate = Math.Round(request.ExchangeRate.Value, 4);
            q.WithoutGst = true; // a USD quotation is without GST
        }
        await ApplyAsync(q, request, isNew: true, ct);
        await StampNamesAsync(q, user, isNew: true, ct);
        // Only administrators choose the date; for everyone else it is the day the quotation is made.
        if (!user.IsAdmin) q.Date = fy.Today();
        db.Quotations.Add(q);
        if (q.WithoutGst)
        {
            // "Without GST" applies to one quotation only: the user's switch turns itself off.
            var owner = await db.Users.FirstOrDefaultAsync(u => u.Username == user.UserName, ct);
            if (owner is not null) owner.WithoutGstNext = false;
        }
        if (q.Currency == Currencies.Usd && duplicatedFrom is null)
        {
            // "USD quotation" applies to one quotation only: the user's switch turns itself off, and (Round 37: "don't
            // remember that rate") the "1 USD = ₹" box is emptied. A duplicate or a converted one keeps the switch as it is.
            var owner = await db.Users.FirstOrDefaultAsync(u => u.Username == user.UserName, ct);
            if (owner is not null)
            {
                owner.UsdNext = false;
                owner.UsdRate = 0;
            }
        }
        audit.Add(user.UserName, user.Machine, "QuotationCreated", "Quotation", q.Id.ToString(),
            $"Source={source}; Customer={q.Buyer.Name}; Lines={q.Lines.Count}");

        if (assignNumber)
        {
            var year = RequireActiveYear(q.Date);
            await numbering.AssignAndSaveAsync(db, q, year, () => db.SaveChangesAsync(ct), ct);
        }
        else
        {
            await db.SaveChangesAsync(ct);
        }
        return ToDto(q);
    }

    public async Task<QuotationDto> UpdateAsync(Guid id, SaveQuotationRequest request, UserContext user, CancellationToken ct)
    {
        var q = await LoadAsync(id, ct);
        if (q.Status == QuotationStatus.Cancelled) throw new QuotationException(409, ApiErrorCodes.InvalidState, "A cancelled quotation cannot be edited.");
        EnsureMaker(user);
        EnsureOwner(q, user);
        EnsureEditable(q, user);
        if (OwnerOf(q) is null && !user.IsAdmin) q.Owner = user.UserName; // a Gmail draft becomes this user's
        if (request.Revision != q.Revision)
        {
            throw new QuotationException(409, ApiErrorCodes.Concurrency,
                $"This quotation was changed by {q.UpdatedBy ?? q.CreatedBy} after you opened it. Reload it and apply your changes again.");
        }

        var wasFinal = q.Status is QuotationStatus.Approved or QuotationStatus.Generated;
        var date = q.Date;
        await ApplyAsync(q, request, isNew: false, ct);
        await StampNamesAsync(q, user, isNew: false, ct);
        // Users keep the date the quotation was first saved with; administrators may change it.
        if (!user.IsAdmin) q.Date = date;
        if (q.Number is not null && q.FinancialYearStart is { } start && !new FinancialYear(start, settings.Quotation.FinancialYearStartMonth).Contains(q.Date))
        {
            throw new QuotationException(400, ApiErrorCodes.Validation,
                $"The date must stay within financial year {new FinancialYear(start, settings.Quotation.FinancialYearStartMonth).Label} of number {q.Number}.");
        }
        if (wasFinal)
        {
            // Editing an approved quotation sends it back to draft; it must be approved again.
            q.Status = QuotationStatus.Draft;
            q.ApprovedBy = null;
            q.ApprovedUtc = null;
        }
        q.UpdatedBy = user.UserName;
        q.UpdatedUtc = clock.GetUtcNow().UtcDateTime;
        q.Revision++;
        audit.Add(user.UserName, user.Machine, wasFinal ? "QuotationEditedAfterApproval" : "QuotationUpdated", "Quotation", q.Id.ToString(), q.Number ?? "");

        // A person saving the quotation (including an AI draft under review) gives it its number.
        if (q.Number is null)
        {
            await numbering.AssignAndSaveAsync(db, q, RequireActiveYear(q.Date), () => SaveAsync(ct), ct);
        }
        else
        {
            await SaveAsync(ct);
        }
        return ToDto(q);
    }

    /// <summary>
    /// Human approval: refresh Tally data, validate, check data freshness, assign a number if needed,
    /// then generate the PDF. An approved quotation is saved even if PDF generation fails.
    /// </summary>
    public async Task<QuotationDto> ApproveAsync(Guid id, ApproveRequest request, UserContext user, CancellationToken ct)
    {
        var q = await LoadAsync(id, ct);
        if (q.Status == QuotationStatus.Cancelled) throw new QuotationException(409, ApiErrorCodes.InvalidState, "A cancelled quotation cannot be approved.");
        EnsureMaker(user);
        EnsureOwner(q, user);
        if (q.Status is not (QuotationStatus.Approved or QuotationStatus.Generated)) EnsureEditable(q, user);
        if (request.Revision is { } rev && rev != q.Revision)
        {
            throw new QuotationException(409, ApiErrorCodes.Concurrency, "This quotation was changed after you opened it. Reload it first.");
        }

        // 1. No live Tally request at approval: the regular sync (every 3 hours, or "Sync changes") keeps the copy current,
        //    so approving is quick even when Tally is busy or closed, and Tally gets fewer requests.

        // 2. Re-apply authoritative Tally values; if the Tally rate moved, the user must review.
        var (rateChanges, deletedInTally) = await RefreshFromTallyAsync(q, ct);
        if (rateChanges.Count > 0)
        {
            Recalculate(q);
            q.Revision++;
            q.UpdatedUtc = clock.GetUtcNow().UtcDateTime;
            q.UpdatedBy = "tally-sync";
            audit.Add(user.UserName, user.Machine, "RatesRefreshedFromTally", "Quotation", q.Id.ToString(), string.Join("; ", rateChanges));
            await SaveAsync(ct);
            throw new QuotationException(409, ApiErrorCodes.RatesChanged,
                "Selling rates changed in Tally since this quotation was prepared. The rates were updated — please review and approve again.",
                rateChanges);
        }

        // 3. Validate.
        var issues = Validate(q);
        if (issues.Count > 0)
        {
            throw new QuotationException(400, ApiErrorCodes.Validation, "The quotation cannot be approved yet:", issues.Select(i => i.ToString()).ToList());
        }

        // 4. Data freshness.
        string? warning = null;
        {
            // Only when the last successful sync is too old (Settings > Quotation, 24 hours by default).
            var lastSync = await status.LastSuccessfulSyncUtcAsync(ct);
            var staleAfter = TimeSpan.FromHours(settings.Quotation.StaleDataHours);
            var age = lastSync is null ? (TimeSpan?)null : clock.GetUtcNow().UtcDateTime - lastSync.Value;
            if (age is null || age > staleAfter)
            {
                warning = age is null
                    ? "Tally data has never been synchronized."
                    : $"Tally data was last synchronized {FormatAge(age.Value)} ago.";
                if (!request.OverrideStaleData)
                {
                    throw new QuotationException(409, ApiErrorCodes.StaleData,
                        warning + (settings.Quotation.AllowStaleDataOverride ? " Approve anyway?" : " Approval is blocked until Tally is available."));
                }
                if (!settings.Quotation.AllowStaleDataOverride)
                {
                    throw new QuotationException(409, ApiErrorCodes.StaleData, warning + " Overriding is disabled in Settings.");
                }
            }
        }

        // 5. Approve (+ number) and save before rendering, so an approval is never lost.
        var now = clock.GetUtcNow().UtcDateTime;
        q.Status = QuotationStatus.Approved;
        q.ApprovedBy = user.UserName;
        q.ApprovedUtc = now;
        q.EverApproved = true;
        if (settings.Quotation.TrackOutcomes && q.DocType == DocumentType.Quotation && q.FollowUpDate is null)
            q.FollowUpDate = fy.Today().AddDays(Math.Max(0, settings.Quotation.FollowUpDays));
        // BX-16 (Round 48): an item deleted in Tally does not block the approval; it is said once, with the saved rate kept.
        if (deletedInTally.Count > 0)
        {
            var note = string.Join(" ", deletedInTally);
            warning = warning is null ? note : warning + " " + note;
        }
        q.DataFreshnessWarning = warning;
        q.Revision++;
        audit.Add(user.UserName, user.Machine, warning is null ? "QuotationApproved" : "QuotationApprovedWithStaleData", "Quotation",
            q.Id.ToString(), warning ?? "");
        if (q.Number is null)
        {
            await numbering.AssignAndSaveAsync(db, q, RequireActiveYear(q.Date), () => SaveAsync(ct), ct);
        }
        else
        {
            await SaveAsync(ct);
        }

        // The approved rates become the items' last rates (not stored in Tally).
        if (await lastRates.ApplyApprovedQuotationAsync(db, q, ct)) sync.NotifyDataChanged();

        // 6. PDF.
        await GeneratePdfAsync(q, user, ct);
        return await WithNoticesAsync(q, ct);
    }

    /// <summary>Generates (or regenerates) the PDF of an approved quotation.</summary>
    public async Task GeneratePdfAsync(QuotationHeader q, UserContext user, CancellationToken ct)
    {
        if (q.Status is not (QuotationStatus.Approved or QuotationStatus.Generated))
        {
            throw new QuotationException(409, ApiErrorCodes.InvalidState, "Only approved quotations can be printed.");
        }
        try
        {
            await ApplyPrintChoicesAsync(q, user, ct);
            var bytes = RenderAs(await LayoutOfAsync(user, ct), q, Stamp(user));
            q.PdfPath = await pdfStorage.SaveAsync(q, bytes, ct);
            q.PdfError = null;
            q.Status = QuotationStatus.Generated;
            audit.Add(user.UserName, user.Machine, "PdfGenerated", "Quotation", q.Id.ToString(), q.PdfPath);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            log.LogError(ex, "PDF generation failed for {Number}", q.Number);
            q.PdfError = "PDF generation failed: " + ex.Message;
            audit.Add(user.UserName, user.Machine, "PdfFailed", "Quotation", q.Id.ToString(), ex.Message);
        }
        await SaveAsync(ct);
    }

    public async Task<QuotationDto> CancelAsync(Guid id, UserContext user, CancellationToken ct)
    {
        var q = await LoadAsync(id, ct);
        if (q.Status == QuotationStatus.Cancelled) return ToDto(q);
        if (q.EverApproved && !user.IsAdmin)
            throw new QuotationException(403, ApiErrorCodes.Forbidden, OnlyAdminCancelsApproved);
        EnsureOwner(q, user);
        EnsureEditable(q, user);
        q.Status = QuotationStatus.Cancelled;
        q.CancelledBy = user.UserName;
        q.CancelledUtc = clock.GetUtcNow().UtcDateTime;
        q.Revision++;
        audit.Add(user.UserName, user.Machine, "QuotationCancelled", "Quotation", q.Id.ToString(), q.Number ?? "");
        await SaveAsync(ct);
        return ToDto(q);
    }

    public static readonly TimeSpan DeletedRetention = TimeSpan.FromDays(30);

    /// <summary>
    /// Administrator: moves a quotation or proforma invoice to the Deleted list (restorable for 30 days). The latest
    /// number of a series is released so the next document gets it again; an older number leaves a gap.
    /// </summary>
    public async Task DeleteAsync(Guid id, UserContext user, CancellationToken ct)
    {
        if (!user.IsAdmin) throw new QuotationException(403, ApiErrorCodes.Forbidden, "Only an administrator can delete quotations.");
        var q = await LoadAsync(id, ct);
        var number = q.Number ?? "(not numbered)";
        q.DeletedUtc = clock.GetUtcNow().UtcDateTime;
        q.DeletedBy = user.UserName;
        q.Revision++;
        audit.Add(user.UserName, user.Machine, "QuotationDeleted", "Quotation", q.Id.ToString(),
            $"{number}; {q.Buyer.Name}; {q.GrandTotal:0.00}");
        var released = await numbering.ReleaseIfLatestAsync(db, q, () => SaveAsync(ct), ct);
        if (released) log.LogInformation("{Number} deleted by {User}; the number will be reused", number, user.UserName);
    }

    public async Task<List<DeletedQuotationDto>> DeletedAsync(CancellationToken ct)
    {
        var list = await db.Quotations.IgnoreQueryFilters().AsNoTracking().Where(q => q.DeletedUtc != null)
            .OrderByDescending(q => q.DeletedUtc).ToListAsync(ct);
        var result = new List<DeletedQuotationDto>();
        foreach (var q in list)
        {
            result.Add(new DeletedQuotationDto(q.Id, q.Number ?? q.DeletedNumber ?? "(not numbered)", q.DocType, q.Date, q.Buyer.Name,
                q.GrandTotal, q.DeletedBy ?? "", q.DeletedUtc!.Value, q.DeletedUtc.Value + DeletedRetention,
                await NumberingService.IsNumberFreeAsync(db, q, ct)));
        }
        return result;
    }

    /// <summary>Administrator: brings a deleted quotation back (with its number if it is still free).</summary>
    public async Task<RestoreResultDto> RestoreAsync(Guid id, UserContext user, CancellationToken ct)
    {
        if (!user.IsAdmin) throw new QuotationException(403, ApiErrorCodes.Forbidden, "Only an administrator can restore quotations.");
        var q = await db.Quotations.IgnoreQueryFilters().Include(x => x.Lines).FirstOrDefaultAsync(x => x.Id == id && x.DeletedUtc != null, ct)
                ?? throw new QuotationException(404, "NOT_FOUND", "Deleted quotation not found.");
        var oldNumber = q.Number ?? q.DeletedNumber;
        q.DeletedUtc = null;
        q.DeletedBy = null;
        q.Revision++;
        var kept = await numbering.ReclaimAsync(db, q, async () =>
        {
            if (q.Number is null && q.DeletedNumber is null && oldNumber is not null)
            {
                // The number went to a new quotation meanwhile: back as a draft that gets the next number when saved.
                q.Status = QuotationStatus.Draft;
                q.ApprovedBy = null;
                q.ApprovedUtc = null;
                q.PdfPath = null;
            }
            audit.Add(user.UserName, user.Machine, "QuotationRestored", "Quotation", q.Id.ToString(), oldNumber ?? "");
            await SaveAsync(ct);
        }, ct);
        var message = kept
            ? $"{q.Number ?? "The quotation"} restored."
            : $"Restored as a draft without a number ({oldNumber} was given to another quotation); it gets the next number when saved.";
        return new RestoreResultDto(ToDto(q), kept, message);
    }

    /// <summary>Administrator: removes a deleted quotation for good (also its PDF).</summary>
    public async Task PurgeAsync(Guid id, UserContext user, CancellationToken ct)
    {
        if (!user.IsAdmin) throw new QuotationException(403, ApiErrorCodes.Forbidden, "Only an administrator can delete quotations.");
        var q = await db.Quotations.IgnoreQueryFilters().Include(x => x.Lines).FirstOrDefaultAsync(x => x.Id == id && x.DeletedUtc != null, ct)
                ?? throw new QuotationException(404, "NOT_FOUND", "Deleted quotation not found.");
        audit.Add(user.UserName, user.Machine, "QuotationDeletedPermanently", "Quotation", q.Id.ToString(),
            $"{q.Number ?? q.DeletedNumber}; {q.Buyer.Name}; {q.GrandTotal:0.00}");
        await RemoveAsync(q, ct);
    }

    /// <summary>Removes quotations deleted more than 30 days ago (run daily).</summary>
    public async Task<int> PurgeExpiredAsync(CancellationToken ct)
    {
        var cutoff = clock.GetUtcNow().UtcDateTime - DeletedRetention;
        var expired = await db.Quotations.IgnoreQueryFilters().Include(x => x.Lines)
            .Where(x => x.DeletedUtc != null && x.DeletedUtc < cutoff).ToListAsync(ct);
        foreach (var q in expired)
        {
            audit.Add("system", "server", "QuotationDeletedPermanently", "Quotation", q.Id.ToString(),
                $"{q.Number ?? q.DeletedNumber}; {q.Buyer.Name}; after 30 days in the Deleted list");
            await RemoveAsync(q, ct);
        }
        // BX-20: notes and follow-ups left behind by quotations removed before Round 48
        var ids = db.Quotations.IgnoreQueryFilters().Select(x => x.Id);
        await db.QuotationNotes.Where(n => !ids.Contains(n.QuotationId)).ExecuteDeleteAsync(ct);
        await db.FollowUps.Where(f => !ids.Contains(f.QuotationId)).ExecuteDeleteAsync(ct);
        return expired.Count;
    }

    private async Task RemoveAsync(QuotationHeader q, CancellationToken ct)
    {
        var pdf = pdfStorage.FullPath(q.PdfPath);
        db.QuotationLines.RemoveRange(q.Lines);
        db.Quotations.Remove(q);
        await SaveAsync(ct);
        // BX-20 (Round 48): its internal notes and follow-up records go with it
        await db.QuotationNotes.Where(n => n.QuotationId == q.Id).ExecuteDeleteAsync(ct);
        await db.FollowUps.Where(f => f.QuotationId == q.Id).ExecuteDeleteAsync(ct);
        // The archived PDF is removed only if no other quotation now uses that file name.
        if (pdf is not null && File.Exists(pdf) && !await db.Quotations.IgnoreQueryFilters().AnyAsync(x => x.PdfPath == q.PdfPath, ct))
        {
            try { File.Delete(pdf); } catch (IOException) { }
        }
    }

    /// <summary>New quotation (new number, today's date) with the same customer, products and descriptions.</summary>
    public async Task<QuotationDto> DuplicateAsync(Guid id, UserContext user, CancellationToken ct)
    {
        EnsureMaker(user);
        var source = await LoadAsync(id, ct);
        EnsureOwner(source, user);
        var request = ToRequest(source);
        request.Date = fy.Today();
        request.BuyersReference = "";
        request.BuyersReferenceDate = null;
        // "Without GST" was for one quotation: the copy is a normal quotation (a USD copy stays without GST, below).
        request.WithoutGst = false;
        // Round 37 (user: "When duplicate button is clicked just duplicate the quotation, no rate change"): every rate,
        // and a USD quotation's dollars and "1 USD = ₹", are copied exactly; Tally's rate is never put on it.
        foreach (var line in request.Lines) line.TallyRate = null;
        // DP-1: the copy is prepared by the person who duplicates it (or the company's default name), not the original maker.
        request.PreparedBy = PreparedByFor(user);
        var dto = await CreateAsync(request, QuotationSource.Manual, user, ct, duplicatedFrom: source.Id);
        audit.Add(user.UserName, user.Machine, "QuotationDuplicated", "Quotation", dto.Id.ToString(), $"From {source.Number}");
        await SaveAsync(ct);
        return dto;
    }

    /// <summary>DP-1: "Prepared by" for a document this user makes: Settings' default name, otherwise the user's name.</summary>
    private string PreparedByFor(UserContext user) =>
        string.IsNullOrWhiteSpace(settings.Company.DefaultPreparedBy)
            ? (string.IsNullOrWhiteSpace(user.DisplayName) ? user.UserName : user.DisplayName)
            : settings.Company.DefaultPreparedBy;

    /// <summary>The PDF layout of <paramref name="user"/>: their choice in My Settings, otherwise the default in Settings.</summary>
    public async Task<string> LayoutOfAsync(UserContext user, CancellationToken ct, string? requested = null)
    {
        if (PdfLayouts.IsValid(requested)) return requested!;
        var own = await db.Users.AsNoTracking().Where(u => u.Username == user.UserName).Select(u => u.PdfLayout).FirstOrDefaultAsync(ct);
        return PdfLayouts.IsValid(own) ? own! : PdfLayouts.IsValid(settings.Quotation.DefaultPdfLayout) ? settings.Quotation.DefaultPdfLayout : PdfLayouts.Tally;
    }

    /// <summary>Round 39 (GR-2): the "View product" links and catalogues follow the choice of the user who makes the PDF.</summary>
    public async Task ApplyPrintChoicesAsync(QuotationHeader q, UserContext? user, CancellationToken ct)
    {
        if (user is null) return;
        var own = await db.Users.AsNoTracking().Where(u => u.Username == user.UserName)
            .Select(u => new { u.ProductLinksOnPdf, u.AttachCatalogues }).FirstOrDefaultAsync(ct);
        q.PrintLinks = own?.ProductLinksOnPdf ?? true;
        q.PrintCatalogues = own?.AttachCatalogues ?? true;
    }

    /// <summary>
    /// The layout fixed on the quotation itself: the one chosen on the Formater page; Formater quotations made before the
    /// choice existed stay in the Zoho layout. Null: the user's own layout.
    /// </summary>
    private static string? FixedLayout(QuotationHeader q) =>
        PdfLayouts.IsValid(q.PdfLayout) ? q.PdfLayout : q.Source == QuotationSource.Formater ? PdfLayouts.Zoho : null;

    private byte[] RenderAs(string layout, QuotationHeader q, Quotation.Pdf.PrintStamp? stamp, byte[]? seal = null) =>
        WithDatasheets(q, (FixedLayout(q) ?? layout) switch
        {
            PdfLayouts.Zoho => renderer.RenderModern(q, settings.Company, settings.Quotation, stamp, seal, MasterOf(q)),
            PdfLayouts.Minimal => renderer.RenderMinimal(q, settings.Company, settings.Quotation, stamp, seal, MasterOf(q)),
            _ => renderer.Render(q, settings.Company, settings.Quotation, stamp, seal, MasterOf(q)),
        });

    /// <summary>Round 36: the items' datasheets ("Add to the quotation PDF") after the quotation's own pages.</summary>
    private byte[] WithDatasheets(QuotationHeader q, byte[] pdf)
    {
        if (!q.PrintCatalogues) return pdf; // Round 39 (GR-2): the maker switched "Attach catalogues" off
        try
        {
            return new DatasheetService(serverOptions).Append(db, q, pdf);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            log.LogWarning("Datasheets could not be added to {Number}: {Message}", q.Number, ex.Message);
            return pdf;
        }
    }

    /// <summary>Renders the current state with a DRAFT watermark (unapproved) without saving anything, in the user's layout.</summary>
    public async Task<byte[]> PreviewPdfAsync(Guid id, PdfQuotationRenderer pdf, CancellationToken ct, UserContext? user = null, bool datasheets = true)
    {
        var q = await LoadAsync(id, ct);
        await ApplyPrintChoicesAsync(q, user, ct);
        if (!datasheets) q.PrintCatalogues = false; // PO-1 (Round 55): printing on paper: only the quotation's own pages
        var stamp = user is null ? null : Stamp(user);
        var layout = FixedLayout(q) ?? (user is not null ? await LayoutOfAsync(user, ct) : PdfLayouts.Tally);
        if (q.Status is QuotationStatus.Generated or QuotationStatus.Approved)
            return WithDatasheets(q, pdf.RenderIn(layout, q, settings.Company, settings.Quotation, stamp, master: MasterOf(q)));
        var provisional = q.Number ?? (await numbering.PreviewAsync(db, fy.GetActive().Year, ct, q.DocType)).Number + " (provisional)";
        return WithDatasheets(q, pdf.RenderPreviewIn(layout, q, settings.Company, settings.Quotation, provisional, stamp, MasterOf(q)));
    }

    /// <summary>
    /// The PDF of an approved quotation as printed now by <paramref name="user"/> ("Printed on … By: …"), in their layout
    /// (or <paramref name="layout"/> when given). The copy archived at approval is used only if rendering fails.
    /// </summary>
    public async Task<byte[]?> PrintPdfAsync(Guid id, UserContext user, CancellationToken ct, byte[]? seal = null, string? layout = null, bool datasheets = true)
    {
        var q = await LoadAsync(id, ct);
        if (q.Status is not (QuotationStatus.Approved or QuotationStatus.Generated)) return null;
        if (!user.IsViewOnly || seal is not null) EnsureOwner(q, user); // RO-1: view-only users print / share plain PDFs of approved documents
        await ApplyPrintChoicesAsync(q, user, ct);
        if (!datasheets) q.PrintCatalogues = false; // PO-1 (Round 55): printing on paper: only the quotation's own pages
        var chosen = await LayoutOfAsync(user, ct, layout);
        if (seal is not null)
        {
            // SL-3: a seal goes only on the user's own document, whatever "users change only their own" says.
            var owner = OwnerOf(q);
            if (owner is not null && !string.Equals(owner, user.UserName, StringComparison.OrdinalIgnoreCase))
                throw new QuotationException(403, ApiErrorCodes.Forbidden,
                    $"{q.Number ?? "This document"} was made by {owner}: only {owner} can seal it.");
            // A sealed copy is always rendered fresh (never the unsealed archive) and recorded.
            var bytes = RenderAs(chosen, q, Stamp(user), seal);
            audit.Add(user.UserName, user.Machine, "PdfSealed", "Quotation", q.Id.ToString(), $"{q.Number} ({chosen})");
            await SaveAsync(ct);
            return bytes;
        }
        try
        {
            return RenderAs(chosen, q, Stamp(user));
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            log.LogWarning(ex, "Printing {Number} fresh failed; using the archived PDF", q.Number);
            var path = pdfStorage.FullPath(q.PdfPath);
            return path is null ? null : await File.ReadAllBytesAsync(path, ct);
        }
    }

    /// <summary>Server local time (the office's time zone) and the logged-in user.</summary>
    private Quotation.Pdf.PrintStamp Stamp(UserContext user) => new(clock.GetLocalNow().DateTime, user.UserName);

    /// <summary>The buyer's Tally ledger as last synchronized (null for a party typed by hand).</summary>
    public PartyMaster? MasterOf(QuotationHeader q) =>
        q.CustomerId is { } id && db.Customers.AsNoTracking().FirstOrDefault(c => c.Id == id) is { } c ? PartyMaster.From(c) : null;

    public async Task<NextNumberDto> PreviewNextNumberAsync(DateOnly? date, CancellationToken ct, DocumentType type = DocumentType.Quotation) =>
        await numbering.PreviewAsync(db, RequireActiveYear(date ?? fy.Today()), ct, type);

    /// <summary>
    /// New proforma invoice (own number series, today's date) from a quotation: same customer, references,
    /// lines and rates. The quotation itself is unchanged. Nothing is created in Tally.
    /// </summary>
    /// <summary>Won / Lost / Open and the follow-up date. Any user may set it; it does not change the quotation's content.</summary>
    public async Task<QuotationDto> SetOutcomeAsync(Guid id, SetOutcomeRequest request, UserContext user, CancellationToken ct,
        bool fromFollowUps = false)
    {
        // FU-1: the Follow-ups page's Won / Lost buttons work even when outcome tracking is off.
        if (!settings.Quotation.TrackOutcomes && !fromFollowUps)
            throw new QuotationException(409, ApiErrorCodes.InvalidState, "Won / Lost tracking is switched off (Settings > Quotation).");
        var q = await LoadAsync(id, ct);
        if (q.DocType != DocumentType.Quotation)
            throw new QuotationException(409, ApiErrorCodes.InvalidState, "Only quotations have an outcome.");
        if (q.Status is not (QuotationStatus.Approved or QuotationStatus.Generated))
            throw new QuotationException(409, ApiErrorCodes.InvalidState, "Approve the quotation first.");
        q.Outcome = request.Outcome;
        q.LostReason = request.Outcome == QuotationOutcome.Lost ? (request.LostReason ?? "").Trim() : "";
        if (q.LostReason.Length > 200) q.LostReason = q.LostReason[..200];
        q.FollowUpDate = request.FollowUpDate;
        q.OutcomeBy = user.UserName;
        q.OutcomeUtc = clock.GetUtcNow().UtcDateTime;
        audit.Add(user.UserName, user.Machine, "QuotationOutcome", "Quotation", q.Id.ToString(),
            $"{q.Number}: {q.Outcome}{(q.LostReason.Length > 0 ? " (" + q.LostReason + ")" : "")}{(q.FollowUpDate is { } f ? ", follow up " + f.ToString("dd-MMM-yyyy") : "")}");
        await SaveAsync(ct);
        return await WithNoticesAsync(q, ct);
    }

    public async Task<QuotationDto> ConvertToProformaAsync(Guid id, UserContext user, CancellationToken ct)
    {
        EnsureMaker(user);
        var source = await LoadAsync(id, ct);
        EnsureOwner(source, user);
        if (source.DocType == DocumentType.ProformaInvoice)
            throw new QuotationException(409, ApiErrorCodes.InvalidState, "This is already a proforma invoice.");
        var request = ToRequest(source);
        request.DocType = DocumentType.ProformaInvoice;
        request.Date = fy.Today();
        if (string.IsNullOrWhiteSpace(request.OtherReferences) && source.Number is not null)
            request.OtherReferences = "Our quotation " + source.Number;
        // DP-1: a proforma made by another user from someone's quotation is prepared by that user.
        if (OwnerOf(source) is { } maker && !string.Equals(maker, user.UserName, StringComparison.OrdinalIgnoreCase))
            request.PreparedBy = PreparedByFor(user);
        var dto = await CreateAsync(request, QuotationSource.Manual, user, ct, duplicatedFrom: source.Id);
        audit.Add(user.UserName, user.Machine, "ConvertedToProforma", "Quotation", dto.Id.ToString(), $"From {source.Number} to {dto.Number}");
        if (settings.Quotation.TrackOutcomes && source.Outcome == QuotationOutcome.Open)
        {
            // A proforma invoice means the order came: the quotation is won.
            source.Outcome = QuotationOutcome.Won;
            source.OutcomeBy = user.UserName;
            source.OutcomeUtc = clock.GetUtcNow().UtcDateTime;
        }
        await SaveAsync(ct);
        return dto;
    }

    public List<ValidationIssue> Validate(QuotationHeader q) => QuotationValidator.Validate(new ValidationInput(
        q.CustomerId,
        q.Buyer.Name,
        q.Date,
        fy.GetActive().Year,
        q.Lines.OrderBy(l => l.LineNo).Select(l => new ValidationLine(l.LineNo, l.ProductId, l.ItemName, l.Hsn, l.GstRate,
            l.Quantity, l.Unit, l.Rate, l.DiscountPercent)).ToList(),
        q.PackingForwarding,
        settings.Quotation.RequireHsn,
        q.Source == QuotationSource.Formater));

    // ------------------------------------------------------------------ mapping

    /// <summary>
    /// The PDF of a quotation that is not saved yet (Formater page: Preview), with a DRAFT watermark and the provisional number.
    /// Nothing is saved and no number is used.
    /// </summary>
    public async Task<byte[]> PreviewRequestPdfAsync(SaveQuotationRequest r, PdfQuotationRenderer pdf, UserContext user, CancellationToken ct)
    {
        var q = new QuotationHeader
        {
            Id = Guid.NewGuid(),
            DocType = r.DocType,
            Source = r.FromFormater ? QuotationSource.Formater : QuotationSource.Manual,
            Status = QuotationStatus.Draft,
            CreatedBy = user.UserName,
        };
        await ApplyAsync(q, r, isNew: true, ct, remember: false);
        await ApplyPrintChoicesAsync(q, user, ct);
        var provisional = (await numbering.PreviewAsync(db, fy.GetActive().Year, ct, q.DocType)).Number + " (provisional)";
        var layout = FixedLayout(q) ?? await LayoutOfAsync(user, ct);
        return pdf.RenderPreviewIn(layout, q, settings.Company, settings.Quotation, provisional, Stamp(user), MasterOf(q));
    }

    private async Task ApplyAsync(QuotationHeader q, SaveQuotationRequest r, bool isNew, CancellationToken ct, bool remember = true)
    {
        q.Date = r.Date == default ? fy.Today() : r.Date;
        q.PdfLayout = PdfLayouts.IsValid(r.PdfLayout) ? r.PdfLayout : null;
        q.ShowProductLinks = r.ShowProductLinks;
        q.BuyersReference = Trim(r.BuyersReference, 200);
        q.BuyersReferenceDate = r.BuyersReferenceDate;
        q.DispatchedThrough = Trim(r.DispatchedThrough, 200);
        q.PaymentTerms = Trim(r.PaymentTerms, 500);
        q.OtherReferences = Trim(r.OtherReferences, 500);
        q.Destination = Trim(r.Destination, 200);
        q.TermsOfDelivery = Trim(r.TermsOfDelivery, 500);
        q.DeliveryNote = Trim(r.DeliveryNote, 200);
        q.DispatchDocNo = Trim(r.DispatchDocNo, 200);
        q.DeliveryNoteDate = r.DeliveryNoteDate;
        q.Remarks = Trim(r.Remarks, 2000);
        q.TermsAndConditions = Trim(r.TermsAndConditions, 4000);
        // PV-1 (Round 50): Prepared by / Verified by are set by StampNamesAsync from who made and saved it, not from the PC.
        q.PackingForwardingPercent = r.PackingForwardingPercent is > 0 ? r.PackingForwardingPercent : null;
        q.PackingForwarding = r.PackingForwarding;
        q.SubtotalDiscountPercent = r.SubtotalDiscountPercent is > 0 ? Math.Min(r.SubtotalDiscountPercent.Value, 100m) : null;
        q.SubtotalDiscount = q.SubtotalDiscountPercent is null ? Math.Max(r.SubtotalDiscount, 0) : 0;
        if (r.GstByBuyer is { } byBuyer) q.GstByBuyer = byBuyer;
        // The GST presentation in force when the quotation is saved; reprints use the same, so totals never change.
        q.TaxPresentation = settings.Quotation.TaxPresentation;
        q.RoundOffTotal = settings.Quotation.RoundOffTotal;

        // Buyer: Tally is authoritative for GSTIN and state; name/address/contact may be edited.
        q.CustomerId = r.CustomerId;
        q.Buyer = ToSnapshot(r.Buyer);
        if (r.CustomerId is { } customerId)
        {
            var c = await db.Customers.AsNoTracking().FirstOrDefaultAsync(x => x.Id == customerId, ct)
                    ?? throw new QuotationException(400, ApiErrorCodes.Validation, "The selected customer no longer exists in Tally.");
            if (string.IsNullOrWhiteSpace(q.Buyer.Name)) q.Buyer.Name = c.MailingName.Length > 0 ? c.MailingName : c.Name;
            if (string.IsNullOrWhiteSpace(q.Buyer.Address)) q.Buyer.Address = c.Address;
            q.Buyer.Gstin = c.Gstin;
            q.Buyer.StateName = c.StateName;
            q.Buyer.StateCode = c.StateCode;
            if (string.IsNullOrWhiteSpace(q.Buyer.ContactPerson)) q.Buyer.ContactPerson = c.ContactPerson;
            if (string.IsNullOrWhiteSpace(q.Buyer.Phone)) q.Buyer.Phone = c.Mobile.Length > 0 ? c.Mobile : c.Phone;
            if (string.IsNullOrWhiteSpace(q.Buyer.Email)) q.Buyer.Email = c.Email;
        }
        else if (q.Buyer.StateCode.Length == 0)
        {
            // A typed customer (Formater page): the state from the GSTIN or the state name.
            q.Buyer.StateCode = Core.Gst.IndianStates.ResolveCode(q.Buyer.Gstin, q.Buyer.StateName);
        }
        q.ConsigneeSameAsBuyer = r.ConsigneeSameAsBuyer;
        q.Consignee = r.ConsigneeSameAsBuyer ? Copy(q.Buyer) : ToSnapshot(r.Consignee);
        if (!r.ConsigneeSameAsBuyer && q.Consignee.StateCode.Length == 0)
        {
            q.Consignee.StateCode = Core.Gst.IndianStates.ResolveCode(q.Consignee.Gstin, q.Consignee.StateName);
        }

        // Lines: product identity and tax data from Tally; quantity, rate override, discount, description from the user.
        var previous = q.Lines.ToDictionary(l => l.LineNo);
        var productIds = r.Lines.Where(l => l.ProductId is not null).Select(l => l.ProductId!.Value).Distinct().ToList();
        var products = await db.Products.AsNoTracking().Where(p => productIds.Contains(p.Id)).ToDictionaryAsync(p => p.Id, ct);
        var lines = new List<QuotationLine>();
        var lineNo = 0;
        foreach (var rl in r.Lines)
        {
            lineNo++;
            var line = new QuotationLine
            {
                LineNo = lineNo,
                ProductId = rl.ProductId,
                Description = Trim(rl.Description, 2000),
                DueOn = Trim(rl.DueOn, 50),
                Quantity = rl.Quantity,
                DiscountPercent = rl.DiscountPercent,
                Rate = rl.Rate,
                ItemName = Trim(rl.ItemName, 300),
                PartNumber = Trim(rl.PartNumber, 100),
                Hsn = Trim(rl.Hsn, 10),
                GstRate = rl.GstRate,
                Unit = Trim(rl.Unit, 20),
            };
            if (rl.ProductId is { } pid)
            {
                if (!products.TryGetValue(pid, out var p))
                {
                    throw new QuotationException(400, ApiErrorCodes.Validation, $"Line {lineNo}: the selected product no longer exists in Tally.");
                }
                line.ItemName = p.Name;
                line.PartNumber = p.PartNumber;
                if (p.Hsn.Length > 0) line.Hsn = p.Hsn;
                if (p.GstRate is not null) line.GstRate = p.GstRate;
                if (p.Unit.Length > 0) line.Unit = p.Unit;

                var old = previous.Values.FirstOrDefault(o => o.ProductId == pid && o.LineNo == lineNo)
                          ?? previous.Values.FirstOrDefault(o => o.ProductId == pid);
                line.TallyRate = rl.TallyRate is not null && old?.TallyRate == rl.TallyRate
                    ? rl.TallyRate
                    : SuggestedRate(p, q.Date);
                if (line.Rate < 0) line.Rate = line.TallyRate ?? 0; // "use Tally rate" marker
            }
            lines.Add(line);
        }
        if (!isNew)
        {
            db.QuotationLines.RemoveRange(q.Lines);
        }
        q.Lines = lines;
        Recalculate(q);
        if (remember) await RememberDescriptionsAsync(lines, ct);
    }

    /// <summary>
    /// The description typed for an item is offered the next time the item is picked (H1). Only non-empty descriptions of
    /// items with a part number are remembered (an item without one is often a general item described differently each
    /// time); nothing is written to Tally.
    /// </summary>
    private async Task RememberDescriptionsAsync(List<QuotationLine> lines, CancellationToken ct)
    {
        // Round 38 (DM-1): delivery lines typed inside a description are never remembered.
        var latest = lines.Where(l => l.ProductId is not null && DeliveryText.WithoutDeliveryLines(l.Description).Length > 0)
            .GroupBy(l => l.ProductId!.Value).ToDictionary(g => g.Key, g => DeliveryText.WithoutDeliveryLines(g.OrderBy(l => l.LineNo).Last().Description));
        if (latest.Count == 0) return;
        var ids = latest.Keys.ToList();
        var remembered = new Dictionary<int, string>();
        foreach (var p in await db.Products.Where(p => ids.Contains(p.Id)).ToListAsync(ct))
        {
            if (string.IsNullOrWhiteSpace(p.PartNumber)) continue;
            if (p.LastDescription != latest[p.Id]) p.LastDescription = latest[p.Id];
            remembered[p.Id] = latest[p.Id];
        }
        if (remembered.Count > 0) catalog.Remember(remembered);
    }

    /// <summary>The calculation input of a saved quotation: its own GST presentation, round off and "Without GST".</summary>
    public static CalcInput CalcInputOf(QuotationHeader q, string companyStateCode, bool usePercent = true)
    {
        // The buyer's state or the ship-to state, as chosen on the quotation (older quotations: the ship-to state)
        var placeOfSupply = PlaceOfSupply.Code(q.Buyer.StateCode, q.Consignee.StateCode, q.GstByBuyer);
        var interState = PlaceOfSupply.IsInterState(companyStateCode, placeOfSupply);
        return new CalcInput(
            q.Lines.OrderBy(l => l.LineNo).Select(l => new CalcLine(l.Quantity, l.Rate, l.DiscountPercent, l.GstRate ?? 0, l.Unit)).ToList(),
            q.PackingForwarding, usePercent ? q.PackingForwardingPercent : null, q.TaxPresentation, q.RoundOffTotal, interState, q.WithoutGst,
            q.SubtotalDiscount, usePercent ? q.SubtotalDiscountPercent : null);
    }

    /// <summary>
    /// Users who are not administrators may change a quotation only for <see cref="QuotationSettings.UserEditDays"/>
    /// days after it was first saved (counted in office days); administrators always.
    /// </summary>
    private void EnsureEditable(QuotationHeader q, UserContext user)
    {
        if (user.IsAdmin) return;
        var until = EditableUntil(q);
        if (DateOnly.FromDateTime(clock.GetLocalNow().DateTime) > until)
        {
            throw new QuotationException(403, ApiErrorCodes.Locked,
                $"{q.Number ?? "This quotation"} is locked: it was made more than {settings.Quotation.UserEditDays} days ago " +
                $"(editable until {until:dd-MMM-yyyy}). Ask an administrator to change it, or use Duplicate.");
        }
    }

    public DateOnly EditableUntil(QuotationHeader q)
    {
        var created = TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(q.CreatedUtc, DateTimeKind.Utc), clock.LocalTimeZone);
        return DateOnly.FromDateTime(created).AddDays(Math.Max(settings.Quotation.UserEditDays, 0));
    }

    private void Recalculate(QuotationHeader q)
    {
        var qs = settings.Quotation;
        var result = QuotationCalculator.Calculate(CalcInputOf(q, settings.Company.StateCode));
        var ordered = q.Lines.OrderBy(l => l.LineNo).ToList();
        for (var i = 0; i < ordered.Count; i++) ordered[i].Amount = result.LineAmounts[i];
        q.Subtotal = result.Subtotal;
        q.PackingForwarding = result.PackingForwarding;
        q.SubtotalDiscount = result.SubtotalDiscount;
        q.TaxTotal = result.TaxTotal;
        q.RoundOff = result.RoundOff;
        q.GrandTotal = result.GrandTotal;
        q.TotalQuantity = result.TotalQuantity;
        q.AmountInWords = WordsOf(q, result.GrandTotal, qs.CurrencyWordsPrefix);
    }

    /// <summary>"INR … paise Only", or for a USD quotation "USD Three Hundred Seventy and Fifty Five Cents Only".</summary>
    public static string WordsOf(QuotationHeader q, decimal amount, string rupeePrefix) =>
        q.Currency == Currencies.Usd ? IndianFormat.DollarsInWords(amount) : IndianFormat.AmountInWords(amount, rupeePrefix);

    /// <summary>Re-applies Tally's current HSN/GST/unit and detects Tally rate changes on non-overridden lines.</summary>
    private async Task<(List<string> RateChanges, List<string> Deleted)> RefreshFromTallyAsync(QuotationHeader q, CancellationToken ct)
    {
        var changes = new List<string>();
        var deleted = new List<string>();
        var ids = q.Lines.Where(l => l.ProductId is not null).Select(l => l.ProductId!.Value).ToList();
        var products = await db.Products.AsNoTracking().Where(p => ids.Contains(p.Id)).ToDictionaryAsync(p => p.Id, ct);
        foreach (var line in q.Lines.Where(l => l.ProductId is not null))
        {
            if (!products.TryGetValue(line.ProductId!.Value, out var p)) continue;
            if (p.IsDeleted)
            {
                // BX-16: told once on approval, never a reason to approve again
                deleted.Add($"Line {line.LineNo}: {p.Name} is no longer in Tally (approved with its saved rate).");
                continue;
            }
            if (p.Hsn.Length > 0) line.Hsn = p.Hsn;
            if (p.GstRate is not null) line.GstRate = p.GstRate;
            if (p.Unit.Length > 0) line.Unit = p.Unit;
            var current = RateOn(p, q.Date);
            if (current is not null && line.TallyRate is not null && current != line.TallyRate)
            {
                var overridden = line.Rate != line.TallyRate;
                changes.Add($"Line {line.LineNo}: Tally rate for {p.Name} changed from {line.TallyRate:0.00} to {current:0.00}" +
                            (overridden ? $" (your rate {line.Rate:0.00} kept)." : "."));
                if (!overridden) line.Rate = current.Value;
                line.TallyRate = current;
            }
        }
        return (changes, deleted);
    }

    /// <summary>Rate offered for a new line: the Tally selling rate on the date, else the item's last quoted/sold rate.</summary>
    public decimal? SuggestedRate(Product p, DateOnly date) => RateOn(p, date) ?? p.LastRate;

    /// <summary>Tally selling rate applicable on <paramref name="date"/> (re-resolved from raw Tally data).</summary>
    public decimal? RateOn(Product p, DateOnly date)
    {
        if (p.TallyDataJson.Length == 0) return p.Rate;
        var data = JsonSerializer.Deserialize<ProductTallyData>(p.TallyDataJson, TallySyncService.Json);
        if (data is null) return p.Rate;
        var t = settings.Tally;
        return TallyRateResolver.Resolve(data.StandardPrices, data.PriceLevels, t.RateSource, t.PriceLevel, date).Rate;
    }

    private FinancialYear RequireActiveYear(DateOnly date)
    {
        var active = fy.GetActive().Year;
        if (!active.Contains(date))
        {
            throw new QuotationException(400, ApiErrorCodes.Validation,
                $"The date {date:dd-MMM-yyyy} is outside the active financial year {active.Label}. " +
                "Change the date, or change the active period in Tally (or the override in Settings).");
        }
        return active;
    }

    private async Task SaveAsync(CancellationToken ct)
    {
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw new QuotationException(409, ApiErrorCodes.Concurrency, "The quotation was changed by someone else. Reload it and try again.");
        }
    }

    private static string FormatAge(TimeSpan age) =>
        age.TotalDays >= 1 ? $"{age.TotalDays:0} day(s)" : age.TotalHours >= 1 ? $"{age.TotalHours:0} hour(s)" : $"{age.TotalMinutes:0} minute(s)";

    private static string Trim(string? s, int max) => s is null ? "" : s.Trim() is var t && t.Length > max ? t[..max] : s.Trim();

    private static PartySnapshot ToSnapshot(PartyDto p) => new()
    {
        Name = Trim(p.Name, 300),
        Address = Trim(p.Address, 1000),
        Gstin = Trim(p.Gstin, 15).ToUpperInvariant(),
        StateName = Trim(p.StateName, 100),
        StateCode = Trim(p.StateCode, 2),
        ContactPerson = Trim(p.ContactPerson, 200),
        Phone = Trim(p.Phone, 100),
        Email = Trim(p.Email, 200),
    };

    private static PartySnapshot Copy(PartySnapshot p) => new()
    {
        Name = p.Name, Address = p.Address, Gstin = p.Gstin, StateName = p.StateName, StateCode = p.StateCode,
        ContactPerson = p.ContactPerson, Phone = p.Phone, Email = p.Email,
    };

    public static PartyDto ToDto(PartySnapshot p) => new()
    {
        Name = p.Name, Address = p.Address, Gstin = p.Gstin, StateName = p.StateName, StateCode = p.StateCode,
        ContactPerson = p.ContactPerson, Phone = p.Phone, Email = p.Email,
    };

    public static SaveQuotationRequest ToRequest(QuotationHeader q) => new()
    {
        Revision = q.Revision,
        Date = q.Date,
        CustomerId = q.CustomerId,
        Buyer = ToDto(q.Buyer),
        Consignee = ToDto(q.Consignee),
        ConsigneeSameAsBuyer = q.ConsigneeSameAsBuyer,
        BuyersReference = q.BuyersReference,
        BuyersReferenceDate = q.BuyersReferenceDate,
        DispatchedThrough = q.DispatchedThrough,
        PaymentTerms = q.PaymentTerms,
        OtherReferences = q.OtherReferences,
        Destination = q.Destination,
        TermsOfDelivery = q.TermsOfDelivery,
        DocType = q.DocType,
        DeliveryNote = q.DeliveryNote,
        DispatchDocNo = q.DispatchDocNo,
        DeliveryNoteDate = q.DeliveryNoteDate,
        Remarks = q.Remarks,
        TermsAndConditions = q.TermsAndConditions,
        PackingForwarding = q.PackingForwarding,
        PackingForwardingPercent = q.PackingForwardingPercent,
        SubtotalDiscount = q.SubtotalDiscount,
        SubtotalDiscountPercent = q.SubtotalDiscountPercent,
        PreparedBy = q.PreparedBy,
        VerifiedBy = q.VerifiedBy,
        WithoutGst = q.WithoutGst,
        GstByBuyer = q.GstByBuyer,
        Currency = q.Currency,
        ExchangeRate = q.ExchangeRate,
        PdfLayout = q.PdfLayout,
        ShowProductLinks = q.ShowProductLinks,
        Lines = q.Lines.OrderBy(l => l.LineNo).Select(ToDto).ToList(),
    };

    public static QuotationLineDto ToDto(QuotationLine l) => new()
    {
        LineNo = l.LineNo, ProductId = l.ProductId, ItemName = l.ItemName, PartNumber = l.PartNumber, Description = l.Description, Hsn = l.Hsn,
        GstRate = l.GstRate, DueOn = l.DueOn, Quantity = l.Quantity, Unit = l.Unit, Rate = l.Rate, TallyRate = l.TallyRate,
        DiscountPercent = l.DiscountPercent, Amount = l.Amount,
    };

    /// <summary>Round 38 (PL-1): each line carries its item's product web page (for the 🔗 on the quotation page).</summary>
    private List<QuotationLineDto> WithLinks(List<QuotationLineDto> lines)
    {
        foreach (var l in lines) l.Link = links.For(l.ProductId);
        return lines;
    }

    /// <summary>
    /// PV-1 (Round 50): "Prepared by" is the display name of the user who made the quotation; "Verified by" the last OTHER
    /// user who changed and saved it (the maker editing their own quotation leaves it as it is). What the PC sends is not used.
    /// </summary>
    private async Task StampNamesAsync(QuotationHeader q, UserContext user, bool isNew, CancellationToken ct)
    {
        var maker = OwnerOf(q) ?? (string.Equals(user.UserName, GmailUserName, StringComparison.OrdinalIgnoreCase) ? null : user.UserName);
        q.PreparedBy = maker is null ? "" : Trim(await DisplayNameAsync(maker, ct), 100);
        if (isNew) q.VerifiedBy = "";
        else if (maker is not null && !string.Equals(maker, user.UserName, StringComparison.OrdinalIgnoreCase))
            q.VerifiedBy = Trim(await DisplayNameAsync(user.UserName, ct), 100);
        else if (maker is null) q.VerifiedBy = "";
    }

    private async Task<string> DisplayNameAsync(string userName, CancellationToken ct)
    {
        var name = await db.Users.AsNoTracking().Where(u => u.Username == userName).Select(u => u.DisplayName).FirstOrDefaultAsync(ct);
        return string.IsNullOrWhiteSpace(name) ? userName : name.Trim();
    }

    /// <summary>PV-1: the names for an existing quotation (one-time upgrade): maker, and the last saver when someone else.</summary>
    internal static (string Prepared, string Verified) NamesOf(QuotationHeader q, IReadOnlyDictionary<string, string> displayNames)
    {
        string Name(string user) => displayNames.TryGetValue(user.ToLowerInvariant(), out var d) && !string.IsNullOrWhiteSpace(d) ? d.Trim() : user;
        var maker = OwnerOf(q);
        if (maker is null) return ("", "");
        var verified = q.UpdatedBy is { Length: > 0 } by && !string.Equals(by, maker, StringComparison.OrdinalIgnoreCase)
                       && !string.Equals(by, GmailUserName, StringComparison.OrdinalIgnoreCase) ? Name(by) : "";
        return (Name(maker), verified);
    }

    public QuotationDto ToDto(QuotationHeader q)
    {
        var request = ToRequest(q);
        var qs = settings.Quotation;
        var calc = QuotationCalculator.Calculate(CalcInputOf(q, settings.Company.StateCode, usePercent: false));
        return new QuotationDto
        {
            Id = q.Id,
            Number = q.Number,
            DocType = q.DocType,
            FinancialYear = q.FinancialYearStart is { } s ? new FinancialYear(s, qs.FinancialYearStartMonth).Label : null,
            Date = q.Date,
            Status = q.Status,
            Source = q.Source,
            Revision = q.Revision,
            CustomerId = q.CustomerId,
            Buyer = request.Buyer,
            Consignee = request.Consignee,
            ConsigneeSameAsBuyer = q.ConsigneeSameAsBuyer,
            BuyersReference = q.BuyersReference,
            BuyersReferenceDate = q.BuyersReferenceDate,
            DispatchedThrough = q.DispatchedThrough,
            PaymentTerms = q.PaymentTerms,
            OtherReferences = q.OtherReferences,
            Destination = q.Destination,
            TermsOfDelivery = q.TermsOfDelivery,
            DeliveryNote = q.DeliveryNote,
            DispatchDocNo = q.DispatchDocNo,
            DeliveryNoteDate = q.DeliveryNoteDate,
            Remarks = q.Remarks,
            TermsAndConditions = q.TermsAndConditions,
            PackingForwarding = q.PackingForwarding,
            PackingForwardingPercent = q.PackingForwardingPercent,
            SubtotalDiscount = q.SubtotalDiscount,
            SubtotalDiscountPercent = q.SubtotalDiscountPercent,
            PreparedBy = q.PreparedBy,
            VerifiedBy = q.VerifiedBy,
            WithoutGst = q.WithoutGst,
            GstByBuyer = q.GstByBuyer,
            Currency = q.Currency,
            ExchangeRate = q.ExchangeRate,
            PdfLayout = q.PdfLayout,
            ShowProductLinks = q.ShowProductLinks,
            Lines = WithLinks(request.Lines),
            Subtotal = q.Subtotal,
            Taxes = calc.Taxes.Select(t => new TaxLineDto(t.Name, t.RatePercent, t.TaxableValue, t.Amount)).ToList(),
            TaxTotal = q.TaxTotal,
            RoundOff = q.RoundOff,
            GrandTotal = q.GrandTotal,
            TotalQuantity = q.TotalQuantity,
            TotalQuantityUnit = calc.TotalQuantityUnit,
            AmountInWords = q.AmountInWords,
            HasPdf = q.PdfPath is not null,
            PdfError = q.PdfError,
            DataFreshnessWarning = q.DataFreshnessWarning,
            DuplicatedFromId = q.DuplicatedFromId,
            SourceEmailId = q.SourceEmailId,
            CreatedBy = q.CreatedBy,
            CreatedUtc = q.CreatedUtc,
            UpdatedBy = q.UpdatedBy,
            UpdatedUtc = q.UpdatedUtc,
            ApprovedBy = q.ApprovedBy,
            ApprovedUtc = q.ApprovedUtc,
            CancelledBy = q.CancelledBy,
            CancelledUtc = q.CancelledUtc,
            EverApproved = q.EverApproved,
            Owner = OwnerOf(q),
            EditableUntil = EditableUntil(q),
            Outcome = q.Outcome,
            LostReason = q.LostReason,
            FollowUpDate = q.FollowUpDate,
        };
    }
}
