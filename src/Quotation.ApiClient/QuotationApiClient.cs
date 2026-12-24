using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Quotation.Contracts;

namespace Quotation.ApiClient;

/// <summary>Error returned by the Quotation Server (validation, conflict, auth …).</summary>
public sealed class ApiException(HttpStatusCode status, string message, IReadOnlyList<string>? details = null, string? code = null)
    : Exception(message)
{
    public string? Code { get; } = code;
    public HttpStatusCode Status { get; } = status;
    public IReadOnlyList<string> Details { get; } = details ?? [];
    public bool IsUnauthorized => Status == HttpStatusCode.Unauthorized;
    public bool IsConnectionFailure => Status == 0;

    public string FullMessage => Details.Count == 0 ? Message : Message + Environment.NewLine + string.Join(Environment.NewLine, Details.Select(d => "• " + d));
}

/// <summary>Typed HTTP client for the Quotation Server REST API.</summary>
public partial class QuotationApiClient
{
    public static readonly JsonSerializerOptions JsonOptions = CreateJsonOptions();

    private readonly HttpClient _http;

    public QuotationApiClient(HttpClient http, string? clientMachine = null)
    {
        _http = http;
        _http.DefaultRequestHeaders.Remove("X-Client-Machine");
        _http.DefaultRequestHeaders.Add("X-Client-Machine", clientMachine ?? Environment.MachineName);
        // N11: the app's version, so the Health page can list the version seen on every PC.
        _http.DefaultRequestHeaders.Remove("X-Client-Version");
        var version = System.Reflection.Assembly.GetEntryAssembly()?.GetName().Version?.ToString(3);
        if (!string.IsNullOrEmpty(version)) _http.DefaultRequestHeaders.Add("X-Client-Version", version);
    }

    public static QuotationApiClient Create(string baseUrl, TimeSpan? timeout = null) =>
        new(new HttpClient(ServerConnection.CreateHandler()) { BaseAddress = new Uri(baseUrl.TrimEnd('/') + "/"), Timeout = timeout ?? TimeSpan.FromSeconds(60) });

    public Uri? BaseAddress => _http.BaseAddress;
    public string? Token { get; private set; }
    public UserDto? CurrentUser { get; private set; }

    /// <summary>Keeps the logged-in user's details current after they changed (e.g. "My settings").</summary>
    public void UpdateCurrentUser(UserDto user)
    {
        if (CurrentUser is null || CurrentUser.Id == user.Id) CurrentUser = user;
    }

    /// <summary>Raised when the server rejects the session (expired/revoked) so the UI can return to login.</summary>
    public event EventHandler? SessionExpired;

    public void SetToken(string? token)
    {
        Token = token;
        _http.DefaultRequestHeaders.Authorization = token is null ? null : new AuthenticationHeaderValue("Bearer", token);
    }

    // ---- System ----
    public Task<HealthDto> HealthAsync(CancellationToken ct = default) => GetAsync<HealthDto>("api/health", ct);

    public async Task<LoginResponse> LoginAsync(string username, string password, CancellationToken ct = default)
    {
        var result = await PostAsync<LoginResponse>("api/auth/login", new LoginRequest(username, password, Environment.MachineName), ct);
        SetToken(result.Token);
        CurrentUser = result.User;
        return result;
    }

    public async Task LogoutAsync(CancellationToken ct = default)
    {
        try { await SendAsync(HttpMethod.Post, "api/auth/logout", null, ct); }
        catch (ApiException) { /* best effort */ }
        SetToken(null);
        CurrentUser = null;
    }

    public Task ChangePasswordAsync(string current, string next, CancellationToken ct = default) =>
        SendAsync(HttpMethod.Post, "api/auth/change-password", new ChangePasswordRequest(current, next), ct);

    public Task<UserDto> MeAsync(CancellationToken ct = default) => GetAsync<UserDto>("api/auth/me", ct);
    public Task<List<UserDto>> UsersAsync(CancellationToken ct = default) => GetAsync<List<UserDto>>("api/users", ct);
    public Task<UserDto> CreateUserAsync(CreateUserRequest req, CancellationToken ct = default) => PostAsync<UserDto>("api/users", req, ct);

    /// <summary>Round 38 (PL-1): saves product web links (administrator); returns what matched.</summary>
    public Task<ProductLinksResultDto> LoadProductLinksAsync(IReadOnlyList<ProductLinkRowDto> rows, CancellationToken ct = default) =>
        PostAsync<ProductLinksResultDto>("api/products/links", rows, ct);
    public Task<UserDto> SetUserActiveAsync(int id, bool active, CancellationToken ct = default) =>
        PostAsync<UserDto>($"api/users/{id}/active/{active.ToString().ToLowerInvariant()}", null, ct);
    public Task ResetPasswordAsync(int id, string password, CancellationToken ct = default) =>
        SendAsync(HttpMethod.Post, $"api/users/{id}/reset-password", new CreateUserRequest("", "", password, default), ct);
    /// <summary>Deletes a user (administrators; not the administrator): their quotations keep their name.</summary>
    public Task DeleteUserAsync(int id, CancellationToken ct = default) => SendAsync(HttpMethod.Delete, $"api/users/{id}", null, ct);
    public Task<UserDto> UpdateUserAsync(int id, UpdateUserRequest req, CancellationToken ct = default) =>
        SendAsync<UserDto>(HttpMethod.Put, $"api/users/{id}", req, ct);
    /// <summary>Claude reads the enquiry in a photo (phone camera) into text for the message box.</summary>
    public async Task<string> ReadPhotoAsync(byte[] image, string mediaType = "image/jpeg", CancellationToken ct = default) =>
        (await PostAsync<ReadPhotoResponse>("api/ai/read-photo", new ReadPhotoRequest(Convert.ToBase64String(image), mediaType), ct)).Text;

