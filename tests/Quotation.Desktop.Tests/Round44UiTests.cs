using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Quotation.Contracts;
using Quotation.Core.Domain;
using Quotation.Desktop.Controls;
using Quotation.Desktop.Services;
using Quotation.Desktop.ViewModels;
using Quotation.Desktop.Views;
using Quotation.TestSupport;

namespace Quotation.Desktop.Tests;

/// <summary>Round 44: the new bottom bar and heading, Copy PDF, Alt+S, lists, view-only, preview mode, follow-ups, spell check.</summary>
public class Round44UiTests
{
    private sealed class Ctx : IDisposable
    {
        public required TestServer Server;
        public required AppSession Session;
        public required MainWindow Window;
        public required ShellViewModel Shell;
        public RecordingLauncher Launcher => (RecordingLauncher)Session.Documents;
        public void Dispose()
        {
            Shell.Dispose();
            Window.Close();
            Server.Dispose();
        }
    }

    private static async Task<Ctx> SetupAsync(UserRole? role = UserRole.User, Func<AllSettingsDto, Task>? settings = null,
        Func<Quotation.ApiClient.QuotationApiClient, UserDto, Task>? prepareUser = null)
    {
        var server = new TestServer(products: 100, customers: 60, today: DateOnly.FromDateTime(DateTime.Today));
        var config = new ClientConfig { FilePath = Path.Combine(server.DataDirectory, "c.json") };
        var session = new AppSession(config, _ => server.CreateApi()) { Documents = new RecordingLauncher(config) };
        await session.Api.LoginAsync("admin", "admin123");
        await session.Api.StartSyncAsync(SyncKind.Full, wait: true);
        if (settings is not null)
        {
            var all = await session.Api.SettingsAsync();
            await settings(all);
            await session.Api.SaveSettingsAsync(all);
        }
        if (role is { } r)
        {
            var name = r == UserRole.ViewOnly ? "viewer" : "ravi";
            var user = await session.Api.CreateUserAsync(new CreateUserRequest(name, name.ToUpperInvariant(), name + "-pass", r));
            if (prepareUser is not null) await prepareUser(session.Api, user);
            await session.Api.LoginAsync(name, name + "-pass");
        }
        var main = new MainWindowViewModel(session);
        var shell = new ShellViewModel(session, () => { });
        main.Content = shell;
        var window = new MainWindow { DataContext = main, Width = 1366, Height = 768 };
        window.Show();
        await UiHelpers.WaitUntil(() => shell.CurrentPage is DashboardViewModel);
        return new Ctx { Server = server, Session = session, Window = window, Shell = shell };
    }

    private static async Task<QuotationEditorViewModel> NewWithLineAsync(Ctx ctx)
    {
        ctx.Shell.Navigate("new");
        await UiHelpers.WaitUntil(() => ctx.Shell.CurrentPage is QuotationEditorViewModel e && e.NumberText.Contains("provisional"));
        var editor = (QuotationEditorViewModel)ctx.Shell.CurrentPage!;
        await editor.SelectCustomerAsync((await ctx.Session.Api.SearchCustomersAsync("SONEPAR INDIA PRIVATE")).First().Customer.Id);
        editor.SelectProduct((await ctx.Session.Api.SearchProductsAsync("universal bevel")).First().Product);
        editor.CommitEntryCommand.Execute(null);
        Dispatcher.UIThread.RunJobs();
        return editor;
    }

    private static async Task Shot(Window window, string name)
    {
        var dir = Environment.GetEnvironmentVariable("SCREENSHOT_DIR");
        if (string.IsNullOrEmpty(dir)) return;
        Directory.CreateDirectory(dir);
        await Task.Delay(400);
        Dispatcher.UIThread.RunJobs();
        window.CaptureRenderedFrame()?.Save(Path.Combine(dir, name + ".png"));
    }

    [AvaloniaFact]
    public async Task The_bottom_bar_is_two_pills_and_the_heading_shows_unsaved_and_provisional()
    {
        using var ctx = await SetupAsync(prepareUser: async (api, ravi) =>
        {
            await api.UploadUserSealAsync(ravi.Id, Convert.FromBase64String(Round16UiTests.Png));
        });
        var editor = await NewWithLineAsync(ctx);
        var view = ctx.Window.FindDescendantOfType<QuotationEditorView>()!;
        Dispatcher.UIThread.RunJobs();
        Assert.True(editor.IsDirty);
        Assert.True(view.FindControl<Border>("UnsavedChip")!.IsEffectivelyVisible);
        Assert.Contains("Unsaved", view.FindControl<Border>("UnsavedChip")!.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text));
        Assert.True(view.FindControl<TextBlock>("ProvisionalTag")!.IsVisible);
        Assert.False(view.FindControl<Border>("StatusChip")!.IsVisible);
        Assert.Equal("Save", view.FindControl<Button>("SaveAsPdfButton")!.GetVisualDescendants().OfType<TextBlock>().First(t => t.Classes.Contains("lbl")).Text);
        Assert.True(view.FindControl<Border>("LeftPill")!.IsVisible);
        Assert.True(view.FindControl<Border>("RightPill")!.IsVisible);
        await Shot(ctx.Window, "r44-bar-unsaved");

