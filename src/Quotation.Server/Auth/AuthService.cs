using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Quotation.Contracts;
using Quotation.Core.Domain;
using Quotation.Data;
using Quotation.Data.Entities;

namespace Quotation.Server.Auth;

public sealed class AuthService(QuotationDbContext db, IOptions<ServerOptions> options, TimeProvider clock)
{
    public async Task<LoginResponse?> LoginAsync(LoginRequest request, string machine, CancellationToken ct)
    {
        var user = await db.Users.FirstOrDefaultAsync(u => u.Username == request.Username.Trim(), ct);
        if (user is null || !user.IsActive || !PasswordHasher.Verify(request.Password, user.PasswordHash))
        {
            return null;
        }

        var now = clock.GetUtcNow().UtcDateTime;
        var token = PasswordHasher.NewToken();
        var session = new ApiSession
        {
            UserId = user.Id,
            TokenHash = PasswordHasher.HashToken(token),
            ClientMachine = request.ClientMachine ?? machine,
            CreatedUtc = now,
            LastSeenUtc = now,
            ExpiresUtc = now.AddHours(options.Value.SessionHours),
        };
        user.LastLoginUtc = now;
        db.ApiSessions.Add(session);

        // Housekeeping: drop expired sessions.
        await db.ApiSessions.Where(s => s.ExpiresUtc < now).ExecuteDeleteAsync(ct);
        await db.SaveChangesAsync(ct);
        return new LoginResponse(token, session.ExpiresUtc, Me(user));
    }

    public async Task LogoutAsync(string token, CancellationToken ct)
    {
        var hash = PasswordHasher.HashToken(token);
        await db.ApiSessions.Where(s => s.TokenHash == hash).ExecuteDeleteAsync(ct);
    }

    public const string OnlyOneAdmin = "There is only one administrator. Other users are Standard users.";

    public async Task EnsureBootstrapAdminAsync(CancellationToken ct)
    {
        if (await db.Users.AnyAsync(ct))
        {
            await KeepOneAdminAsync(ct);
            return;
        }
        db.Users.Add(new AppUser
        {
            Username = "admin",
            DisplayName = "Administrator",
            PasswordHash = PasswordHasher.Hash(options.Value.BootstrapAdminPassword),
            Role = UserRole.Admin,
            MustChangePassword = true,
            CreatedUtc = clock.GetUtcNow().UtcDateTime,
        });
        await db.SaveChangesAsync(ct);
    }

    /// <summary>
    /// One administrator: "admin" (or the first administrator when there is no "admin"). Any other administrator, from
    /// before there was this rule, becomes a Standard user.
    /// </summary>
    public async Task KeepOneAdminAsync(CancellationToken ct)
    {
        var admins = await db.Users.Where(u => u.Role == UserRole.Admin).OrderBy(u => u.Id).ToListAsync(ct);
        if (admins.Count <= 1) return;
        var keep = admins.FirstOrDefault(u => u.Username == "admin" && u.IsActive)
                   ?? admins.FirstOrDefault(u => u.IsActive) ?? admins[0];
        foreach (var u in admins.Where(u => u != keep)) u.Role = UserRole.User;
        await db.SaveChangesAsync(ct);
    }

    /// <summary>The signed-in user, saying whether they make quotations (administrators do not).</summary>
    public UserDto Me(AppUser u) => ToDto(u) with
    {
        MakesDocuments = u.Role == UserRole.User || (u.Role == UserRole.Admin && options.Value.AdministratorsMakeDocuments),
    };

    public static UserDto ToDto(AppUser u) => new(u.Id, u.Username, u.DisplayName, u.Role, u.IsActive, u.MustChangePassword, u.WithoutGstNext,
        AppTheme.Normalize(u.Theme), PdfLayouts.IsValid(u.PdfLayout) ? u.PdfLayout : null,
        AppDisplay.IsValidTextSize(u.TextSize) ? u.TextSize : AppDisplay.Normal,
        AppDisplay.IsValidSpacing(u.Spacing) ? u.Spacing : AppDisplay.Comfortable, u.ReduceMotion,
        PdfFileOrders.IsValid(u.PdfFileOrder) ? u.PdfFileOrder : PdfFileOrders.NumberFirst, u.HasSealImage, u.SealPinHash is not null,
        u.OpenPdfAfterSave, u.UsdNext, u.UsdRate, u.ProductLinksOnPdf, u.AttachCatalogues, u.SealSimple, u.MiddleClickApproves);