    /// <summary>The items and customers this user starred.</summary>
    public Task<StarsDto> StarsAsync(CancellationToken ct = default) => GetAsync<StarsDto>("api/me/stars", ct);

    /// <summary>Stars or unstars an item ("product") or a customer ("customer").</summary>
    public Task<StarsDto> SetStarAsync(string kind, int id, bool on, CancellationToken ct = default) =>
        SendAsync<StarsDto>(HttpMethod.Put, "api/me/stars", new StarRequest(kind, id, on), ct);

    public Task<UserDto> SetMyPreferencesAsync(MyPreferencesDto prefs, CancellationToken ct = default) =>
        SendAsync<UserDto>(HttpMethod.Put, "api/me/preferences", prefs, ct);

    // Round 39 (Z8): internal notes on a quotation (never printed).
    public Task<List<QuotationNoteDto>> NotesAsync(Guid quotationId, CancellationToken ct = default) =>
        GetAsync<List<QuotationNoteDto>>($"api/quotations/{quotationId}/notes", ct);
    public Task<QuotationNoteDto> AddNoteAsync(Guid quotationId, string text, CancellationToken ct = default) =>
        PostAsync<QuotationNoteDto>($"api/quotations/{quotationId}/notes", new NoteTextRequest(text), ct);
    public Task<QuotationNoteDto> EditNoteAsync(int noteId, string text, CancellationToken ct = default) =>
        SendAsync<QuotationNoteDto>(HttpMethod.Put, $"api/notes/{noteId}", new NoteTextRequest(text), ct);
    public Task DeleteNoteAsync(int noteId, CancellationToken ct = default) => SendAsync(HttpMethod.Delete, $"api/notes/{noteId}", null, ct);

    // Personal seals (administrators set them for users; administrators do not seal).
    public Task<UserDto> UploadUserSealAsync(int userId, byte[] image, CancellationToken ct = default) =>
        SendAsync<UserDto>(HttpMethod.Put, $"api/users/{userId}/seal", image, ct);
    public Task SaveSealPositionAsync(SealPositionDto position, CancellationToken ct = default) =>
        SendAsync(HttpMethod.Put, "api/settings/seal/position", position, ct);
    public Task<byte[]> UserSealImageAsync(int userId, CancellationToken ct = default) => GetBytesAsync($"api/users/{userId}/seal", ct);
    public Task<UserDto> SetUserSealPinAsync(int userId, string pin, CancellationToken ct = default) =>
        SendAsync<UserDto>(HttpMethod.Put, $"api/users/{userId}/seal/pin", new SealPinRequest(pin), ct);
    public Task<UserDto> RemoveUserSealAsync(int userId, CancellationToken ct = default) =>
        SendAsync<UserDto>(HttpMethod.Delete, $"api/users/{userId}/seal", null, ct);
    /// <summary>A sample page with a seal (the user's, or any user's); size/position as given (unsaved values) or else as saved.</summary>
    public Task<byte[]> SealPreviewAsync(double? width = null, double? offsetX = null, double? offsetY = null, CancellationToken ct = default,
        int? userId = null, string? layout = null) =>
        GetBytesAsync("api/settings/seal/preview?x=1" + Q("userId", userId?.ToString()) + Q("layout", layout) +
                      Q("width", width?.ToString(System.Globalization.CultureInfo.InvariantCulture)) +
                      Q("offsetX", offsetX?.ToString(System.Globalization.CultureInfo.InvariantCulture)) +
                      Q("offsetY", offsetY?.ToString(System.Globalization.CultureInfo.InvariantCulture)), ct);
    /// <summary>The latest quotation (or a sample) printed with these quotation settings (heading, Party Details), not saved yet.</summary>
    public async Task<byte[]> PrintPreviewAsync(Quotation.Core.Domain.QuotationSettings settings, CancellationToken ct = default)
    {
        using var response = await SendRawAsync(HttpMethod.Post, "api/settings/print/preview", settings, ct);
        return await response.Content.ReadAsByteArrayAsync(ct);
    }

    public Task<DashboardDto> DashboardAsync(CancellationToken ct = default) => GetAsync<DashboardDto>("api/dashboard", ct);
    /// <summary>Round 41 (DB-1): the dashboard's numbers for "today", "week", "month" or "fy".</summary>
    public Task<DashboardStatsDto> DashboardStatsAsync(string period = "month", CancellationToken ct = default) =>
        GetAsync<DashboardStatsDto>($"api/dashboard/stats?period={Uri.EscapeDataString(period)}", ct);
    public Task<SystemStatusDto> StatusAsync(CancellationToken ct = default) => GetAsync<SystemStatusDto>("api/status", ct);
    /// <summary>Administrators: requests that took longer than a second (Diagnostics → Slow requests).</summary>
    public Task<List<SlowRequestDto>> SlowRequestsAsync(CancellationToken ct = default) => GetAsync<List<SlowRequestDto>>("api/diagnostics/slow", ct);

    /// <summary>
    /// Tells the server about a request that took long from click to answer, with the server's own time from the answer,
    /// so Diagnostics shows whether the network or the server was slow. Never fails the request itself.
    /// </summary>
    private void ReportIfSlow(HttpMethod method, string url, TimeSpan elapsed, HttpResponseMessage? response)
    {
        if (elapsed < SlowThreshold || url.StartsWith("api/diagnostics/slow", StringComparison.Ordinal) || CurrentUser is null) return;
        static string? Header(HttpResponseMessage? r, string name) =>
            r is not null && r.Headers.TryGetValues(name, out var v) ? v.FirstOrDefault() : null;
        double? serverMs = double.TryParse(Header(response, "X-Server-Ms"), System.Globalization.NumberStyles.Float,
            System.Globalization.CultureInfo.InvariantCulture, out var ms) ? ms : null;
        var path = "/" + url.Split('?')[0];
        var report = new SlowRequestReport(Header(response, "X-Request-Id"), $"{method.Method} {path}", Math.Round(elapsed.TotalMilliseconds),
            serverMs, Header(response, "X-Server-Busy"));
        _ = Task.Run(async () =>
        {
            try
            {
                using var r = await _http.PostAsJsonAsync("api/diagnostics/slow", report, JsonOptions);
            }
            catch (Exception)
            {
                // Reporting is best effort.
            }
        });
    }
    public Task<AllSettingsDto> SettingsAsync(CancellationToken ct = default) => GetAsync<AllSettingsDto>("api/settings", ct);
    public Task<AllSettingsDto> SaveSettingsAsync(AllSettingsDto dto, CancellationToken ct = default) =>
        SendAsync<AllSettingsDto>(HttpMethod.Put, "api/settings", dto, ct);
    public Task<List<AuditEntryDto>> AuditAsync(string? entityType = null, string? entityId = null, int take = 200, CancellationToken ct = default) =>
        GetAsync<List<AuditEntryDto>>($"api/audit?take={take}{Q("entityType", entityType)}{Q("entityId", entityId)}", ct);