        // SK-1: Alt+S turns the seal on and off (stamp button by default)
        Assert.True(editor.CanSeal);
        Assert.True(view.FindControl<Button>("SealButton")!.IsVisible);
        Assert.False(editor.SealPdf);
        ctx.Window.KeyPressQwerty(PhysicalKey.S, RawInputModifiers.Alt);
        Assert.True(editor.SealPdf);
        ctx.Window.KeyPressQwerty(PhysicalKey.S, RawInputModifiers.Alt);
        Assert.False(editor.SealPdf);

        // Approve: the chip goes; CP-1: Copy PDF puts the file on the clipboard and says "PDF copied"
        await editor.ApproveCommand.ExecuteAsync(null);
        Dispatcher.UIThread.RunJobs();
        Assert.False(view.FindControl<Border>("UnsavedChip")!.IsVisible);
        Assert.True(view.FindControl<Border>("StatusChip")!.IsVisible);
        Assert.True(view.FindControl<Button>("CopyPdfButton")!.IsVisible);
        Assert.Single(ctx.Launcher.Copied);                     // Round 50 (AC-1): copied right after approval
        await editor.CopyPdfCommand.ExecuteAsync(null);
        Assert.Equal(2, ctx.Launcher.Copied.Count);
        Assert.Contains(ctx.Shell.Toasts, t => t.Text == "PDF copied");
        await Shot(ctx.Window, "r44-bar-approved");

