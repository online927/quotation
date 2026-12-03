using Microsoft.AspNetCore.Authentication;
using Microsoft.EntityFrameworkCore;
using Quotation.Data;
using Quotation.Server;
using Quotation.Server.Auth;
using Quotation.Server.Endpoints;
using Quotation.Server.Infrastructure;
using Quotation.Server.Services;
using Serilog;

var builder = WebApplication.CreateBuilder(new WebApplicationOptions
{
    Args = args,
    ContentRootPath = AppContext.BaseDirectory,
});

builder.Host.UseWindowsService(o => o.ServiceName = "TSQuotationServer");

var serverOptions = builder.Configuration.GetSection("Server").Get<ServerOptions>() ?? new ServerOptions();
var dataDir = serverOptions.ResolveDataDirectory();
builder.Services.Configure<ServerOptions>(builder.Configuration.GetSection("Server"));

const string logTemplate = "{Timestamp:yyyy-MM-dd HH:mm:ss.fff} [{Level:u3}] {SourceContext}: {Message:lj}{NewLine}{Exception}";
builder.Host.UseSerilog((ctx, cfg) => cfg
    .ReadFrom.Configuration(ctx.Configuration)
    .MinimumLevel.Override("Microsoft.EntityFrameworkCore", Serilog.Events.LogEventLevel.Warning)
    .MinimumLevel.Override("Microsoft.AspNetCore", Serilog.Events.LogEventLevel.Warning)
    .Enrich.FromLogContext()
    .WriteTo.Console(new RedactingFormatter(logTemplate))
    .WriteTo.File(new RedactingFormatter(logTemplate), Path.Combine(dataDir, "logs", "server-.log"),
        rollingInterval: RollingInterval.Day, retainedFileCountLimit: 60));

var dbPath = builder.Configuration["Server:DatabasePath"] is { Length: > 0 } p ? p : Path.Combine(dataDir, "quotation.db");
builder.Services.AddDbContext<QuotationDbContext>(o => o.UseSqlite(DatabaseInitializer.BuildConnectionString(dbPath)));

builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<ISecretProtector>(new SecretProtector(dataDir));
builder.Services.AddSingleton<SettingsService>();
builder.Services.AddSingleton<SealService>();
builder.Services.AddSingleton<RuntimeStatus>();
builder.Services.AddSingleton<PresenceTracker>();
builder.Services.AddSingleton(sp => new SlowRequestLog(dataDir, sp.GetRequiredService<ILogger<SlowRequestLog>>()));
builder.Services.AddSingleton<FinancialYearService>();
builder.Services.AddScoped<AuthService>();
builder.Services.AddScoped<AuditService>();
builder.Services.AddScoped<MonthPdfZip>();
builder.Services.AddScoped<ActivityService>();
builder.Services.AddScoped<DashboardStatsService>(); // Round 41 (DB-1)
builder.Services.AddSingleton<DatasheetService>();
builder.Services.AddScoped<StatusService>();
builder.Services.AddHttpClient(TallyGateway.HttpClientName);
builder.Services.AddSingleton<Quotation.Tally.TallyLoadGuard>(_ => new Quotation.Tally.TallyLoadGuard());
builder.Services.AddSingleton<TallyGateway>();
builder.Services.AddSingleton<TallyConnectionChecker>();
builder.Services.AddHostedService<TallyMonitorService>();
builder.Services.AddSingleton<LastRateService>();
builder.Services.AddSingleton<TallySyncService>();
builder.Services.AddHostedService<SyncWorker>();
builder.Services.AddSingleton<CatalogSearchService>();
builder.Services.AddSingleton<ProductLinkService>();
builder.Services.AddSingleton<ProductPictureService>();
builder.Services.AddSingleton<StarsService>();
builder.Services.AddSingleton<NumberingService>();
builder.Services.AddSingleton<PdfStorage>();
builder.Services.AddSingleton<PdfQuotationRenderer>();
builder.Services.AddSingleton<IQuotationDocumentRenderer>(sp => sp.GetRequiredService<PdfQuotationRenderer>());
builder.Services.AddScoped<QuotationService>();
builder.Services.AddScoped<FollowUpService>();
builder.Services.AddScoped<HealthCheckService>();
builder.Services.AddSingleton<ClientVersionTracker>();
builder.Services.AddSingleton<IAIProviderFactory, ClaudeProviderFactory>();
builder.Services.AddScoped<AiDataTools>();
builder.Services.AddScoped<AiService>();
builder.Services.AddSingleton<IGmailClientFactory, GoogleGmailClientFactory>();
builder.Services.AddSingleton<GmailConnectService>();
builder.Services.AddSingleton<GmailIngestionService>();
builder.Services.AddHostedService<GmailPollingWorker>();
builder.Services.AddSingleton<BackupService>();
builder.Services.AddHostedService<BackupWorker>();
builder.Services.AddSingleton<IDriveClientFactory, GoogleDriveClientFactory>();
builder.Services.AddSingleton<DriveBackupService>();
builder.Services.AddHostedService<DriveBackupWorker>();
builder.Services.AddSingleton<EveningSummaryService>();
builder.Services.AddHostedService<EveningSummaryWorker>();
builder.Services.AddHostedService<ServerFinderService>();
builder.Services.AddHostedService<NetworkProfileWatcher>(); // NW-1