    // ---- plumbing ----
    protected static string Q(string name, string? value) =>
        string.IsNullOrEmpty(value) ? "" : $"&{name}={Uri.EscapeDataString(value)}";

    protected Task<T> GetAsync<T>(string url, CancellationToken ct) => SendAsync<T>(HttpMethod.Get, url, null, ct);
    protected Task<T> PostAsync<T>(string url, object? body, CancellationToken ct) => SendAsync<T>(HttpMethod.Post, url, body, ct);

    protected async Task<T> SendAsync<T>(HttpMethod method, string url, object? body, CancellationToken ct)
    {
        using var response = await SendRawAsync(method, url, body, ct);
        return (await response.Content.ReadFromJsonAsync<T>(JsonOptions, ct))!;
    }

    protected async Task SendAsync(HttpMethod method, string url, object? body, CancellationToken ct)
    {
        using var response = await SendRawAsync(method, url, body, ct);
    }

    protected async Task<byte[]> GetBytesAsync(string url, CancellationToken ct)
    {
        using var response = await SendRawAsync(HttpMethod.Get, url, null, ct);
        return await response.Content.ReadAsByteArrayAsync(ct);
    }

    /// <summary>A request slower than this (click to answer) is reported to the server's slow-request list.</summary>
    public static readonly TimeSpan SlowThreshold = TimeSpan.FromSeconds(1);

    /// <summary>How long the last status check took, from request to answer: the status bar's speed check.</summary>
    public TimeSpan? LastStatusTime { get; private set; }

    protected async Task<HttpResponseMessage> SendRawAsync(HttpMethod method, string url, object? body, CancellationToken ct,
        HttpCompletionOption completion = HttpCompletionOption.ResponseContentRead)
    {
        using var request = new HttpRequestMessage(method, url);
        if (body is byte[] bytes) request.Content = new ByteArrayContent(bytes); // file upload (e.g. the seal image)
        else if (body is not null) request.Content = JsonContent.Create(body, body.GetType(), options: JsonOptions);
        HttpResponseMessage response;
        var watch = System.Diagnostics.Stopwatch.StartNew();
        try
        {
            response = await _http.SendAsync(request, completion, ct);
        }
        catch (HttpRequestException ex)
        {
            ReportIfSlow(method, url, watch.Elapsed, null);
            throw new ApiException(0, $"Cannot reach the Quotation Server at {_http.BaseAddress}. {ex.Message}");
        }
        catch (TaskCanceledException) when (!ct.IsCancellationRequested)
        {
            ReportIfSlow(method, url, watch.Elapsed, null);
            throw new ApiException(0, $"The Quotation Server at {_http.BaseAddress} did not respond in time.");
        }
        if (url == "api/status") LastStatusTime = watch.Elapsed;
        ReportIfSlow(method, url, watch.Elapsed, response);

        if (response.IsSuccessStatusCode) return response;

        using (response)
        {
            ApiError? error = null;
            try { error = await response.Content.ReadFromJsonAsync<ApiError>(JsonOptions, ct); }
            catch { /* non-JSON error body */ }
            if (response.StatusCode == HttpStatusCode.Unauthorized && url != "api/auth/login")
            {
                SessionExpired?.Invoke(this, EventArgs.Empty);
            }
            var message = error?.Error ?? response.StatusCode switch
            {
                HttpStatusCode.Unauthorized => "Your session has expired. Please log in again.",
                HttpStatusCode.Forbidden => "You do not have permission for this action.",
                HttpStatusCode.NotFound => "Not found.",
                _ => $"Server error ({(int)response.StatusCode}).",
            };
            throw new ApiException(response.StatusCode, message, error?.Details, error?.Code);
        }
    }

    private static JsonSerializerOptions CreateJsonOptions()
    {
        var o = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        o.Converters.Add(new JsonStringEnumConverter());
        return o;
    }
}

public partial class QuotationApiClient
{
    public Task<TallyTestResultDto> TestTallyAsync(CancellationToken ct = default) => PostAsync<TallyTestResultDto>("api/tally/test", null, ct);
    public Task<List<string>> TallyCompaniesAsync(CancellationToken ct = default) => GetAsync<List<string>>("api/tally/companies", ct);
}

public partial class QuotationApiClient
{
    /// <summary>Starts a sync. With wait=true the call returns when the sync has finished.</summary>
    /// <summary>Stops a running read of last rates (after the request in progress).</summary>
    public Task StopLastRatesAsync(CancellationToken ct = default) => SendAsync(HttpMethod.Post, "api/sync/lastrates/stop", null, ct);

    public async Task<SyncRunDto?> StartSyncAsync(Quotation.Core.Domain.SyncKind kind, bool wait = false, CancellationToken ct = default)
    {
        var url = $"api/sync/{kind.ToString().ToLowerInvariant()}{(wait ? "?wait=true" : "")}";
        if (wait) return await PostAsync<SyncRunDto>(url, null, ct);
        await SendAsync(HttpMethod.Post, url, null, ct);
        return null;
    }