    /// <summary>
    /// Administrator edits a user. The login name must stay unique; an administrator cannot deactivate themselves or
    /// remove their own admin role, and the last active administrator cannot be removed. Existing quotations and
    /// the history keep the name that was used at the time.
    /// </summary>
    public async Task<(AppUser? User, string? Error)> UpdateUserAsync(int id, UpdateUserRequest request, string actingUser, CancellationToken ct)
    {
        var user = await db.Users.FirstOrDefaultAsync(u => u.Id == id, ct);
        if (user is null) return (null, "User not found.");
        var username = request.Username.Trim();
        if (username.Length == 0) return (null, "The login name is required.");
        if (username.Any(char.IsWhiteSpace)) return (null, "The login name cannot contain spaces.");
        if (await db.Users.AnyAsync(u => u.Id != id && u.Username == username, ct)) return (null, $"Login name '{username}' is already used.");
        // BX-12 (Round 48): "test" opens the preview on the sign-in screen, so nobody can be renamed to it either.
        if (string.Equals(username, "test", StringComparison.OrdinalIgnoreCase) && !string.Equals(user.Username, username, StringComparison.OrdinalIgnoreCase))
            return (null, ReservedTest);
        var renamed = !string.Equals(user.Username, username, StringComparison.Ordinal);
        if (renamed && !string.Equals(user.Username, username, StringComparison.OrdinalIgnoreCase) && await OwnsWorkAsync(username, ct))
            return (null, NameStillOwns(username));
        var self = string.Equals(user.Username, actingUser, StringComparison.OrdinalIgnoreCase);
        if (self && !request.IsActive) return (null, "You cannot deactivate your own account.");
        if (self && request.Role != UserRole.Admin) return (null, "You cannot remove your own administrator role.");
        if (request.Role == UserRole.Admin && user.Role != UserRole.Admin) return (null, OnlyOneAdmin);
        var losesAdmin = user.Role == UserRole.Admin && user.IsActive && (request.Role != UserRole.Admin || !request.IsActive);
        if (losesAdmin && !await db.Users.AnyAsync(u => u.Id != id && u.Role == UserRole.Admin && u.IsActive, ct))
            return (null, "At least one active administrator is needed.");

        var oldName = user.Username;
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        user.Username = username;
        user.DisplayName = string.IsNullOrWhiteSpace(request.DisplayName) ? username : request.DisplayName.Trim();
        user.Role = request.Role;
        user.IsActive = request.IsActive;
        if (!user.IsActive) await db.ApiSessions.Where(s => s.UserId == id).ExecuteDeleteAsync(ct);
        await db.SaveChangesAsync(ct);
        if (renamed) await MoveWorkAsync(oldName, username, ct);
        await tx.CommitAsync(ct);
        return (user, null);
    }

    public const string ReservedTest = "The name \"test\" is kept for the preview on the sign-in screen. Choose another name.";

    public static string NameStillOwns(string name) =>
        $"The name '{name}' still belongs to the quotations of a deleted user. Choose another name.";

    /// <summary>BX-3: quotations, follow-ups or notes still carry this name (of a deleted user).</summary>
    public async Task<bool> OwnsWorkAsync(string name, CancellationToken ct) =>
        await db.Quotations.IgnoreQueryFilters().AnyAsync(q => q.Owner == name || q.CreatedBy == name, ct);

    /// <summary>
    /// BX-3 (Round 48): a renamed user keeps their work: their quotations (owner, made / changed / approved by …), AI requests,
    /// follow-ups and notes move to the new name. The audit log keeps the old name (it is the history).
    /// </summary>
    private async Task MoveWorkAsync(string from, string to, CancellationToken ct)
    {
        var q = db.Quotations.IgnoreQueryFilters();
        await q.Where(x => x.Owner == from).ExecuteUpdateAsync(u => u.SetProperty(x => x.Owner, to), ct);
        await q.Where(x => x.CreatedBy == from).ExecuteUpdateAsync(u => u.SetProperty(x => x.CreatedBy, to), ct);
        await q.Where(x => x.UpdatedBy == from).ExecuteUpdateAsync(u => u.SetProperty(x => x.UpdatedBy, to), ct);
        await q.Where(x => x.ApprovedBy == from).ExecuteUpdateAsync(u => u.SetProperty(x => x.ApprovedBy, to), ct);
        await q.Where(x => x.CancelledBy == from).ExecuteUpdateAsync(u => u.SetProperty(x => x.CancelledBy, to), ct);
        await q.Where(x => x.OutcomeBy == from).ExecuteUpdateAsync(u => u.SetProperty(x => x.OutcomeBy, to), ct);
        await q.Where(x => x.DeletedBy == from).ExecuteUpdateAsync(u => u.SetProperty(x => x.DeletedBy, to), ct);
        await db.AiRequests.Where(x => x.CreatedBy == from).ExecuteUpdateAsync(u => u.SetProperty(x => x.CreatedBy, to), ct);
        await db.AiRequests.Where(x => x.UpdatedBy == from).ExecuteUpdateAsync(u => u.SetProperty(x => x.UpdatedBy, to), ct);
        await db.FollowUps.Where(x => x.UserName == from).ExecuteUpdateAsync(u => u.SetProperty(x => x.UserName, to), ct);
        await db.QuotationNotes.Where(x => x.UserName == from).ExecuteUpdateAsync(u => u.SetProperty(x => x.UserName, to), ct);
    }