        // TX-1: the ✕ closes a corner message at once
        var toast = ctx.Shell.Toasts.First(t => t.Text == "PDF copied");
        await ctx.Shell.CloseToastCommand.ExecuteAsync(toast);
        Assert.DoesNotContain(toast, ctx.Shell.Toasts);
    }

    [AvaloniaFact]
    public async Task Todays_list_prints_from_the_row_and_has_no_refresh_or_new_button()
    {
        using var ctx = await SetupAsync();
        var editor = await NewWithLineAsync(ctx);
        await editor.ApproveCommand.ExecuteAsync(null);
        ctx.Shell.Navigate("today");
        await UiHelpers.WaitUntil(() => ctx.Shell.CurrentPage is QuotationListViewModel { Rows.Count: 1 });
        var list = (QuotationListViewModel)ctx.Shell.CurrentPage!;
        Dispatcher.UIThread.RunJobs();
        var view = ctx.Window.FindDescendantOfType<QuotationListView>()!;
        Assert.False(view.FindControl<Button>("NewDocButton")!.IsVisible);
        Assert.True(view.FindControl<Button>("ExportExcelButton")!.IsVisible);
        await list.PrintRowCommand.ExecuteAsync(list.Rows[0]);
        Assert.Single(ctx.Launcher.Printed);
        await list.ExportExcelCommand.ExecuteAsync(null);
        Assert.Contains(ctx.Launcher.Saved, s => s.Contains("Quotations ", StringComparison.Ordinal) && s.EndsWith(".xlsx", StringComparison.Ordinal));
        await Shot(ctx.Window, "r44-today-list");
    }

    [AvaloniaFact]
    public async Task A_view_only_user_has_no_new_quotation_and_cannot_approve()
    {
        using var ctx = await SetupAsync(UserRole.ViewOnly);
        Assert.True(ctx.Session.IsViewOnly);
        Assert.DoesNotContain(ctx.Shell.NavItems, n => n.Key is "new" or "formater" or "inbox" or "tally" or "settings");
        Assert.Contains(ctx.Shell.NavItems, n => n.Key == "history");
        Assert.Contains(ctx.Shell.NavItems, n => n.Key == "followups");
    }

    [AvaloniaFact]
    public async Task Typing_test_opens_the_preview_with_sample_data_only()
    {
        var config = new ClientConfig { FilePath = Path.Combine(Path.GetTempPath(), "tsq-preview-" + Guid.NewGuid().ToString("N") + ".json"), ServerUrl = "http://127.0.0.1:9" };
        var session = new AppSession(config, url => Quotation.ApiClient.QuotationApiClient.Create(url)) { Documents = new RecordingLauncher(config) };
        var loggedIn = false;
        var login = new LoginViewModel(session, () => loggedIn = true) { Username = "Test" };
        Assert.True(login.IsPreview);
        Assert.False(login.ShowPassword);
        Assert.Equal("Open preview", login.SignInText);
        await login.LoginCommand.ExecuteAsync(null);
        Assert.True(loggedIn);
        Assert.True(session.IsPreview);
        Assert.NotEmpty(await session.Api.QuotationsAsync());
        Assert.Equal("Sample Company", (await session.Api.SettingsAsync()).Company.CompanyName);
        var refused = await Assert.ThrowsAsync<Quotation.ApiClient.ApiException>(() => session.Api.CreateQuotationAsync(new SaveQuotationRequest()));
        Assert.Equal(PreviewMode.Refusal, refused.Message);
        Assert.Equal("", config.CompanyName); // the PC keeps its own company name

        using var shell = new ShellViewModel(session, () => { });
        var window = new MainWindow { DataContext = new MainWindowViewModel(session) { Content = shell }, Width = 1366, Height = 768 };
        window.Show();
        await UiHelpers.WaitUntil(() => shell.CurrentPage is DashboardViewModel { IsBusy: false });
        Assert.True(shell.IsPreview);
        Assert.True(window.FindDescendantOfType<ShellView>()!.FindControl<Border>("PreviewStrip")!.IsVisible);
        shell.Navigate("history");
        await UiHelpers.WaitUntil(() => shell.CurrentPage is QuotationListViewModel { Rows.Count: > 5 });
        await Shot(window, "r44-preview-history");
        window.Close();
        session.EndPreview();
        Assert.False(session.IsPreview);
    }

    [AvaloniaFact]
    public async Task The_follow_ups_page_lists_approved_quotations_with_day_chips()
    {
        using var ctx = await SetupAsync();
        var editor = await NewWithLineAsync(ctx);
        await editor.ApproveCommand.ExecuteAsync(null);
        ctx.Shell.Navigate("followups");
        await UiHelpers.WaitUntil(() => ctx.Shell.CurrentPage is FollowUpsViewModel { IsBusy: false });
        var page = (FollowUpsViewModel)ctx.Shell.CurrentPage!;
        page.Tab = 1; // Upcoming: Day 1 is tomorrow
        await UiHelpers.WaitUntil(() => page.Cards.Count == 1);
        var card = page.Cards[0];
        Assert.Equal(3, card.Chips.Count);
        Assert.Equal("Day 1", card.Chips[0].Text);
        await page.WhatsAppCommand.ExecuteAsync(card);
        Assert.Single(ctx.Launcher.Chats);
        await UiHelpers.WaitUntil(() => page.Cards.Count == 1 && page.Cards[0].Item.Steps[0].Done);
        await Shot(ctx.Window, "r44-follow-ups");
    }

    [AvaloniaFact]
    public async Task Ctrl_k_finds_pages_and_quotations()
    {
        using var ctx = await SetupAsync();
        ctx.Shell.OpenFind();
        Assert.True(ctx.Shell.IsFindOpen);
        ctx.Shell.FindText = "history";
        await UiHelpers.WaitUntil(() => ctx.Shell.FindItems.Any(i => i.Title == "Quotation History"));
        ctx.Shell.ChooseFind(item: ctx.Shell.FindItems.First(i => i.Title == "Quotation History"));
        Assert.False(ctx.Shell.IsFindOpen);
        await UiHelpers.WaitUntil(() => ctx.Shell.CurrentPage is QuotationListViewModel);
    }

    [Fact]
    public void Spell_check_marks_mistakes_but_not_codes_or_catalogue_words()
    {
        var spell = new SpellChecker();
        if (!SpellChecker.HasDictionary) return; // the word list is an app resource
        var mistakes = spell.Mistakes("Calibratoin certificate for HSN 9017 and MOQ, Mitutoyo 187-901, teh best");
        var words = mistakes.Select(m => m.Word).ToList();
        Assert.Contains("Calibratoin", words);
        Assert.DoesNotContain("certificate", words);
        Assert.DoesNotContain("HSN", words);
        Assert.DoesNotContain("9017", words);
        Assert.DoesNotContain("MOQ", words);
        Assert.Contains("Calibration", spell.Suggest("Calibratoin"));
        Assert.Contains("the", spell.Suggest("teh"));
        spell.AddKnown("Groz Bore Gauge");
        Assert.Empty(spell.Mistakes("groz"));
        Assert.Equal(1, SpellChecker.Distance("teh", "the", 2));
    }
}