    public Task<SyncStateDto> SyncStateAsync(CancellationToken ct = default) => GetAsync<SyncStateDto>("api/sync/state", ct);
    public Task<List<SyncRunDto>> SyncRunsAsync(int take = 50, CancellationToken ct = default) => GetAsync<List<SyncRunDto>>($"api/sync/runs?take={take}", ct);

    public async Task<string> TallySampleAsync(string type, string name, CancellationToken ct = default)
    {
        using var r = await SendRawAsync(HttpMethod.Get, $"api/sync/sample?type={Uri.EscapeDataString(type)}&name={Uri.EscapeDataString(name)}", null, ct);
        return await r.Content.ReadAsStringAsync(ct);
    }
}

public partial class QuotationApiClient
{
    /// <param name="includeHidden">Also items marked "Do Not Use" (DNU) in Tally (Products page only).</param>
    /// <param name="starredFirst">The user's starred items first (lists people pick from by hand; not for automatic matching).</param>
    public Task<List<ProductSearchHitDto>> SearchProductsAsync(string query, int limit = 20, CancellationToken ct = default, bool includeHidden = false,
        bool starredFirst = false) =>
        GetAsync<List<ProductSearchHitDto>>(
            $"api/products/search?limit={limit}{Q("q", query)}{(includeHidden ? "&includeHidden=true" : "")}{(starredFirst ? "&starredFirst=true" : "")}", ct);

    public Task<ProductDetailDto> ProductAsync(int id, CancellationToken ct = default) => GetAsync<ProductDetailDto>($"api/products/{id}", ct);

    /// <param name="starredFirst">The user's starred customers first (lists people pick from by hand; not for automatic matching).</param>
    public Task<List<CustomerSearchHitDto>> SearchCustomersAsync(string query, int limit = 20, CancellationToken ct = default, bool starredFirst = false) =>
        GetAsync<List<CustomerSearchHitDto>>($"api/customers/search?limit={limit}{Q("q", query)}{(starredFirst ? "&starredFirst=true" : "")}", ct);

    public Task<CustomerDetailDto> CustomerAsync(int id, CancellationToken ct = default) => GetAsync<CustomerDetailDto>($"api/customers/{id}", ct);

    /// <summary>Formater page: the Tally ledgers / items chosen for typed names (remembered for every PC).</summary>
    public Task<List<FormaterMatchDto>> FormaterMatchesAsync(CancellationToken ct = default) =>
        GetAsync<List<FormaterMatchDto>>("api/formater/matches", ct);

    public Task<FormaterMatchDto> RememberFormaterMatchAsync(FormaterMatchDto match, CancellationToken ct = default) =>
        SendAsync<FormaterMatchDto>(HttpMethod.Put, "api/formater/matches", match, ct);

    public Task ForgetFormaterMatchAsync(string kind, string typed, CancellationToken ct = default) =>
        SendAsync(HttpMethod.Delete, $"api/formater/matches?x=1{Q("kind", kind)}{Q("typed", typed)}", null, ct);
}

public partial class QuotationApiClient
{
    public Task<QuotationDto> CreateQuotationAsync(SaveQuotationRequest r, CancellationToken ct = default) => PostAsync<QuotationDto>("api/quotations", r, ct);
    public Task<QuotationDto> UpdateQuotationAsync(Guid id, SaveQuotationRequest r, CancellationToken ct = default) =>
        SendAsync<QuotationDto>(HttpMethod.Put, $"api/quotations/{id}", r, ct);
    public Task<QuotationDto> QuotationAsync(Guid id, CancellationToken ct = default) => GetAsync<QuotationDto>($"api/quotations/{id}", ct);
    public Task<QuotationDto> ApproveQuotationAsync(Guid id, bool overrideStaleData = false, int? revision = null, CancellationToken ct = default) =>
        PostAsync<QuotationDto>($"api/quotations/{id}/approve", new ApproveRequest(overrideStaleData, revision), ct);
    public Task<QuotationDto> CancelQuotationAsync(Guid id, CancellationToken ct = default) => PostAsync<QuotationDto>($"api/quotations/{id}/cancel", null, ct);
    public Task<QuotationDto> DuplicateQuotationAsync(Guid id, CancellationToken ct = default) => PostAsync<QuotationDto>($"api/quotations/{id}/duplicate", null, ct);
    public Task<QuotationDto> ConvertToProformaAsync(Guid id, CancellationToken ct = default) =>
        PostAsync<QuotationDto>($"api/quotations/{id}/convert-to-proforma", null, ct);
    public Task<QuotationDto> RegeneratePdfAsync(Guid id, CancellationToken ct = default) => PostAsync<QuotationDto>($"api/quotations/{id}/regenerate-pdf", null, ct);
    /// <summary>The PDF printed now, in the user's layout (My Settings) or in <paramref name="layout"/> (Tally / Zoho).</summary>
    /// <remarks>PO-1 (Round 55): <paramref name="forPrinter"/> = only the quotation's own pages (no catalogues).</remarks>
    public Task<byte[]> QuotationPdfAsync(Guid id, CancellationToken ct = default, string? layout = null, bool forPrinter = false) =>
        GetBytesAsync($"api/quotations/{id}/pdf?x=1" + Q("layout", layout) + (forPrinter ? "&datasheets=false" : ""), ct);
    public async Task<byte[]> SealedPdfAsync(Guid id, string pin, CancellationToken ct = default, string? layout = null, bool forPrinter = false)
    {
        using var response = await SendRawAsync(HttpMethod.Post, $"api/quotations/{id}/pdf/sealed?x=1" + Q("layout", layout) + (forPrinter ? "&datasheets=false" : ""),
            new SealedPdfRequest(pin), ct);
        return await response.Content.ReadAsByteArrayAsync(ct);
    }
    public Task DeleteQuotationAsync(Guid id, CancellationToken ct = default) => SendAsync(HttpMethod.Delete, $"api/quotations/{id}", null, ct);
    /// <summary>"I have this quotation open": returns the others who have it open too.</summary>
    public Task<List<PresenceDto>> QuotationPresenceAsync(Guid id, CancellationToken ct = default) =>
        SendAsync<List<PresenceDto>>(HttpMethod.Post, $"api/quotations/{id}/presence", null, ct);
    public Task LeaveQuotationAsync(Guid id, CancellationToken ct = default) => SendAsync(HttpMethod.Delete, $"api/quotations/{id}/presence", null, ct);
    public Task<List<DeletedQuotationDto>> DeletedQuotationsAsync(CancellationToken ct = default) =>
        GetAsync<List<DeletedQuotationDto>>("api/quotations/deleted", ct);
    public Task<RestoreResultDto> RestoreQuotationAsync(Guid id, CancellationToken ct = default) =>
        PostAsync<RestoreResultDto>($"api/quotations/deleted/{id}/restore", null, ct);
    public Task PurgeQuotationAsync(Guid id, CancellationToken ct = default) => SendAsync(HttpMethod.Delete, $"api/quotations/deleted/{id}", null, ct);
    public Task<List<ValidationErrorDto>> ValidateQuotationAsync(Guid id, CancellationToken ct = default) =>
        GetAsync<List<ValidationErrorDto>>($"api/quotations/{id}/validate", ct);
    public Task<NextNumberDto> NextNumberAsync(DateOnly? date = null, Quotation.Core.Domain.DocumentType type = Quotation.Core.Domain.DocumentType.Quotation,
        CancellationToken ct = default) =>
        GetAsync<NextNumberDto>($"api/quotations/next-number?type={type}{Q("date", date?.ToString("yyyy-MM-dd"))}", ct);

