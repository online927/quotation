using Quotation.Contracts;
using Quotation.Core.Domain;

namespace Quotation.Server.Infrastructure;

/// <summary>
/// Round 44 (RO-1): a view-only user may read everything but change nothing. Every request that would change something
/// (POST / PUT / PATCH / DELETE) is refused with 403, except signing in and out, their own password and My Settings, and
/// "who has this quotation open". The screens hide the buttons as well; this is the guard behind them.
/// </summary>
public sealed class ViewOnlyGuard(RequestDelegate next)
{
    private static readonly string[] Allowed =
    [
        "/api/auth/",
        "/api/me/preferences",
    ];

    public async Task InvokeAsync(HttpContext ctx)
    {
        if (IsRefused(ctx))
        {
            ctx.Response.StatusCode = StatusCodes.Status403Forbidden;
            await ctx.Response.WriteAsJsonAsync(new ApiError(UserRoles.ViewOnlyRefusal, null, ApiErrorCodes.Forbidden));
            return;
        }
        await next(ctx);
    }

    public static bool IsRefused(HttpContext ctx)
    {
        if (ctx.User.Identity?.IsAuthenticated != true || !ctx.User.IsInRole(nameof(UserRole.ViewOnly))) return false;
        var method = ctx.Request.Method;
        if (HttpMethods.IsGet(method) || HttpMethods.IsHead(method) || HttpMethods.IsOptions(method)) return false;
        var path = ctx.Request.Path.Value ?? "";
        if (Allowed.Any(a => path.StartsWith(a, StringComparison.OrdinalIgnoreCase))) return false;
        if (path.EndsWith("/presence", StringComparison.OrdinalIgnoreCase)) return false;
        // Searching invoices / exporting a list read only, even when sent as POST.
        if (path.StartsWith("/api/export/", StringComparison.OrdinalIgnoreCase)) return false;
        return true;
    }
}
