using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Quotation.Contracts;
using Quotation.Core.Domain;
using Quotation.Data;
using Quotation.Data.Entities;

namespace Quotation.Server.Services;

/// <summary>
/// Round 44 (FU-1): the Follow-ups page. Every approved quotation that is still open gets follow-up steps on Day 1 / 3 / 5
/// after approval (Settings → Follow-up rules). A step is done when marked done or when a WhatsApp, call or e-mail is
/// logged for it. Won / Lost / Cancelled quotations leave the list. Only this app's data is read; Tally is not touched.
/// </summary>
public sealed class FollowUpService(QuotationDbContext db, SettingsService settings, FinancialYearService fy, TimeProvider clock)
{
    public static readonly string[] Kinds = ["Done", "WhatsApp", "Call", "Email", "Reply", "Note", "Snooze"];
    /// <summary>Kinds that complete a step.</summary>
    private static readonly string[] Completing = ["Done", "WhatsApp", "Call", "Email"];
    /// <summary>Quotations approved within this many days are followed up (older open ones are long settled).</summary>
    public const int WindowDays = 120;

    public IReadOnlyList<int> Days()
    {
        var days = settings.Quotation.FollowUpSteps.Where(d => d is > 0 and <= 365).Distinct().OrderBy(d => d).Take(6).ToList();
        return days.Count > 0 ? days : [1, 3, 5];
    }

    public async Task<FollowUpBoardDto> BoardAsync(string? user, CancellationToken ct)
    {
        var today = fy.Today();
        var from = today.AddDays(-WindowDays);
        var days = Days();
        var company = settings.Company.CompanyName;
        var rows = await db.Quotations.AsNoTracking()
            .Where(q => q.DeletedUtc == null && q.DocType == DocumentType.Quotation && q.Number != null
                        && (q.Status == QuotationStatus.Approved || q.Status == QuotationStatus.Generated) && q.Date >= from)
            .Select(q => new
            {
                q.Id, q.Number, q.Date, q.ApprovedUtc, Customer = q.Buyer.Name, q.Buyer.ContactPerson, q.Buyer.Phone, q.Buyer.Email,
                q.GrandTotal, q.Owner, q.CreatedBy, q.Outcome, q.OutcomeUtc, q.FollowUpDate,
            })
            .ToListAsync(ct);
        if (user is not null) rows = rows.Where(r => string.Equals(r.Owner ?? r.CreatedBy, user, StringComparison.OrdinalIgnoreCase)).ToList();
        var ids = rows.Select(r => r.Id).ToList();
        var log = (await db.FollowUps.AsNoTracking().Where(f => ids.Contains(f.QuotationId)).ToListAsync(ct))
            .GroupBy(f => f.QuotationId).ToDictionary(g => g.Key, g => g.OrderBy(f => f.AtUtc).ToList());

        var items = new List<FollowUpItemDto>();
        var monthStart = new DateOnly(today.Year, today.Month, 1);
        int won = 0, replied = 0, reached3 = 0;
        decimal wonValue = 0;
        foreach (var r in rows)
        {
            var entries = log.GetValueOrDefault(r.Id) ?? [];
            if (r.Outcome == QuotationOutcome.Won && entries.Count > 0 && r.OutcomeUtc is { } wonAt
                && DateOnly.FromDateTime(wonAt.ToLocalTime()) >= monthStart)
            {
                won++;
                wonValue += r.GrandTotal;
            }
            if (r.Outcome != QuotationOutcome.Open) continue;
            var approved = r.ApprovedUtc is { } a ? DateOnly.FromDateTime(a.ToLocalTime()) : r.Date;
            var steps = days.Select((d, i) =>
            {
                var done = entries.LastOrDefault(e => e.Step == i && Completing.Contains(e.Kind));
                return new FollowUpStepDto(i, d, approved.AddDays(d), done is not null, done?.UserName, done?.AtUtc, done?.Kind);
            }).ToList();
            var current = steps.FindIndex(s => !s.Done);
            var snooze = entries.LastOrDefault(e => e.Kind == "Snooze")?.Until;
            if (snooze is { } until && until <= today) snooze = null;
            DateOnly? due = current >= 0 ? steps[current].Due : null;
            if (current < 0 && settings.Quotation.FollowUpRepeatDays > 0)
            {
                var last = entries.Where(e => Completing.Contains(e.Kind)).Max(e => (DateTime?)e.AtUtc);
                due = (last is { } l ? DateOnly.FromDateTime(l.ToLocalTime()) : steps[^1].Due).AddDays(settings.Quotation.FollowUpRepeatDays);
            }
            var state = snooze is not null ? "Snoozed"
                : due is null ? "Done"
                : due < today ? "Overdue"
                : due == today ? "DueToday"
                : "Upcoming";
            if (approved.AddDays(3) <= today)
            {
                reached3++;
                if (entries.Any(e => e.Kind == "Reply" && DateOnly.FromDateTime(e.AtUtc.ToLocalTime()) <= approved.AddDays(3))) replied++;
            }
            var lastNote = entries.LastOrDefault(e => e.Note.Length > 0 && e.Kind != "Snooze")?.Note ?? "";
            var stepIndex = current >= 0 ? current : days.Count - 1;
            var message = Message(stepIndex, r.ContactPerson, r.Number!, r.Date, r.GrandTotal, company);
            items.Add(new FollowUpItemDto(r.Id, r.Number!, r.Date, approved, r.Customer, r.ContactPerson, r.Phone, r.Email, r.GrandTotal,
                r.Owner ?? r.CreatedBy, steps, current, due, state, due is { } d && d < today ? today.DayNumber - d.DayNumber : 0, snooze, lastNote,
                entries.Select(e => new FollowUpLogDto(e.Step, e.Kind, e.Note, e.Until, e.UserName, e.AtUtc)).ToList(), message));
        }
        var overdue = items.Where(i => i.State == "Overdue").ToList();
        var dueToday = items.Where(i => i.State == "DueToday").ToList();
        var week = items.Where(i => i.DueDate is { } d && d >= today && d <= today.AddDays(7) && i.State != "Snoozed").ToList();
        var dueDays = string.Join(" · ", dueToday.GroupBy(i => i.CurrentStep >= 0 ? days[i.CurrentStep] : 0).OrderBy(g => g.Key)
            .Select(g => $"{g.Count()} × Day {g.Key}"));
        return new FollowUpBoardDto(overdue.Count, overdue.Sum(i => i.Value), dueToday.Count, dueDays, week.Count, week.Sum(i => i.Value),
            won, wonValue, reached3 == 0 ? 0 : (int)Math.Round(100.0 * replied / reached3),
            items.OrderBy(i => i.State switch { "Overdue" => 0, "DueToday" => 1, "Upcoming" => 2, "Snoozed" => 3, _ => 4 })
                .ThenBy(i => i.DueDate ?? DateOnly.MaxValue).ToList(), days);
    }