builder.Services.AddAuthentication(TokenAuthenticationHandler.SchemeName)
    .AddScheme<AuthenticationSchemeOptions, TokenAuthenticationHandler>(TokenAuthenticationHandler.SchemeName, null);
builder.Services.AddAuthorizationBuilder()
    .AddPolicy(SystemEndpoints.AdminPolicy, p => p.RequireRole("Admin"));
builder.Services.ConfigureHttpJsonOptions(o =>
    o.SerializerOptions.Converters.Add(new System.Text.Json.Serialization.JsonStringEnumConverter()));
builder.Services.AddProblemDetails();

var app = builder.Build();

using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<QuotationDbContext>();
    await DatabaseInitializer.InitializeAsync(db);
    await scope.ServiceProvider.GetRequiredService<AuthService>().EnsureBootstrapAdminAsync(CancellationToken.None);
    await scope.ServiceProvider.GetRequiredService<SettingsService>().ApplyUpgradesAsync(CancellationToken.None);
    await TallySyncService.RecoverInterruptedAsync(db, DateTime.UtcNow, CancellationToken.None);

    // Recovery when no administrator can log in, run on the server PC (Command Prompt as administrator):
    //   TSQuotation.Server.exe --reset-admin-password NewPassword [--user admin]
    var reset = Array.IndexOf(args, "--reset-admin-password");
    if (reset >= 0)
    {
        var userIndex = Array.IndexOf(args, "--user");
        var password = reset + 1 < args.Length ? args[reset + 1] : "";
        var name = userIndex >= 0 && userIndex + 1 < args.Length ? args[userIndex + 1] : null;
        try
        {
            var done = await scope.ServiceProvider.GetRequiredService<AuthService>().RecoverAdminAsync(password, name, CancellationToken.None);
            await scope.ServiceProvider.GetRequiredService<AuditService>()
                .WriteAsync("server-console", Environment.MachineName, "AdminPasswordRecovered", "User", done, ct: CancellationToken.None);
            Console.WriteLine($"Password of administrator '{done}' changed. Log in with it in the app.");
        }
        catch (InvalidOperationException ex)
        {
            Console.WriteLine("Not changed: " + ex.Message);
            Environment.ExitCode = 1;
        }
        return;
    }
}

app.UseExceptionHandler();
app.UseAuthentication();
app.UseMiddleware<SlowRequestMiddleware>(); // after authentication (knows the user), before authorization (times every answer)
app.UseAuthorization();
app.UseMiddleware<Quotation.Server.Infrastructure.ViewOnlyGuard>(); // RO-1: view-only users change nothing
// N11: the app version seen from each PC and the average answer time (Health page).
app.Use(async (ctx, next) =>
{
    var tracker = ctx.RequestServices.GetRequiredService<ClientVersionTracker>();
    var version = ctx.Request.Headers["X-Client-Version"].ToString();
    if (version.Length > 0 && ctx.User.Identity?.IsAuthenticated == true)
        tracker.Seen(Quotation.Server.Infrastructure.ClientInfo.Machine(ctx), version, ctx.User.Identity.Name ?? "");
    var sw = System.Diagnostics.Stopwatch.StartNew();
    await next(ctx);
    tracker.Timed(sw.ElapsedMilliseconds);
});
app.MapSystemEndpoints();
app.MapTallyEndpoints();
app.MapSyncEndpoints();
app.MapCatalogEndpoints();
app.MapQuotationEndpoints();
app.MapAiEndpoints();
app.MapGmailEndpoints();
app.MapDiagnosticsEndpoints();
app.MapFormaterEndpoints();
app.MapTallyInvoiceEndpoints();
app.MapNoteEndpoints();
app.MapFollowUpEndpoints();
app.MapCustomerHistoryEndpoints();
app.MapDictionaryEndpoints();

app.Logger.LogInformation("Quotations Server starting. Data directory: {DataDir}", dataDir);
await app.RunAsync();

public partial class Program;
