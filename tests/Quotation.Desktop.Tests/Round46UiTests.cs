using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Media;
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
/// Round 46: Ctrl+P after Approve (PR-1), no cut/copy/paste menu (SC-2), the right-click menus (RM-1, RM-2),
/// back from another app (FB-1), copyable line text (CT-2), delivery box always (DT-1), red "Unsaved" (UC-1).
/// </summary>
public class Round46UiTests
{
    internal sealed class Ctx : IDisposable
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

    internal static async Task<Ctx> SetupAsync()
    {
        var server = new TestServer(products: 100, customers: 60, today: DateOnly.FromDateTime(DateTime.Today));
        var config = new ClientConfig { FilePath = Path.Combine(server.DataDirectory, "c.json") };
        var session = new AppSession(config, _ => server.CreateApi()) { Documents = new RecordingLauncher(config) };
        await session.Api.LoginAsync("admin", "admin123");
        await session.Api.StartSyncAsync(SyncKind.Full, wait: true);
        var main = new MainWindowViewModel(session);
        var shell = new ShellViewModel(session, () => { });
        main.Content = shell;
        var window = new MainWindow { DataContext = main, Width = 1366, Height = 768 };
        window.Show();
        await UiHelpers.WaitUntil(() => shell.CurrentPage is DashboardViewModel);
        return new Ctx { Server = server, Session = session, Window = window, Shell = shell };
    }

    internal static async Task<(QuotationEditorViewModel Editor, QuotationEditorView View)> NewWithLineAsync(Ctx ctx)
    {
        ctx.Shell.Navigate("new");
        await UiHelpers.WaitUntil(() => ctx.Shell.CurrentPage is QuotationEditorViewModel e && e.NumberText.Contains("provisional"));
        var editor = (QuotationEditorViewModel)ctx.Shell.CurrentPage!;
        await editor.SelectCustomerAsync((await ctx.Session.Api.SearchCustomersAsync("SONEPAR INDIA PRIVATE")).First().Customer.Id);
        editor.SelectProduct((await ctx.Session.Api.SearchProductsAsync("universal bevel")).First().Product);
        editor.CommitEntryCommand.Execute(null);
        Dispatcher.UIThread.RunJobs();
        return (editor, ctx.Window.FindDescendantOfType<QuotationEditorView>()!);
    }

    private static void Press(Window window, Key key, RawInputModifiers mods = RawInputModifiers.None)
    {
        window.KeyPress(key, mods, PhysicalKey.None, null);
        window.KeyRelease(key, mods, PhysicalKey.None, null);
    }

    private static List<string> Headers(MenuFlyout menu) => menu.Items.OfType<MenuItem>().Select(m => m.Header?.ToString() ?? "").ToList();

    [AvaloniaFact]
    public async Task Unsaved_is_red_the_delivery_box_is_always_there_and_line_text_can_be_copied()
    {
        using var ctx = await SetupAsync();
        var (editor, view) = await NewWithLineAsync(ctx);

        // UC-1: the chip in red with bold red text
        var chip = view.FindControl<Border>("UnsavedChip")!;
        Assert.True(chip.IsVisible);
        Assert.True(view.TryFindResource("UnsavedFillBrush", view.ActualThemeVariant, out var fill));
        Assert.Equal(((ISolidColorBrush)fill!).Color, ((ISolidColorBrush)chip.Background!).Color);
        var label = chip.GetVisualDescendants().OfType<TextBlock>().First(t => t.Text == "Unsaved");
        Assert.Equal(FontWeight.Bold, label.FontWeight);
        Assert.Equal(Color.Parse("#C62828"), ((ISolidColorBrush)label.Foreground!).Color);

        // DT-1: the delivery box is always shown, no switch in My Settings
        Assert.True(editor.ShowDeliveryBox);
        Assert.Null(typeof(MySettingsViewModel).GetProperty("DeliveryTimeOnItems"));

        // CT-2: the texts of the added line are selectable; Ctrl+C copies the selection and says so
        var lines = view.FindControl<ItemsControl>("LinesList")!;
        var texts = lines.GetVisualDescendants().OfType<SelectableTextBlock>().ToList();
        Assert.True(texts.Count >= 5);
        var amount = texts.First(t => t.Text == editor.Lines[0].AmountText);
        amount.SelectAll();
        Assert.Equal(editor.Lines[0].AmountText, amount.SelectedText);
        amount.Focus();
        Press(ctx.Window, Key.C, MacSupport.IsMac ? RawInputModifiers.Meta : RawInputModifiers.Control);
        Dispatcher.UIThread.RunJobs();
        Assert.Contains(ctx.Shell.Toasts, t => t.Text == "Copied: " + editor.Lines[0].AmountText);
        Assert.Equal(editor.Lines[0].AmountText, await ctx.Window.Clipboard!.GetTextAsync());
        editor.IsDirty = false;
    }