    public Task<List<QuotationSummaryDto>> QuotationsAsync(string? q = null, Quotation.Core.Domain.QuotationStatus? status = null,
        DateOnly? from = null, DateOnly? to = null, int? customerId = null, int take = 100, Quotation.Core.Domain.QuotationSource? source = null,
        Quotation.Core.Domain.DocumentType? type = null, CancellationToken ct = default,
        Quotation.Core.Domain.QuotationOutcome? outcome = null, bool followUpDue = false, int? sequence = null) =>
        GetAsync<List<QuotationSummaryDto>>($"api/quotations?take={take}{Q("q", q)}{Q("sequence", sequence?.ToString())}{Q("status", status?.ToString())}{Q("source", source?.ToString())}{Q("type", type?.ToString())}" +
                                            $"{Q("from", from?.ToString("yyyy-MM-dd"))}{Q("to", to?.ToString("yyyy-MM-dd"))}{Q("customerId", customerId?.ToString())}" +
                                            $"{Q("outcome", outcome?.ToString())}{(followUpDue ? "&followUpDue=true" : "")}", ct);

    /// <summary>SD-2 (Round 48): the shared spelling dictionary (an older server: null).</summary>
    public async Task<List<DictionaryWordDto>?> DictionaryAsync(CancellationToken ct = default)
    {
        try { return await GetAsync<List<DictionaryWordDto>>("api/dictionary", ct); }
        catch (ApiException ex) when (ex.Status is System.Net.HttpStatusCode.NotFound or System.Net.HttpStatusCode.MethodNotAllowed) { return null; }
    }
    public Task<int> AddDictionaryWordsAsync(IEnumerable<string> words, CancellationToken ct = default) =>
        PostAsync<int>("api/dictionary", new AddDictionaryWordsRequest(words.ToList()), ct);
    public Task RemoveDictionaryWordAsync(string word, CancellationToken ct = default) =>
        SendAsync(HttpMethod.Delete, "api/dictionary/" + Uri.EscapeDataString(word), null, ct);

    /// <summary>QH-1 (Round 48): the list's total and month counts (an older server: null).</summary>
    public async Task<QuotationStatsDto?> QuotationStatsAsync(string? q = null, DateOnly? from = null, DateOnly? to = null,
        Quotation.Core.Domain.DocumentType? type = null, Quotation.Core.Domain.QuotationOutcome? outcome = null, CancellationToken ct = default)
    {
        try
        {
            return await GetAsync<QuotationStatsDto>($"api/quotations/stats?x=1{Q("q", q)}{Q("type", type?.ToString())}" +
                $"{Q("from", from?.ToString("yyyy-MM-dd"))}{Q("to", to?.ToString("yyyy-MM-dd"))}{Q("outcome", outcome?.ToString())}", ct);
        }
        catch (ApiException ex) when (ex.Status is System.Net.HttpStatusCode.NotFound or System.Net.HttpStatusCode.MethodNotAllowed)
        {
            return null;
        }
    }

    /// <summary>QH-1: one page of a list (the next 300 when the end of the list is reached).</summary>
    public Task<List<QuotationSummaryDto>> QuotationsPageAsync(string? q, DateOnly? from, DateOnly? to, int skip, int take,
        Quotation.Core.Domain.DocumentType? type = null, Quotation.Core.Domain.QuotationOutcome? outcome = null, CancellationToken ct = default) =>
        GetAsync<List<QuotationSummaryDto>>($"api/quotations?take={take}&skip={skip}{Q("q", q)}{Q("type", type?.ToString())}" +
                                            $"{Q("from", from?.ToString("yyyy-MM-dd"))}{Q("to", to?.ToString("yyyy-MM-dd"))}{Q("outcome", outcome?.ToString())}", ct);

    public Task<QuotationDto> SetOutcomeAsync(Guid id, SetOutcomeRequest request, CancellationToken ct = default) =>
        SendAsync<QuotationDto>(HttpMethod.Put, $"api/quotations/{id}/outcome", request, ct);

