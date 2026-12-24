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

/// <summary>
/// Round 50: Save does the approving (AB-3, DL-2), the PDF is copied after approval (AC-1), sealed PDFs (SM-1, SS-2, SM-2),
/// the side menu highlight (HL-1), no Follow-ups count (FC-1), Enter in a line changed in the list (IL-1), the person icon
/// and the customer details card (CI-2), and the month ZIP progress (DL-1).
/// </summary>
public class Round50UiTests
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


    private static async Task Pump(int rounds = 10)
    {
        for (var i = 0; i < rounds; i++) { Dispatcher.UIThread.RunJobs(); await Task.Delay(20); }
    }

    private static Task<Ctx> SealedUserAsync(bool whatsApp = false) =>
        SetupAsync(settings: s => { s.Quotation.WhatsAppButton = whatsApp; return Task.CompletedTask; },
            prepareUser: async (api, ravi) => await api.UploadUserSealAsync(ravi.Id, Convert.FromBase64String(Round16UiTests.Png)));

    private static int Images(byte[] pdf)
    {
        var text = System.Text.Encoding.Latin1.GetString(pdf);
        return System.Text.RegularExpressions.Regex.Matches(text, @"/Subtype\s*/Image").Count;
    }

    [AvaloniaFact]
    public async Task Save_approves_and_an_approved_quotation_shows_download_instead_of_save()
    {
        using var ctx = await SetupAsync();
        var editor = await NewWithLineAsync(ctx);
        var view = ctx.Window.FindDescendantOfType<QuotationEditorView>()!;
        Assert.Null(view.FindControl<Button>("ApproveButton"));                         // AB-3: no Approve button
        Assert.True(view.FindControl<Button>("SaveAsPdfButton")!.IsEffectivelyVisible);
        Assert.False(view.FindControl<Button>("DownloadPdfButton")!.IsVisible);

        await editor.SaveAsPdfCommand.ExecuteAsync(null);
        await Pump();
        Assert.True(editor.IsFinal);
        Assert.False(view.FindControl<Button>("SaveAsPdfButton")!.IsVisible);           // DL-2
        Assert.True(view.FindControl<Button>("DownloadPdfButton")!.IsEffectivelyVisible);
        Assert.Single(ctx.Launcher.Copied);                                              // AC-1: copied after approval
        Assert.Contains("approved · PDF copied", editor.InfoMessage);

        editor.OtherReferences = "Changed after approval";
        await Pump();
        Assert.True(view.FindControl<Button>("SaveAsPdfButton")!.IsEffectivelyVisible);
        Assert.False(view.FindControl<Button>("DownloadPdfButton")!.IsVisible);

        // Ctrl+Enter = Save
        view.FindControl<Button>("SaveAsPdfButton")!.Focus();
        ctx.Window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.Control);
        await UiHelpers.WaitUntil(() => !editor.IsDirty && !editor.IsBusy);
        Assert.True(editor.IsFinal);
        Assert.Equal(2, ctx.Launcher.Copied.Count);
    }

    [AvaloniaFact]
    public async Task No_copy_when_switched_off_in_my_settings()
    {
        using var ctx = await SetupAsync();
        ctx.Session.Config.CopyPdfOnApprove = false;
        var editor = await NewWithLineAsync(ctx);
        await editor.SaveAsPdfCommand.ExecuteAsync(null);
        Assert.True(editor.IsFinal);
        Assert.Empty(ctx.Launcher.Copied);
        ctx.Shell.Navigate("mysettings");
        await Pump(20);
        Assert.NotNull(ctx.Window.FindDescendantOfType<MySettingsView>()!.FindControl<ToggleSwitch>("CopyPdfOnApproveSwitch"));
    }

    [AvaloniaFact]
    public async Task With_the_seal_on_print_and_approve_give_the_sealed_pdf_and_the_lists_can_seal_too()
    {
        using var ctx = await SealedUserAsync();
        var editor = await NewWithLineAsync(ctx);
        editor.ToggleSealCommand.Execute(null);
        Assert.True(editor.SealPdf);
        await editor.ApproveCommand.ExecuteAsync(null);                                  // SM-1 (Formater hand-over path)
        Assert.True(editor.IsFinal);
        await editor.PrintShortcutCommand.ExecuteAsync(null);                            // SS-2: Ctrl+P sealed
        Assert.True(Images(ctx.Launcher.Printed[^1].Pdf) > 0);
        editor.ToggleSealCommand.Execute(null);
        await editor.PrintShortcutCommand.ExecuteAsync(null);
        Assert.Equal(0, Images(ctx.Launcher.Printed[^1].Pdf));
        var id = editor.Id!.Value;

        // SM-2: History has the Seal button; on = sealed print of your own approved quotation
        ctx.Shell.Navigate("history");
        await UiHelpers.WaitUntil(() => ctx.Shell.CurrentPage is QuotationListViewModel { IsBusy: false, Rows.Count: > 0 });
        var list = (QuotationListViewModel)ctx.Shell.CurrentPage!;
        await Pump();
        Assert.True(list.CanSeal);
        Assert.True(ctx.Window.FindDescendantOfType<QuotationListView>()!.FindControl<Button>("ListSealButton")!.IsEffectivelyVisible);
        list.Selected = list.Rows.First(r => r.Id == id);
        await list.PrintSelectedCommand.ExecuteAsync(null);
        Assert.Equal(0, Images(ctx.Launcher.Printed[^1].Pdf));
        list.ToggleSealCommand.Execute(null);
        await list.PrintSelectedCommand.ExecuteAsync(null);
        Assert.True(Images(ctx.Launcher.Printed[^1].Pdf) > 0);
    }

    [AvaloniaFact]
    public async Task An_opened_quotation_keeps_its_list_highlighted_and_follow_ups_have_no_count()
    {
        using var ctx = await SetupAsync();
        var editor = await NewWithLineAsync(ctx);
        await editor.SaveAsPdfCommand.ExecuteAsync(null);
        var id = editor.Id!.Value;
        ctx.Shell.Navigate("history");
        await UiHelpers.WaitUntil(() => ctx.Shell.CurrentPage is QuotationListViewModel { IsBusy: false });
        ctx.Shell.OpenQuotation(id, [id]);
        await UiHelpers.WaitUntil(() => ctx.Shell.CurrentPage is QuotationEditorViewModel { IsBusy: false } e && e.Id == id);
        Assert.True(ctx.Shell.NavItems.Single(n => n.Key == "history").IsSelected);       // HL-1
        ctx.Shell.Navigate("today");
        await UiHelpers.WaitUntil(() => ctx.Shell.CurrentPage is QuotationListViewModel { IsBusy: false });
        ctx.Shell.OpenQuotation(id);
        await UiHelpers.WaitUntil(() => ctx.Shell.CurrentPage is QuotationEditorViewModel { IsBusy: false } e && e.Id == id);
        Assert.True(ctx.Shell.NavItems.Single(n => n.Key == "today").IsSelected);
        Assert.False(ctx.Shell.NavItems.Single(n => n.Key == "history").IsSelected);

        await ctx.Shell.RefreshMenuCountsAsync(force: true);                              // FC-1
        Assert.False(ctx.Shell.NavItems.Single(n => n.Key == "followups").HasCount);
    }

    [AvaloniaFact]
    public async Task Enter_walks_the_boxes_of_a_line_changed_in_the_list()
    {
        using var ctx = await SetupAsync();
        ctx.Session.Config.EditLineInList = true;
        var editor = await NewWithLineAsync(ctx);
        editor.EditLineCommand.Execute(editor.Lines[0]);
        await Pump();
        Assert.True(editor.InListEditing);
        var view = ctx.Window.FindDescendantOfType<QuotationEditorView>()!;
        Control Box(string name) => view.GetVisualDescendants().OfType<Control>().First(c => c.Name == name);
        TextBox Input(string name) => Box(name) as TextBox ?? Box(name).GetVisualDescendants().OfType<TextBox>().First();
        Input("InlineQtyBox").Focus();
        await Pump();
        foreach (var next in new[] { "InlineRateBox", "InlineDiscountBox", "InlineDescriptionBox" })
        {
            ctx.Window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
            await Pump();
            Assert.True(editor.InListEditing, "Enter before the last box must not update the line");
            Assert.True(Input(next).IsFocused, next);
        }
        ctx.Window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);           // LE-1: Enter in Description updates the line (Delivery is skipped)
        await Pump();
        Assert.False(editor.InListEditing);
    }

    [AvaloniaFact]
    public async Task The_person_icon_opens_the_history_and_the_info_icon_shows_the_customer_details()
    {
        using var ctx = await SetupAsync();
        var editor = await NewWithLineAsync(ctx);
        editor.HeaderCollapsed = true;
        await Pump();
        var view = ctx.Window.FindDescendantOfType<QuotationEditorView>()!;
        Assert.True(view.FindControl<Button>("FoldedPersonIcon")!.IsHitTestVisible);
        Assert.True(view.FindControl<Button>("FoldedDetailsButton")!.IsEffectivelyVisible);

        await editor.TogglePersonHistoryCommand.ExecuteAsync(null);
        await UiHelpers.WaitUntil(() => !editor.HistoryPanel.Loading);
        Assert.True(editor.IsHistoryOpen);
        Assert.False(editor.IsDetailsOpen);

        editor.ToggleDetailsCommand.Execute(null);
        await Pump();
        Assert.True(editor.IsDetailsOpen);
        Assert.False(editor.IsHistoryOpen);
        var rows = editor.CustomerDetails;
        Assert.Contains(rows, r => r.Label == "Address" && r.Value.Contains("PIN"));
        Assert.Contains(rows, r => r.Label == "GSTIN" && r.CanCopy && r.Value == editor.BuyerGstin.Trim());
        Assert.DoesNotContain(rows, r => r.Value.Length == 0);
        view.FindControl<SearchPicker>("ProductBox")!.InputBox.Focus();                  // the keyboard is on the page
        await Pump();
        ctx.Window.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
        await Pump();
        Assert.False(editor.IsDetailsOpen);
    }

    [AvaloniaFact]
    public async Task The_month_zip_shows_making_then_saved_with_open_folder()
    {
        using var adminCtx = await Round33UiTests.StartAsync(user: "admin");
        var editorCtx = adminCtx;
        var ravi = await adminCtx.Server.LoginAsStandardAsync();
        var customer = (await ravi.SearchCustomersAsync("SONEPAR INDIA PRIVATE")).First().Customer;
        var product = (await ravi.SearchProductsAsync("universal bevel")).First().Product;
        var q = await ravi.CreateQuotationAsync(new SaveQuotationRequest
        {
            Date = DateOnly.FromDateTime(DateTime.Today), CustomerId = customer.Id,
            Buyer = new PartyDto { Name = customer.Name }, ConsigneeSameAsBuyer = true,
            Lines = [new QuotationLineDto { ProductId = product.Id, Quantity = 1, Rate = 15600m }],
        });
        await ravi.ApproveQuotationAsync(q.Id);
        editorCtx.Shell.Navigate("diagnostics");
        await UiHelpers.WaitUntil(() => editorCtx.Shell.CurrentPage is DiagnosticsViewModel);
        var diag = (DiagnosticsViewModel)editorCtx.Shell.CurrentPage!;
        diag.ExportFolder = Path.Combine(editorCtx.Server.DataDirectory, "docs");
        Assert.Equal("Download ZIP", diag.ZipButtonText);
        var stages = new List<string>();
        diag.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(DiagnosticsViewModel.ZipStage) && diag.ZipStage.Length > 0) stages.Add(diag.ZipStage); };
        var run = diag.DownloadMonthZipCommand.ExecuteAsync(null);
        Assert.True(diag.ZipBusy);
        Assert.Equal("Making ZIP…", diag.ZipButtonText);
        Assert.False(diag.ZipIdle);
        await run;
        Assert.False(diag.ZipBusy);
        Assert.True(diag.HasZip, diag.ErrorMessage);
        Assert.StartsWith("Making the PDFs of ", stages[0]);
        Assert.Contains(stages, s => s.StartsWith("Downloading", StringComparison.Ordinal));
        Assert.True(File.Exists(diag.LastZipPath));
    }
}
