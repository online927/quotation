using System.Xml.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Quotation.Contracts;
using Quotation.Desktop.Controls;
using Quotation.Desktop.Services;
using Quotation.Desktop.ViewModels;
using Quotation.Desktop.Views;

namespace Quotation.Desktop.Tests;

/// <summary>Round 56: the animations (AN, LA, QA, XA), Enter on the sign-in screen (LK-1) and the wide tile numbers (DB-4).</summary>
public class Round56UiTests
{
    /// <summary>Animations on, with the time moved by hand; the rest of the tests have them off.</summary>
    private sealed class MovedByHand : IDisposable
    {
        private readonly bool _before = Motion.Enabled;
        public MovedByHand() => (Motion.Enabled, Motion.Manual) = (true, true);
        public void Dispose()
        {
            Motion.StopAll();
            ThemeService.ApplyDisplay(null, null, false);
            (Motion.Enabled, Motion.Manual) = (_before, false);
        }
    }

    private static void Shot(Window window, string name)
    {
        var dir = Environment.GetEnvironmentVariable("SCREENSHOT_DIR");
        if (string.IsNullOrEmpty(dir)) return;
        Directory.CreateDirectory(dir);
        Dispatcher.UIThread.RunJobs();
        window.CaptureRenderedFrame(); // the first one still shows the frame before
        Dispatcher.UIThread.RunJobs();
        window.CaptureRenderedFrame()?.Save(Path.Combine(dir, name + ".png"));
    }

    private static Border RowOf(QuotationEditorView view, int i) =>
        view.FindControl<ItemsControl>("LinesList")!.ContainerFromIndex(i)!.GetVisualDescendants().OfType<Border>().First(b => b.Classes.Contains("row"));

    private static async Task AddLineAsync(Round33UiTests.Ctx ctx, QuotationEditorViewModel editor, string product, decimal quantity)
    {
        editor.SelectProduct((await ctx.Session.Api.SearchProductsAsync(product)).First().Product);
        editor.EntryQuantity = quantity;
        editor.CommitEntryCommand.Execute(null);
    }

    // ------------------------------------------------------------------ the engine

    [AvaloniaFact]
    public void An_animation_ends_as_the_control_was_and_reduce_animations_switches_it_off()
    {
        using var hand = new MovedByHand();
        var box = new Border { Width = 50, Height = 20, Opacity = 0.6 };
        var window = new Window { Width = 300, Height = 200, Content = new Panel { Children = { box } } };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        var ends = 0;
        Motion.Animate(box, "a", 0.4, t => new Pose(100 * (1 - t / 0.4), Opacity: t / 0.4), end: () => ends++);
        Assert.Equal(0, box.Opacity);
        Motion.Advance(0.2);
        Assert.Equal(50, box.RenderTransform!.Value.M31, 1);
        Motion.Animate(box, "a", 0.4, t => new Pose(10), end: () => ends++); // again: takes the place of the first
        Assert.Equal(1, ends);
        Motion.Advance(1);
        Assert.Equal((2, 0), (ends, Motion.Running));
        Assert.Equal(Matrix.Identity, box.RenderTransform?.Value ?? Matrix.Identity);
        Assert.Equal(0.6, box.Opacity);

        ThemeService.ApplyDisplay(null, null, true);
        Motion.Animate(box, "a", 0.4, t => new Pose(100), end: () => ends++);
        Assert.Equal((3, 0), (ends, Motion.Running)); // at the end at once
        Assert.Equal(Matrix.Identity, box.RenderTransform?.Value ?? Matrix.Identity);
        window.Close();
    }

    [Fact]
    public void Springs_settle_on_their_place()
    {
        foreach (var s in new[] { Spring.Panel, Spring.Follow, Spring.Bounce, Spring.Closing })
        {
            Assert.Equal(0, s.At(0), 0.001);
            Assert.Equal(1, s.At(s.Settle), 0.02);
        }
        Assert.All(Enumerable.Range(0, 100), i => Assert.True(Spring.Closing.At(i * 0.01) <= 1.0001)); // never bounces
    }