    public Task<NumberSeriesDto> NumberSeriesAsync(int? financialYearStart = null,
        Quotation.Core.Domain.DocumentType type = Quotation.Core.Domain.DocumentType.Quotation, CancellationToken ct = default) =>
        GetAsync<NumberSeriesDto>($"api/numbering?type={type}{Q("financialYearStart", financialYearStart?.ToString())}", ct);
    public Task<NumberSeriesDto> SetNextSequenceAsync(int financialYearStart, int next,
        Quotation.Core.Domain.DocumentType type = Quotation.Core.Domain.DocumentType.Quotation, CancellationToken ct = default) =>
        SendAsync<NumberSeriesDto>(HttpMethod.Put, "api/numbering", new SetNextSequenceRequest(financialYearStart, next, type), ct);
}

public partial class QuotationApiClient
{
    public Task<byte[]> PreviewPdfAsync(Guid id, CancellationToken ct = default, bool forPrinter = false) =>
        GetBytesAsync($"api/quotations/{id}/preview" + (forPrinter ? "?datasheets=false" : ""), ct);

    /// <summary>The PDF of a quotation that is not saved yet (nothing is saved and no number is used).</summary>
    public async Task<byte[]> PreviewUnsavedPdfAsync(SaveQuotationRequest request, CancellationToken ct = default)
    {
        using var response = await SendRawAsync(HttpMethod.Post, "api/quotations/preview", request, ct);
        return await response.Content.ReadAsByteArrayAsync(ct);
    }

    /// <summary>FU-1: the Follow-ups page (users: their own; administrators: everyone unless <paramref name="everyone"/> is false).</summary>
    public Task<FollowUpBoardDto> FollowUpsAsync(bool everyone = true, CancellationToken ct = default) =>
        GetAsync<FollowUpBoardDto>($"api/followups/?everyone={(everyone ? "true" : "false")}", ct);

    /// <summary>FU-1: log a follow-up action (Done, WhatsApp, Call, Email, Reply, Note, Snooze).</summary>
    public Task<bool> FollowUpActionAsync(Guid id, FollowUpActionRequest request, CancellationToken ct = default) =>
        PostAsync<bool>($"api/followups/{id}", request, ct);

    /// <summary>FU-1: Won / Lost from the Follow-ups page.</summary>
    public Task<QuotationDto> FollowUpOutcomeAsync(Guid id, SetOutcomeRequest request, CancellationToken ct = default) =>
        PostAsync<QuotationDto>($"api/followups/{id}/outcome", request, ct);

    /// <summary>N7 (Ctrl+K): a few customers and quotations for the typed text, in one answer.</summary>
    public Task<FindResultDto> FindAsync(string query, CancellationToken ct = default) => GetAsync<FindResultDto>("api/find?x=1" + Q("q", query), ct);

    /// <summary>N11 (administrators): the Health page.</summary>
    public Task<HealthCheckDto> HealthCheckAsync(CancellationToken ct = default) => GetAsync<HealthCheckDto>("api/diagnostics/check", ct);

    /// <summary>N10: a list (its columns and rows) as an Excel file made by the server.</summary>
    public async Task<byte[]> ExportXlsxAsync(ExportRequest request, CancellationToken ct = default)
    {
        using var response = await SendRawAsync(HttpMethod.Post, "api/export/xlsx", request, ct);
        return await response.Content.ReadAsByteArrayAsync(ct);
    }
}

public partial class QuotationApiClient
{
    public Task<AiRequestDto> AnalyzeAsync(string text, CancellationToken ct = default) => PostAsync<AiRequestDto>("api/ai/analyze", new AnalyzeRequest(text), ct);
    public Task<List<AiRequestDto>> AiRequestsAsync(Quotation.Core.Domain.AiRequestStatus? status = null, int take = 100, CancellationToken ct = default) =>
        GetAsync<List<AiRequestDto>>($"api/ai/requests?take={take}{Q("status", status?.ToString())}", ct);
    public Task<AiRequestDto> AiRequestAsync(int id, CancellationToken ct = default) => GetAsync<AiRequestDto>($"api/ai/requests/{id}", ct);
    public Task<AiRequestDto> CreateDraftFromAiAsync(int id, CreateDraftFromAiRequest r, CancellationToken ct = default) =>
        PostAsync<AiRequestDto>($"api/ai/requests/{id}/create-draft", r, ct);
    public Task<AiRequestDto> DismissAiRequestAsync(int id, CancellationToken ct = default) => PostAsync<AiRequestDto>($"api/ai/requests/{id}/dismiss", null, ct);
}

public partial class QuotationApiClient
{
    public Task<GmailStatusDto> GmailStatusAsync(CancellationToken ct = default) => GetAsync<GmailStatusDto>("api/gmail/status", ct);
    public Task<List<EmailMessageDto>> GmailMessagesAsync(int take = 100, CancellationToken ct = default) => GetAsync<List<EmailMessageDto>>($"api/gmail/messages?take={take}", ct);
    public Task<GmailPollResultDto> GmailPollAsync(CancellationToken ct = default) => PostAsync<GmailPollResultDto>("api/gmail/poll", null, ct);
    public Task<GmailConnectStartResponse> GmailConnectStartAsync(string redirectUri, CancellationToken ct = default) =>
        PostAsync<GmailConnectStartResponse>("api/gmail/connect/start", new GmailConnectStartRequest(redirectUri), ct);
    public Task GmailConnectCompleteAsync(GmailConnectCompleteRequest r, CancellationToken ct = default) =>
        SendAsync(HttpMethod.Post, "api/gmail/connect/complete", r, ct);
    public Task GmailDisconnectAsync(CancellationToken ct = default) => SendAsync(HttpMethod.Post, "api/gmail/disconnect", null, ct);
}

public partial class QuotationApiClient
{
    public Task<RecentItemsDto> RecentItemsAsync(CancellationToken ct = default) => GetAsync<RecentItemsDto>("api/quotations/recent-items", ct);
    public Task<DiagnosticsDto> DiagnosticsAsync(CancellationToken ct = default) => GetAsync<DiagnosticsDto>("api/diagnostics", ct);