    /// <summary>
    /// Deletes a user: they are signed out on every PC and can no longer sign in. Their quotations and the history keep
    /// their name (quotations store the name, not the user). The administrator cannot be deleted (there is only one).
    /// </summary>
    public async Task<(AppUser? User, string? Error)> DeleteUserAsync(int id, string actingUser, CancellationToken ct)
    {
        var user = await db.Users.FirstOrDefaultAsync(u => u.Id == id, ct);
        if (user is null) return (null, "User not found.");
        if (string.Equals(user.Username, actingUser, StringComparison.OrdinalIgnoreCase)) return (null, "You cannot delete yourself.");
        if (user.Role == UserRole.Admin) return (null, "The administrator cannot be deleted.");
        await db.ApiSessions.Where(s => s.UserId == id).ExecuteDeleteAsync(ct);
        db.Users.Remove(user);
        await db.SaveChangesAsync(ct);
        return (user, null);
    }

    /// <summary>Sets a temporary password (changed at the next login) and logs the user out on every PC.</summary>
    public async Task ResetPasswordAsync(AppUser user, string password, CancellationToken ct)
    {
        user.PasswordHash = PasswordHasher.Hash(password);
        user.MustChangePassword = true;
        await db.ApiSessions.Where(s => s.UserId == user.Id).ExecuteDeleteAsync(ct);
        await db.SaveChangesAsync(ct);
    }

    /// <summary>
    /// Recovery on the server PC when no administrator can log in: sets the password of <paramref name="username"/>
    /// (default: "admin", or the first administrator), makes it an active administrator and logs it out everywhere.
    /// </summary>
    public async Task<string> RecoverAdminAsync(string password, string? username, CancellationToken ct)
    {
        var errors = ValidatePassword(password);
        if (errors.Count > 0) throw new InvalidOperationException(string.Join(" ", errors));
        var user = username is { Length: > 0 }
            ? await db.Users.FirstOrDefaultAsync(u => u.Username == username, ct)
            : await db.Users.FirstOrDefaultAsync(u => u.Username == "admin", ct)
              ?? await db.Users.Where(u => u.Role == UserRole.Admin).OrderBy(u => u.Id).FirstOrDefaultAsync(ct);
        if (user is null)
        {
            user = new AppUser { Username = username is { Length: > 0 } ? username : "admin", DisplayName = "Administrator", CreatedUtc = clock.GetUtcNow().UtcDateTime };
            db.Users.Add(user);
        }
        user.PasswordHash = PasswordHasher.Hash(password);
        user.Role = UserRole.Admin;
        user.IsActive = true;
        user.MustChangePassword = false;
        // Still one administrator: the recovered one.
        foreach (var other in await db.Users.Where(u => u.Role == UserRole.Admin && u.Id != user.Id).ToListAsync(ct)) other.Role = UserRole.User;
        await db.SaveChangesAsync(ct);
        await db.ApiSessions.Where(s => s.UserId == user.Id).ExecuteDeleteAsync(ct);
        return user.Username;
    }

    /// <summary>Shortest password allowed (4: easy to type in the office; a seal PIN is separate).</summary>
    public const int MinPasswordLength = 4;

    public static IReadOnlyList<string> ValidatePassword(string password)
    {
        var errors = new List<string>();
        if (string.IsNullOrEmpty(password) || password.Length < MinPasswordLength) errors.Add($"Password must be at least {MinPasswordLength} characters.");
        return errors;
    }
}