    /// <summary>The message for a step, with {contact} {number} {date} {amount} {company} filled in.</summary>
    public string Message(int step, string contact, string number, DateOnly date, decimal amount, string company)
    {
        var texts = settings.Quotation.FollowUpTexts;
        var text = texts.Count == 0 ? "" : texts[Math.Clamp(step, 0, texts.Count - 1)];
        return text.Replace("{contact}", contact.Length > 0 ? contact : "Sir", StringComparison.OrdinalIgnoreCase)
            .Replace("{number}", number, StringComparison.OrdinalIgnoreCase)
            .Replace("{date}", date.ToString("dd-MMM-yyyy", CultureInfo.InvariantCulture), StringComparison.OrdinalIgnoreCase)
            .Replace("{amount}", "₹ " + amount.ToString("N2", CultureInfo.GetCultureInfo("en-IN")), StringComparison.OrdinalIgnoreCase)
            .Replace("{company}", company, StringComparison.OrdinalIgnoreCase);
    }

    public async Task LogAsync(Guid id, FollowUpActionRequest r, string user, CancellationToken ct)
    {
        if (!Kinds.Contains(r.Kind)) throw new QuotationException(400, ApiErrorCodes.Validation, "Unknown follow-up action.");
        var q = await db.Quotations.FirstOrDefaultAsync(x => x.Id == id && x.DeletedUtc == null, ct)
                ?? throw new QuotationException(404, ApiErrorCodes.InvalidState, "This quotation is not there any more.");
        var note = (r.Note ?? "").Trim();
        if (note.Length > 500) note = note[..500];
        DateOnly? until = null;
        if (r.Kind == "Snooze")
        {
            until = r.Until ?? fy.Today().AddDays(1);
            if (until <= fy.Today()) throw new QuotationException(400, ApiErrorCodes.Validation, "Pick a day after today.");
            q.FollowUpDate = until; // a picked date is a snooze (the old follow-up date keeps working)
        }
        db.FollowUps.Add(new FollowUpEntry
        {
            QuotationId = id, Step = r.Kind is "Reply" or "Note" or "Snooze" ? -1 : r.Step, Kind = r.Kind, Note = note, Until = until,
            UserName = user, AtUtc = clock.GetUtcNow().UtcDateTime,
        });
        await db.SaveChangesAsync(ct);
    }
}