    public async Task<string> ServerLogAsync(int lines = 300, CancellationToken ct = default)
    {
        using var r = await SendRawAsync(HttpMethod.Get, $"api/diagnostics/log?lines={lines}", null, ct);
        return await r.Content.ReadAsStringAsync(ct);
    }
}

public partial class QuotationApiClient
{
    public Task<List<AuditEntryDto>> QuotationAuditAsync(Guid id, CancellationToken ct = default) => GetAsync<List<AuditEntryDto>>($"api/quotations/{id}/audit", ct);
}

public partial class QuotationApiClient
{
    public async Task<string> BackupNowAsync(CancellationToken ct = default)
    {
        using var r = await SendRawAsync(HttpMethod.Post, "api/diagnostics/backup", null, ct);
        using var doc = await System.Text.Json.JsonDocument.ParseAsync(await r.Content.ReadAsStreamAsync(ct), cancellationToken: ct);
        return doc.RootElement.GetProperty("path").GetString() ?? "";
    }

    /// <summary>Google Drive backup: the Google account, the last copy and what went wrong (administrators).</summary>
    public Task<DriveBackupStatusDto> DriveBackupAsync(CancellationToken ct = default) => GetAsync<DriveBackupStatusDto>("api/diagnostics/drive", ct);

    /// <summary>Google Drive backup: back up now and copy everything new (administrators).</summary>
    public Task<DriveBackupStatusDto> DriveBackupNowAsync(CancellationToken ct = default) =>
        PostAsync<DriveBackupStatusDto>("api/diagnostics/drive", null, ct);
}

public partial class QuotationApiClient
{
    /// <summary>Administrators: dashboard warnings (old backups, second copy, disk space, Tally sync).</summary>
    public Task<List<HealthWarningDto>> HealthWarningsAsync(CancellationToken ct = default) => GetAsync<List<HealthWarningDto>>("api/diagnostics/health", ct);

    /// <summary>Administrators: "Export everything" into a file (database, PDFs, seal, logo). Returns the file name the server suggests.</summary>
    public async Task<string> ExportEverythingAsync(Stream destination, CancellationToken ct = default)
    {
        using var r = await SendRawAsync(HttpMethod.Get, "api/diagnostics/export", null, ct);
        await (await r.Content.ReadAsStreamAsync(ct)).CopyToAsync(destination, ct);
        return r.Content.Headers.ContentDisposition?.FileNameStar ?? r.Content.Headers.ContentDisposition?.FileName?.Trim('"') ?? "Quotation-backup.tsq";
    }

    /// <summary>Round 36: an item's datasheet, or null when it has none.</summary>
    public async Task<DatasheetDto?> DatasheetAsync(int productId, CancellationToken ct = default)
    {
        try
        {
            return await GetAsync<DatasheetDto>($"api/products/{productId}/datasheet", ct);
        }
        catch (ApiException ex) when (ex.Status == System.Net.HttpStatusCode.NotFound)
        {
            return null;
        }
    }

    /// <summary>Round 36 (administrators): uploads or replaces an item's PDF datasheet.</summary>
    public Task<DatasheetDto> UploadDatasheetAsync(int productId, string fileName, byte[] pdf, CancellationToken ct = default) =>
        SendAsync<DatasheetDto>(HttpMethod.Put, $"api/products/{productId}/datasheet?name={Uri.EscapeDataString(fileName)}", pdf, ct);

    /// <summary>Round 36 (administrators): "Add to the quotation PDF" on or off.</summary>
    public Task<DatasheetDto> SetDatasheetOnPdfAsync(int productId, bool on, CancellationToken ct = default) =>
        SendAsync<DatasheetDto>(HttpMethod.Put, $"api/products/{productId}/datasheet/add-to-pdf?on={(on ? "true" : "false")}", null, ct);

    /// <summary>Round 36 (administrators): removes an item's datasheet.</summary>
    public async Task RemoveDatasheetAsync(int productId, CancellationToken ct = default)
    {
        using var _ = await SendRawAsync(HttpMethod.Delete, $"api/products/{productId}/datasheet", null, ct);
    }

    /// <summary>PI-1: the product's small picture (JPEG); null when it has none.</summary>
    public async Task<byte[]?> ProductPictureAsync(int productId, CancellationToken ct = default)
    {
        try
        {
            return await GetBytesAsync($"api/products/{productId}/picture", ct);
        }
        catch (ApiException ex) when (ex.Status == System.Net.HttpStatusCode.NotFound)
        {
            return null;
        }
    }

    /// <summary>PI-1 (administrators): adds or replaces a product's picture (the server shrinks it to a small JPEG).</summary>
    public async Task UploadProductPictureAsync(int productId, byte[] picture, CancellationToken ct = default)
    {
        using var _ = await SendRawAsync(HttpMethod.Put, $"api/products/{productId}/picture", picture, ct);
    }

    /// <summary>PI-1 (administrators): removes a product's picture.</summary>
    public async Task RemoveProductPictureAsync(int productId, CancellationToken ct = default)
    {
        using var _ = await SendRawAsync(HttpMethod.Delete, $"api/products/{productId}/picture", null, ct);
    }

    /// <summary>Round 36: the datasheet PDF itself.</summary>
    public async Task<byte[]> DatasheetFileAsync(int productId, CancellationToken ct = default)
    {
        using var r = await SendRawAsync(HttpMethod.Get, $"api/products/{productId}/datasheet/file", null, ct);
        return await r.Content.ReadAsByteArrayAsync(ct);
    }

    /// <summary>Round 36: the customer's sales invoices of the last 12 months, read from Tally now (Copy from Tally invoice).</summary>
    public Task<List<TallyInvoiceDto>> TallyInvoicesAsync(int customerId, CancellationToken ct = default) =>
        GetAsync<List<TallyInvoiceDto>>($"api/customers/{customerId}/tally-invoices", ct);