    [AvaloniaFact]
    public async Task Ctrl_P_prints_after_approve_with_nothing_focused_and_from_the_list()
    {
        using var ctx = await SetupAsync();
        var (editor, _) = await NewWithLineAsync(ctx);
        await editor.ApproveCommand.ExecuteAsync(null);
        Dispatcher.UIThread.RunJobs();
        ctx.Window.FocusManager?.ClearFocus();
        Press(ctx.Window, Key.P, MacSupport.IsMac ? RawInputModifiers.Meta : RawInputModifiers.Control);
        await UiHelpers.WaitUntil(() => ctx.Launcher.Printed.Count == 1);
        Assert.DoesNotContain("DRAFT", ctx.Launcher.Printed[0].Name);

        ctx.Shell.Navigate("today");
        await UiHelpers.WaitUntil(() => ctx.Shell.CurrentPage is QuotationListViewModel { Rows.Count: 1 });
        var list = (QuotationListViewModel)ctx.Shell.CurrentPage!;
        list.Selected = list.Rows[0];
        Dispatcher.UIThread.RunJobs();
        ctx.Window.FocusManager?.ClearFocus();
        Press(ctx.Window, Key.P, MacSupport.IsMac ? RawInputModifiers.Meta : RawInputModifiers.Control);
        await UiHelpers.WaitUntil(() => ctx.Launcher.Printed.Count == 2);

        // RM-2 (D): the row menu
        var headers = Headers(QuotationListView.BuildRowMenu(list, list.Rows[0]));
        Assert.Equal("Open", headers[0]);
        Assert.Contains("Print", headers);
        Assert.Contains("Copy PDF", headers);
        Assert.Contains("WhatsApp", headers);
        Assert.Contains("Duplicate", headers);
        Assert.Contains("Customer history", headers);
        await list.ShowCustomerHistoryAsync(list.Rows[0]);
        await UiHelpers.WaitUntil(() => list.HistoryPanel.History is not null);
        Assert.True(list.HistoryPanel.IsOpen);
        Assert.Equal(1, list.HistoryPanel.History!.Quotations);
    }

    [AvaloniaFact]
    public async Task Boxes_have_the_typing_menu_instead_of_cut_copy_paste()
    {
        using var ctx = await SetupAsync();
        var (editor, view) = await NewWithLineAsync(ctx);
        var box = view.GetVisualDescendants().OfType<TextBox>().First(t => t.IsEffectivelyVisible && !t.IsReadOnly);
        Assert.Null(box.ContextFlyout);                                                                    // SC-2
        Assert.Null(box.ContextMenu);

        box.Text = "steel rule";
        box.SelectionStart = 0;
        box.SelectionEnd = 10;
        var headers = Headers(TypingMenu.Build(box, 2));                                                    // RM-1 (1)
        foreach (var start in new[] { "Symbols", "Change case", "Insert a saved phrase", "Insert today's date" })
            Assert.Contains(headers, h => h.StartsWith(start, StringComparison.Ordinal));
        TypingMenu.ChangeCase(box, TypingMenu.TitleCase);
        Assert.Equal("Steel Rule", box.Text);
        box.SelectionStart = box.SelectionEnd = box.Text!.Length;
        box.CaretIndex = box.Text.Length;
        TypingMenu.Insert(box, " ±");
        Assert.Equal("Steel Rule ±", box.Text);
        Assert.Contains(ctx.Session.Config.SavedPhrases, p => p.StartsWith("Brand", StringComparison.Ordinal));

        // RM-1 (2): the line menu
        var line = Headers(view.BuildLineMenu(editor, editor.Lines[0]));
        Assert.Equal(["Change line", "Copy line below", "Move up", "Move down", "Discount for this line…", "Delivery for this line…", "Remove line"],
            line.Where(h => h != "Open product web page"));
        view.BuildLineMenu(editor, editor.Lines[0]).Items.OfType<MenuItem>().First(m => (string)m.Header! == "Copy line below").Command!.Execute(null);
        Assert.Equal(2, editor.Lines.Count);

        // RM-2 (C): the customer menu
        var customer = Headers(view.BuildCustomerMenu(editor));
        Assert.Equal("Customer history", customer[0]);
        Assert.Contains("Copy address", customer);
        Assert.Contains("Open in Customers page", customer);
        editor.IsDirty = false;
    }

    [AvaloniaFact]
    public async Task Back_from_another_app_the_box_keeps_the_cursor_and_pages_can_be_pinned()
    {
        using var ctx = await SetupAsync();
        var (editor, view) = await NewWithLineAsync(ctx);
        var box = view.GetVisualDescendants().OfType<TextBox>().First(t => t.IsEffectivelyVisible && !t.IsReadOnly);
        box.Focus();
        box.Text = "125";
        box.SelectionStart = box.SelectionEnd = 3;
        box.CaretIndex = 3;
        Dispatcher.UIThread.RunJobs();
        var kept = FocusKeeper.RememberForTest(ctx.Window);                                               // FB-1
        Assert.NotNull(kept);
        box.SelectAll(); // what the window did when it came back
        FocusKeeper.Restore(ctx.Window, kept!);
        Assert.Equal(3, box.CaretIndex);
        Assert.Equal(box.SelectionStart, box.SelectionEnd);
        editor.IsDirty = false;

        // RM-2 (F): pin a page to the top of the side menu
        var page = ctx.Shell.NavItems.First(n => n.Key == "today");
        Assert.Contains("Pin to top of the menu", Headers(ShellView.BuildNavMenu(ctx.Shell, page)));
        ctx.Shell.TogglePin("today");
        Assert.Equal("today", ctx.Shell.NavItems[0].Key);
        Assert.Equal("Pinned", ctx.Shell.NavItems[0].Section);
        Assert.Contains("Unpin", Headers(ShellView.BuildNavMenu(ctx.Shell, ctx.Shell.NavItems[0])));
        ctx.Shell.TogglePin("today");
        Assert.NotEqual("today", ctx.Shell.NavItems[0].Key);
    }
}
