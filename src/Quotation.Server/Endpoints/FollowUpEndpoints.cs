using Quotation.Contracts;
using Quotation.Core.Domain;
using Quotation.Server.Services;

namespace Quotation.Server.Endpoints;

/// <summary>Round 44 (FU-1): the Follow-ups page (Day 1 / 3 / 5 after approval). Only this app's data; Tally is not touched.</summary>
public static class FollowUpEndpoints
{
    public static void MapFollowUpEndpoints(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/followups").RequireAuthorization();

        // Users see their own quotations; administrators everyone's (or their own with everyone=false).
        g.MapGet("/", (bool? everyone, FollowUpService svc, HttpContext ctx, CancellationToken ct) =>
        {
            var user = QuotationEndpoints.User(ctx);
            var all = (user.IsAdmin || user.IsViewOnly) && everyone != false;
            return QuotationEndpoints.Handle(() => svc.BoardAsync(all ? null : user.UserName, ct));
        });

        g.MapPost("/{id:guid}", (Guid id, FollowUpActionRequest r, FollowUpService svc, AuditService audit, HttpContext ctx, CancellationToken ct) =>
            QuotationEndpoints.Handle(async () =>
            {
                var user = QuotationEndpoints.User(ctx);
                await svc.LogAsync(id, r, user.UserName, ct);
                await audit.WriteAsync(user.UserName, user.Machine, "FollowUp", "Quotation", id.ToString(), r.Kind + (r.Step >= 0 ? $" (step {r.Step + 1})" : ""), ct: ct);
                return true;
            }));

        // Won / Lost from the Follow-ups page (works even when Won / Lost tracking is off).
        g.MapPost("/{id:guid}/outcome", (Guid id, SetOutcomeRequest r, QuotationService svc, HttpContext ctx, CancellationToken ct) =>
            QuotationEndpoints.Handle(() => svc.SetOutcomeAsync(id, r, QuotationEndpoints.User(ctx), ct, fromFollowUps: true)));
    }
}