    /// <summary>CC-1: the customer's history card (this app's own quotations and follow-ups).</summary>
    public Task<CustomerHistoryDto> CustomerHistoryAsync(int customerId, CancellationToken ct = default) =>
        GetAsync<CustomerHistoryDto>($"api/customers/{customerId}/history", ct);

    /// <summary>CI-1: the customer's invoices of the last 1, 3, 6 or 12 months.</summary>
    public Task<List<TallyInvoiceDto>> TallyInvoicesAsync(int customerId, int months, CancellationToken ct = default) =>
        GetAsync<List<TallyInvoiceDto>>($"api/customers/{customerId}/tally-invoices?months={months}", ct);

    /// <summary>TI-1: the Invoices page search (PO, references, invoice no., party, item, amount) over 1–12 months.</summary>
    public Task<List<InvoiceFoundDto>> SearchInvoicesAsync(string query, int months, CancellationToken ct = default) =>
        GetAsync<List<InvoiceFoundDto>>($"api/invoices/?months={months}" + Q("q", query), ct);

    /// <summary>TI-1: a simple print of one invoice from Tally's data.</summary>
    public Task<byte[]> InvoicePdfAsync(string number, DateOnly date, int months, CancellationToken ct = default) =>
        GetBytesAsync($"api/invoices/pdf?months={months}&date={date:yyyy-MM-dd}" + Q("number", number), ct);

    /// <summary>Administrators (Round 36): the evening summary of a day (text for WhatsApp / e-mail).</summary>
    public Task<EveningSummaryDto> EveningSummaryAsync(DateOnly day, CancellationToken ct = default) =>
        GetAsync<EveningSummaryDto>($"api/diagnostics/summary?day={day:yyyy-MM-dd}", ct);

    /// <summary>Administrators (Round 36): "Who did what" on a day, for one user (null = everyone).</summary>
    public Task<List<ActivityDto>> ActivityAsync(DateOnly day, string? user = null, CancellationToken ct = default) =>
        GetAsync<List<ActivityDto>>($"api/diagnostics/activity?day={day:yyyy-MM-dd}" + (string.IsNullOrEmpty(user) ? "" : "&user=" + Uri.EscapeDataString(user)), ct);

    /// <summary>Administrators (Round 36): a month's approved PDFs as one ZIP. Returns the ZIP's bytes and file name.</summary>
    public async Task<(byte[] Zip, string FileName)> MonthPdfsAsync(int year, int month, bool quotations, bool proforma, CancellationToken ct = default,
        IProgress<(long Read, long? Total)>? progress = null)
    {
        // DL-1 (Round 50): with a progress, the answer is read as it comes (the first report = the server has made the ZIP).
        using var r = await SendRawAsync(HttpMethod.Get,
            $"api/diagnostics/month-pdfs?month={year:0000}-{month:00}&quotations={(quotations ? "true" : "false")}&proforma={(proforma ? "true" : "false")}", null, ct,
            progress is null ? HttpCompletionOption.ResponseContentRead : HttpCompletionOption.ResponseHeadersRead);
        var name = r.Content.Headers.ContentDisposition?.FileNameStar ?? r.Content.Headers.ContentDisposition?.FileName?.Trim('"') ?? $"Quotations-{year:0000}-{month:00}.zip";
        if (progress is null) return (await r.Content.ReadAsByteArrayAsync(ct), name);
        var total = r.Content.Headers.ContentLength;
        progress.Report((0, total));
        await using var stream = await r.Content.ReadAsStreamAsync(ct);
        using var buffer = new MemoryStream(total is > 0 and < int.MaxValue ? (int)total.Value : 0);
        var chunk = new byte[81920];
        int n;
        while ((n = await stream.ReadAsync(chunk, ct)) > 0)
        {
            buffer.Write(chunk, 0, n);
            progress.Report((buffer.Length, total));
        }
        return (buffer.ToArray(), name);
    }

    /// <summary>Administrators: restore from an export (.tsq) or a database backup (.db).</summary>
    public async Task<RestoreSummaryDto> RestoreFromBackupAsync(Stream file, CancellationToken ct = default)
    {
        using var content = new StreamContent(file);
        content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("application/octet-stream");
        using var request = new HttpRequestMessage(HttpMethod.Post, "api/diagnostics/restore") { Content = content };
        using var r = await _http.SendAsync(request, ct);
        if (!r.IsSuccessStatusCode)
        {
            var error = await r.Content.ReadFromJsonAsync<ApiError>(JsonOptions, ct);
            throw new ApiException(r.StatusCode, error?.Error ?? $"Restore failed ({(int)r.StatusCode}).", error?.Details, error?.Code);
        }
        return (await r.Content.ReadFromJsonAsync<RestoreSummaryDto>(JsonOptions, ct))!;
    }

    /// <summary>The client version the server hands out (A2).</summary>
    public Task<ClientUpdateDto> ClientUpdateAsync(CancellationToken ct = default) => GetAsync<ClientUpdateDto>("api/update/client", ct);

    /// <summary>MU-1: the version for a platform ("mac-arm64" / "mac-x64"; null = Windows).</summary>
    public Task<ClientUpdateDto> ClientUpdateAsync(string? platform, CancellationToken ct = default) =>
        GetAsync<ClientUpdateDto>("api/update/client?x=1" + Q("platform", platform), ct);

    /// <summary>Downloads the client installer (or, with a platform, the zipped Mac app) from the server.</summary>
    public async Task DownloadClientAsync(Stream destination, CancellationToken ct = default, string? platform = null)
    {
        using var r = await SendRawAsync(HttpMethod.Get, "api/update/client/download?x=1" + Q("platform", platform), null, ct);
        await (await r.Content.ReadAsStreamAsync(ct)).CopyToAsync(destination, ct);
    }
}