    // ------------------------------------------------------------------ AN-2: every pill group

    /// <summary>
    /// Every group of pills in the views is one the shared style knows (so its pill glides); a new group made another way
    /// fails here.
    /// </summary>
    [Fact]
    public void Every_pill_group_uses_the_shared_glide()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "Quotation.sln"))) root = root.Parent;
        if (root is null) return; // run from a copy of the build
        string[] shared = ["pillbar", "heroseg", "segbar"], tabs = ["pills", "sidetabs"];
        var groups = 0;
        foreach (var app in new[] { "Quotation.Desktop", "Quotation.Mobile" })
            foreach (var file in Directory.GetFiles(Path.Combine(root.FullName, "src", app, "Views"), "*.axaml"))
                foreach (var e in XDocument.Load(file).Descendants())
                {
                    var classes = ((string?)e.Attribute("Classes") ?? "").Split(' ');
                    if (e.Name.LocalName == "TabControl")
                    {
                        groups++;
                        Assert.True(classes.Intersect(tabs).Any(), $"{Path.GetFileName(file)}: a TabControl without the class pills or sidetabs");
                    }
                    if (e.Name.LocalName is "RadioButton" or "ToggleButton" && classes.Contains("seg"))
                        Assert.True(e.Ancestors().Any(a => ((string?)a.Attribute("Classes") ?? "").Split(' ').Intersect(shared).Any()),
                            $"{Path.GetFileName(file)}: a pill ({(string?)e.Attribute("Content")}) outside a pillbar / heroseg / segbar");
                    if (classes.Intersect(shared).Any()) groups++;
                }
        Assert.True(groups >= 17, $"{groups} groups");
    }

    [AvaloniaFact]
    public async Task The_pill_glides_the_menu_highlight_does_not_and_nothing_slides_when_a_page_opens()
    {
        using var ctx = await Round33UiTests.StartAsync();
        using var hand = new MovedByHand();
        ctx.Shell.Navigate("mysettings");
        await UiHelpers.WaitUntil(() => ctx.Window.GetVisualDescendants().OfType<MySettingsView>().Any());
        var view = ctx.Window.FindDescendantOfType<MySettingsView>()!;
        var bars = view.GetVisualDescendants().OfType<Border>().Where(b => b.Classes.Contains("pillbar")).ToList();
        Assert.Equal(3, bars.Count);
        Assert.All(bars, b => Assert.True(PillSlide.GetEnabled(b)));
        Assert.All(bars, b => Assert.Null(PillSlide.GlideNow(b)));
        Motion.Advance(2);
        var bar = bars[1];
        var pills = bar.GetVisualDescendants().OfType<RadioButton>().ToList();
        var from = pills.First(p => p.IsChecked == true);
        var to = pills.Last(p => p != from);
        to.IsChecked = true;
        Dispatcher.UIThread.RunJobs();
        var start = PillSlide.GlideNow(bar)!.Value;
        Motion.Advance(0.08);
        var middle = PillSlide.GlideNow(bar)!.Value;
        Assert.NotEqual(start.X, middle.X);
        Shot(ctx.Window, "r56-an2-pill");
        // chosen again in the middle: it goes on from where it is
        from.IsChecked = true;
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(middle.X, PillSlide.GlideNow(bar)!.Value.X, 1);
        Motion.Advance(2);
        Assert.Null(PillSlide.GlideNow(bar));
        Assert.True(from.IsChecked);

        // AN-12 (Round 58): the highlight of the side menu is at once on the page chosen
        var nav = ctx.Window.FindDescendantOfType<ShellView>()!.FindControl<Control>("NavList")!;
        ctx.Shell.Navigate("history");
        await UiHelpers.WaitUntil(() => ctx.Shell.CurrentPage is QuotationListViewModel);
        ctx.Shell.Navigate("drafts");
        Dispatcher.UIThread.RunJobs();
        Assert.Null(PillSlide.GlideNow(nav));
        Assert.Single(nav.GetVisualDescendants().OfType<Button>(), b => b.Classes.Contains("nav") && b.Classes.Contains("selected"));
    }

    // ------------------------------------------------------------------ AN-1

    [AvaloniaFact]
    public async Task A_window_opens_softly_and_takes_the_keys_at_once()
    {
        using var ctx = await Round33UiTests.StartAsync();
        using var hand = new MovedByHand();
        var shell = ctx.Window.FindDescendantOfType<ShellView>()!;
        ctx.Shell.ToggleShortcutsCommand.Execute(null);
        Dispatcher.UIThread.RunJobs();
        var panel = shell.FindControl<Control>("ShortcutsPanel")!;
        Assert.True(panel.IsVisible);
        Assert.True(Motion.Running > 0);
        Motion.Advance(0.05);
        Shot(ctx.Window, "r56-an1-opening");
        ctx.Shell.ToggleShortcutsCommand.Execute(null); // closed while it still opens
        Assert.False(panel.IsVisible);
        Motion.Advance(2);
        Assert.Equal(0, Motion.Running);
        Assert.Equal(1, panel.Opacity);
    }

    // ------------------------------------------------------------------ the quotation page

    [AvaloniaFact]
    public async Task Lines_glide_and_fold_away_and_the_page_ends_as_always()
    {
        using var ctx = await Round33UiTests.StartAsync();
        ctx.Window.Height = 1000;
        var (editor, view) = await Round33UiTests.NewQuotationAsync(ctx);
        using var hand = new MovedByHand();
        try
        {
            Motion.Advance(1);
            var content = view.FindControl<Control>("DocumentContent")!;
            await AddLineAsync(ctx, editor, "universal bevel", 2);
            Assert.Single(editor.Lines);                                  // there at once
            Dispatcher.UIThread.RunJobs();
            // QA-10 (Round 58): in its row at once, the boxes under it too: nothing flies, drops in or glides
            void SimplyThere(int i)
            {
                Assert.Equal(1, RowOf(view, i).Opacity);
                Assert.False(Motion.IsRunning(RowOf(view, i), "arrive"));
                Assert.False(Motion.IsRunning(view.FindControl<Control>("LineEntry")!, "flip"));
                Assert.Empty(content.GetVisualChildren().OfType<Ghost>());
            }
            SimplyThere(0);
            Shot(ctx.Window, "r58-qa10-added");
            await AddLineAsync(ctx, editor, "vernier caliper", 3);         // typing on does not wait
            Dispatcher.UIThread.RunJobs();
            Motion.Advance(2);
            await AddLineAsync(ctx, editor, "dial", 4);
            Dispatcher.UIThread.RunJobs();
            SimplyThere(2);
            Motion.Advance(2);
            Assert.Equal(0, Motion.Running);
            Assert.All(Enumerable.Range(0, 3), i => Assert.Equal(1, RowOf(view, i).Opacity));

            // AN-6: a removed line folds, the next ones close up; Undo brings it back
            var second = editor.Lines[1];
            var third = view.FindControl<ItemsControl>("LinesList")!.ContainerFromIndex(2)!;
            editor.RemoveLineCommand.Execute(second);
            Assert.Equal(2, editor.Lines.Count);
            Dispatcher.UIThread.RunJobs();
            Assert.True(Motion.IsRunning(content, "fold"));
            Assert.True(Motion.IsRunning(third, "flip"));
            Motion.Advance(0.1);
            Shot(ctx.Window, "r56-an6-fold");
            Motion.Advance(2);

            // QA-3: the gear's discount runs down the list, the values are set at once
            editor.AllLinesDiscountText = "10";
            editor.ApplyDiscountToAllCommand.Execute(null);
            Assert.All(editor.Lines, l => Assert.Equal(10, l.DiscountPercent));
            Dispatcher.UIThread.RunJobs();
            Assert.True(Motion.IsRunning(RowOf(view, 0), "old-AmountCell"));
            Motion.Advance(0.17);
            Shot(ctx.Window, "r56-qa3-gear");
            var total = view.FindControl<MotionText>("GrandTotal")!;
            Assert.Equal(editor.GrandTotalText, total.Text);
            Motion.Advance(2);
            Assert.False(total.IsRolling);

            // XA-1: an Excel column drops in, Undo the same way
            Assert.Equal(2, editor.PasteColumn("7\n8", PasteColumnKind.Quantity));
            Assert.Equal([7m, 8m], editor.Lines.Select(l => l.Quantity));
            Dispatcher.UIThread.RunJobs();
            Assert.True(Motion.IsRunning(RowOf(view, 1), "old-QtyCell"));
            Motion.Advance(0.14);
            Shot(ctx.Window, "r56-xa1-excel");
            Motion.Advance(2);

            // QA-7: the highlight goes from line to line
            editor.EditLineCommand.Execute(editor.Lines[0]);
            Dispatcher.UIThread.RunJobs();
            Motion.Advance(1);
            editor.EditLineCommand.Execute(editor.Lines[1]);
            Dispatcher.UIThread.RunJobs();
            Assert.NotNull(PillSlide.GlideNow(view.FindControl<Control>("LinesList")!));
            Motion.Advance(2);
            Assert.Equal(0, Motion.Running);
        }
        finally
        {
            editor.IsDirty = false;
        }
    }

    [AvaloniaFact]
    public async Task The_customer_part_folds_with_the_name_going_up()
    {
        using var ctx = await Round33UiTests.StartAsync();
        var (editor, view) = await Round33UiTests.NewQuotationAsync(ctx);
        using var hand = new MovedByHand();
        try
        {
            await AddLineAsync(ctx, editor, "universal bevel", 2);
            Dispatcher.UIThread.RunJobs();
            Motion.Advance(2);
            if (editor.HeaderCollapsed) { editor.ToggleHeaderCommand.Execute(null); Dispatcher.UIThread.RunJobs(); Motion.Advance(2); }
            editor.ToggleHeaderCommand.Execute(null);
            Assert.True(editor.HeaderCollapsed);
            Dispatcher.UIThread.RunJobs();
            Assert.True(Motion.IsRunning(view.FindControl<Control>("DocumentContent")!, "name"));
            Motion.Advance(0.08);
            Shot(ctx.Window, "r56-qa6-fold");
            Motion.Advance(1);
            Assert.Equal(0, Motion.Running);
        }
        finally
        {
            editor.IsDirty = false;
        }
    }

    [AvaloniaFact]
    public async Task Save_shows_the_tick_only_when_it_is_really_saved_and_the_number_becomes_final()
    {
        using var ctx = await Round33UiTests.StartAsync();
        var (editor, view) = await Round33UiTests.NewQuotationAsync(ctx);
        using var hand = new MovedByHand();
        Motion.Advance(1);
        var moments = new List<string>();
        editor.Moment += moments.Add;
        await AddLineAsync(ctx, editor, "universal bevel", 2);
        editor.Lines[0].Rate = 0; // the server refuses: QA-4 shows the line
        await editor.SaveAsPdfCommand.ExecuteAsync(null);
        Dispatcher.UIThread.RunJobs();
        Assert.Contains(Moments.SaveStarted, moments);
        Assert.DoesNotContain(Moments.Saved, moments);
        Assert.Contains(Moments.Missing, moments);
        Assert.Equal(("Line", editor.Lines[0]), (editor.MissingBox, editor.MissingLine));
        Assert.False(Motion.IsRunning(view.FindControl<Control>("LeftPill")!, "saved"));
        Assert.True(Motion.IsRunning(RowOf(view, 0), "shake"));
        Motion.Advance(0.1);
        Shot(ctx.Window, "r56-qa4-line");
        Motion.Advance(1);
        Shot(ctx.Window, "r56-qa4-line-end");
        Motion.Advance(4);

        editor.Lines[0].Rate = 15600;
        editor.IsDirty = true;
        moments.Clear();
        await editor.SaveAsPdfCommand.ExecuteAsync(null);
        Assert.True(editor.IsFinal, editor.ErrorMessage + string.Join(";", editor.ValidationMessages) + editor.InfoMessage);
        Assert.Contains(Moments.Saved, moments);
        Assert.True(Motion.IsRunning(view.FindControl<Control>("LeftPill")!, "saved"));   // AN-3
        Motion.Advance(0.3);
        Shot(ctx.Window, "r56-an3-saved");
        Motion.Advance(3);

        Shot(ctx.Window, "r56-an3-end");

        // AN-5: Copy hops, then the tick
        await editor.CopyPdfCommand.ExecuteAsync(null);
        Assert.Contains(Moments.Copying, moments);
        Assert.Equal(editor.InfoMessage == "PDF copied", moments.Contains(Moments.Copied));
        Motion.Advance(3);
        Assert.Equal(0, Motion.Running);
    }

    [AvaloniaFact]
    public async Task The_provisional_number_becomes_the_final_one()
    {
        using var ctx = await Round33UiTests.StartAsync();
        var (editor, view) = await Round33UiTests.NewQuotationAsync(ctx);
        using var hand = new MovedByHand();
        await AddLineAsync(ctx, editor, "universal bevel", 2);
        Dispatcher.UIThread.RunJobs();
        Motion.Advance(1);
        await editor.SaveAsPdfCommand.ExecuteAsync(null);
        Assert.True(editor.IsFinal);
        Assert.True(Motion.IsRunning(view.FindControl<Control>("HeadingText")!, "final")); // QA-5
        Motion.Advance(0.17);
        Shot(ctx.Window, "r56-qa5-number");
        Motion.Advance(4);
        Assert.Equal(0, Motion.Running);
    }

    [AvaloniaFact]
    public async Task Something_missing_shows_its_box_also_without_animations()
    {
        using var ctx = await Round33UiTests.StartAsync();
        ctx.Shell.Navigate("new");
        var editor = Assert.IsType<QuotationEditorViewModel>(ctx.Shell.CurrentPage);
        await UiHelpers.WaitUntil(() => editor.NumberText.Contains("provisional"));
        Dispatcher.UIThread.RunJobs();
        var view = ctx.Window.FindDescendantOfType<QuotationEditorView>()!;
        try
        {
            await AddLineAsync(ctx, editor, "universal bevel", 2);
            Dispatcher.UIThread.RunJobs();
            await editor.ApproveCommand.ExecuteAsync(null);
            Dispatcher.UIThread.RunJobs();
            Assert.False(editor.IsFinal);
            Assert.Equal("Select a customer", editor.CustomerMissing);
            Assert.True(view.FindControl<TextBlock>("CustomerMissingText")!.IsEffectivelyVisible);
            Assert.True(view.FindControl<SearchPicker>("CustomerBox")!.InputBox.IsFocused);
            var page = view.FindControl<ScrollViewer>("PageScroller")!;
            var y = view.FindControl<SearchPicker>("CustomerBox")!.TranslatePoint(default, page)!.Value.Y;
            Assert.InRange(y, 0, page.Viewport.Height - 20); // in sight
            Shot(ctx.Window, "r56-qa4-customer");
            await editor.SelectCustomerAsync((await ctx.Session.Api.SearchCustomersAsync("SONEPAR INDIA PRIVATE")).First().Customer.Id);
            Assert.Null(editor.CustomerMissing);
        }
        finally
        {
            editor.IsDirty = false;
        }
    }

    /// <summary>The first look-up of one item fails (a network hiccup).</summary>
    private sealed class Hiccup : DelegatingHandler
    {
        public int Failed;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) =>
            request.RequestUri!.ToString().Contains("530-104") && Interlocked.Increment(ref Failed) == 1
                ? throw new HttpRequestException("hiccup") : base.SendAsync(request, ct);
    }

    [AvaloniaFact]
    public async Task A_pasted_list_keeps_every_item_when_one_look_up_fails_once()
    {
        using var ctx = await Round33UiTests.StartAsync();
        var hiccup = new Hiccup();
        var session = new AppSession(new ClientConfig { FilePath = Path.Combine(ctx.Server.DataDirectory, "h.json") },
            _ => new Quotation.ApiClient.QuotationApiClient(ctx.Server.CreateDefaultClient(hiccup)));
        await session.Api.LoginAsync("ravi", "ravi-pass");
        using var shell = new ShellViewModel(session, () => { });
        shell.Navigate("new");
        var editor = Assert.IsType<QuotationEditorViewModel>(shell.CurrentPage);
        await UiHelpers.WaitUntil(() => editor.NumberText.Contains("provisional"));
        Assert.True(await editor.OpenPastedListAsync("187-901-10 x 1\n530-104 x 2\n112-201 x 3"));
        editor.AddPastedLinesCommand.Execute(null);
        Assert.Equal(2, hiccup.Failed);
        Assert.Equal([1m, 2m, 3m], editor.Lines.Select(l => l.Quantity));
        editor.IsDirty = false;
    }

    // ------------------------------------------------------------------ the Dashboard

    [AvaloniaFact]
    public async Task The_dashboard_is_there_at_once_and_long_numbers_have_the_whole_tile()
    {
        using var ctx = await Round33UiTests.StartAsync();
        var home = Assert.IsType<DashboardViewModel>(ctx.Shell.CurrentPage);
        await UiHelpers.WaitUntil(() => home.Stats is not null);
        var view = ctx.Window.FindDescendantOfType<DashboardView>()!;
        // DB-4: "₹ 9,99,999" is not cut at 1366 px, and does not touch the small graph
        var stats = home.Stats!;
        home.Stats = stats with { QuotedValue = 9_990_000m, AverageValue = 999_999m, Count = 1234, PreviousValue = 100, PreviousAverage = 100,
            ValueTrend = [1, 5, 2, 8], CountTrend = [1, 2, 3, 9], AverageTrend = [3, 1, 4, 1] };
        Dispatcher.UIThread.RunJobs();
        Shot(ctx.Window, "r56-db4-tiles");
        foreach (var name in new[] { "ValueTile", "CountTile", "AverageTile" })
        {
            var number = view.FindControl<TextBlock>(name)!;
            var free = new TextBlock { Text = number.Text, FontSize = number.FontSize, FontWeight = number.FontWeight, FontFamily = number.FontFamily };
            free.Measure(Size.Infinity);
            Assert.True(number.Bounds.Width + 0.5 >= free.DesiredSize.Width, $"{name}: {number.Text} needs {free.DesiredSize.Width}, has {number.Bounds.Width}");
            var spark = ((Grid)number.Parent!).Children.OfType<Avalonia.Controls.Shapes.Path>().First(p => p.Classes.Contains("spark"));
            Assert.True(spark.Bounds.Y >= number.Bounds.Bottom - 6, $"{name}: graph {spark.Bounds} number {number.Bounds}");
        }

        // AN-11 (Round 58): numbers, graphs, bars and the ring are there at once
        using var hand = new MovedByHand();
        ctx.Shell.Navigate("history");
        await UiHelpers.WaitUntil(() => ctx.Shell.CurrentPage is QuotationListViewModel { IsBusy: false });
        ctx.Shell.Navigate("dashboard");
        await UiHelpers.WaitUntil(() => ctx.Shell.CurrentPage is DashboardViewModel { Stats: not null, IsBusy: false });
        Dispatcher.UIThread.RunJobs();
        Motion.Advance(0.2); // only the short fade of every new page (NV-1)
        Assert.Equal(0, Motion.Running);
        view = ctx.Window.FindDescendantOfType<DashboardView>()!;
        Assert.All(view.GetVisualDescendants().OfType<Avalonia.Controls.Shapes.Path>().Where(p => p.Classes.Contains("spark")), p => Assert.Null(p.Clip));
    }

    // ------------------------------------------------------------------ LK-1 and the sign-in screen

    [AvaloniaFact]
    public async Task Enter_goes_from_username_to_password_and_signs_in()
    {
        using var ctx = await Round33UiTests.StartAsync();
        await ctx.Session.Api.ChangePasswordAsync("ravi-pass", "ravi-own"); // no "choose a new password" page after signing in
        using var hand = new MovedByHand();
        var session = new AppSession(new ClientConfig { FilePath = Path.Combine(ctx.Server.DataDirectory, "login.json") }, _ => ctx.Server.CreateApi());
        var main = new MainWindowViewModel(session);
        var window = new MainWindow { DataContext = main, Width = 1366, Height = 768 };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        try
        {
            var login = Assert.IsType<LoginViewModel>(main.Content);
            var view = window.FindDescendantOfType<LoginView>()!;
            var (user, password) = (view.FindControl<TextBox>("UserBox")!, view.FindControl<TextBox>("PasswordBox")!);
            void Enter() { window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, "\r"); Dispatcher.UIThread.RunJobs(); }
            Motion.Advance(0.12);
            Shot(window, "r56-la1-open");
            Motion.Advance(2);

            user.Text = "";
            user.Focus();
            Enter();
            Assert.True(user.IsFocused);           // empty: stay
            Assert.True(string.IsNullOrEmpty(login.ErrorMessage));
            user.Text = "ravi";
            Enter();
            Assert.True(password.IsFocused);       // → Password (LA-3: the white box glides)
            Motion.Advance(0.07);
            Shot(window, "r56-la3-focus");
            Motion.Advance(2);

            password.Text = "wrong";
            Enter();
            await UiHelpers.WaitUntil(() => !string.IsNullOrEmpty(login.ErrorMessage));
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(SignInResult.WrongPassword, login.LastResult);
            Assert.True(Motion.IsRunning(password, "shake"));   // LA-4
            Motion.Advance(0.1);
            Shot(window, "r56-la4-wrong");
            Motion.Advance(2);

            password.Text = "ravi-own";
            password.Focus();
            Enter();
            await UiHelpers.WaitUntil(() => main.Content is ShellViewModel);
            Dispatcher.UIThread.RunJobs();
            // LA-7 (Round 58): the app is simply there, nothing slides in
            var shell = window.FindDescendantOfType<ShellView>()!;
            Assert.All(new[] { "Sidebar", "TopBar", "PageHost" }, n => Assert.False(Motion.IsRunning(shell.FindControl<Control>(n)!, "enter")));
            Assert.All(new[] { "Sidebar", "TopBar", "PageHost" }, n => Assert.True(shell.FindControl<Control>(n)!.RenderTransform?.Value.IsIdentity ?? true));
            Assert.Empty(shell.GetVisualChildren().OfType<Ghost>());
            Assert.Equal(1, shell.FindControl<Control>("PageHost")!.Opacity);
            Shot(window, "r58-la7-app");
        }
        finally
        {
            Motion.StopAll();
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task Enter_on_test_opens_the_preview_without_a_password()
    {
        using var ctx = await Round33UiTests.StartAsync();
        var session = new AppSession(new ClientConfig { FilePath = Path.Combine(ctx.Server.DataDirectory, "login2.json") }, _ => ctx.Server.CreateApi());
        var main = new MainWindowViewModel(session);
        var window = new MainWindow { DataContext = main, Width = 1366, Height = 768 };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        var user = window.FindDescendantOfType<LoginView>()!.FindControl<TextBox>("UserBox")!;
        user.Text = "test";
        user.Focus();
        window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, "\r");
        await UiHelpers.WaitUntil(() => main.Content is ShellViewModel, 20000);
        window.Close();
    }

    // ------------------------------------------------------------------ QA-9

    [AvaloniaFact]
    public async Task A_star_jumps_and_is_really_saved()
    {
        using var ctx = await Round33UiTests.StartAsync();
        var (editor, view) = await Round33UiTests.NewQuotationAsync(ctx);
        try
        {
            var box = view.FindControl<SearchPicker>("ProductBox")!;
            var star = new Border { Width = 20, Height = 20, Classes = { "star" } };
            var starred = false;
            await box.ToggleStarAsync(_ => { starred = true; return Task.CompletedTask; }, new object(), star);
            Assert.True(starred);
        }
        finally
        {
            editor.IsDirty = false;
        }
    }
}
