using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Quotation.Desktop.Controls;
using Quotation.Desktop.Services;
using Quotation.Desktop.ViewModels;
using Quotation.Desktop.Views;

namespace Quotation.Desktop.Tests;

/// <summary>Round 57: the glitches found in the animations of Round 56 (NV-1 … NV-4; NV-5 is in the phone's tests).</summary>
public class Round57UiTests
{
    private sealed class Moving : IDisposable
    {
        private readonly bool _before = Motion.Enabled;
        public Moving(bool byHand) => (Motion.Enabled, Motion.Manual) = (true, byHand);
        public void Dispose()
        {
            Motion.StopAll();
            (Motion.Enabled, Motion.Manual) = (_before, false);
        }
    }

    private static async Task AddAsync(Round33UiTests.Ctx ctx, QuotationEditorViewModel editor, string product)
    {
        editor.SelectProduct((await ctx.Session.Api.SearchProductsAsync(product)).First().Product);
        editor.EntryQuantity = 2;
        editor.CommitEntryCommand.Execute(null);
        Dispatcher.UIThread.RunJobs();
    }

    private static double DrawnAt(Visual v, Visual on)
    {
        var y = Ghost.RectOn(v, on)!.Value.Y;
        for (Visual? c = v; c is not null && c != on; c = c.GetVisualParent()) y += c.RenderTransform?.Value.M32 ?? 0;
        return y;
    }

    [AvaloniaFact]
    public async Task A_menu_click_shows_the_new_page_complete_and_never_two_pages()
    {
        using var ctx = await Round33UiTests.StartAsync();
        var product = (await ctx.Session.Api.SearchProductsAsync("universal bevel")).First().Product;
        for (var i = 0; i < 6; i++)
        {
            var (editor, _) = await Round33UiTests.NewQuotationAsync(ctx);
            editor.SelectProduct(product);
            editor.EntryQuantity = i + 1;
            editor.CommitEntryCommand.Execute(null);
            await editor.SaveAsync();
            editor.IsDirty = false;
        }
        using var moving = new Moving(byHand: false);
        var shell = ctx.Window.FindDescendantOfType<ShellView>()!;
        var host = shell.FindControl<TransitioningContentControl>("PageHost")!;
        var dir = Environment.GetEnvironmentVariable("SCREENSHOT_DIR");
        foreach (var key in new[] { "today", "drafts", "history", "today" })
        {
            ctx.Shell.Navigate(key);
            var watch = Stopwatch.StartNew();
            var (n, most) = (0, 0);
            while (watch.ElapsedMilliseconds < 700)
            {
                var at = watch.ElapsedMilliseconds;
                Dispatcher.UIThread.RunJobs();
                var frame = ctx.Window.CaptureRenderedFrame();
                if (!string.IsNullOrEmpty(dir) && n < 8) { Directory.CreateDirectory(dir); frame?.Save(Path.Combine(dir, $"r57-{key}-{n}-{at:000}.png")); }
                n++;
                var pages = host.GetVisualDescendants().OfType<QuotationListView>().Where(p => p.IsEffectivelyVisible).ToList();
                Assert.True(pages.Count <= 1, $"{key}: {pages.Count} pages at once");
                if (pages.Count == 0) continue;
                Assert.Same(ctx.Shell.CurrentPage, pages[0].DataContext);
                var rows = pages[0].FindControl<ItemsControl>("List")!.GetRealizedContainers().ToList();
                Assert.All(rows, r => Assert.Equal(1, r.Opacity)); // no row comes later than another
                most = Math.Max(most, rows.Count);
                await Task.Delay(8);
            }
            Assert.Equal(6, most);
            Assert.Null(PillSlide.GlideNow(shell.FindControl<Control>("NavList")!));
            Assert.Equal(0, Motion.Running);
        }
    }

    [AvaloniaFact]
    public async Task Items_entered_quickly_are_never_hidden_and_quick_deletes_do_not_jump()
    {
        using var ctx = await Round33UiTests.StartAsync();
        var (editor, view) = await Round33UiTests.NewQuotationAsync(ctx);
        using var moving = new Moving(byHand: true);
        try
        {
            Motion.Advance(1);
            var content = view.FindControl<Control>("DocumentContent")!;
            var list = view.FindControl<ItemsControl>("LinesList")!;
            Border Row(int i) => list.ContainerFromIndex(i)!.GetVisualDescendants().OfType<Border>().First(b => b.Classes.Contains("row"));
            await AddAsync(ctx, editor, "universal bevel");
            Motion.Advance(0.15);
            await AddAsync(ctx, editor, "caliper");
            // NV-2: the first item is on its way (its picture is drawn) or in its row, all the time
            var flights = () => content.GetVisualChildren().OfType<Ghost>().Count();
            Assert.Equal(2, flights());
            for (var i = 0; i < 40; i++)
            {
                Motion.Advance(1 / 60.0);
                var hidden = Enumerable.Range(0, 2).Count(r => Row(r).Opacity < 0.5);
                Assert.True(hidden <= flights(), $"frame {i}: {hidden} hidden, {flights()} flying");
            }
            foreach (var name in new[] { "micrometer", "dial", "universal bevel" }) { await AddAsync(ctx, editor, name); Motion.Advance(1); }

            // NV-3: the second delete goes on from where the lines are drawn
            var last = list.ContainerFromIndex(4)!;
            editor.RemoveLineCommand.Execute(editor.Lines[0]);
            Dispatcher.UIThread.RunJobs();
            Motion.Advance(0.05);
            var before = DrawnAt(last, content);
            editor.RemoveLineCommand.Execute(editor.Lines[0]);
            Dispatcher.UIThread.RunJobs();
            Assert.InRange(DrawnAt(last, content) - before, -1, 1);
            Assert.Equal(2, flights()); // both fold away
            Motion.Advance(2);
            Assert.Equal((0, 0), (Motion.Running, flights()));
            Assert.Equal(Ghost.RectOn(last, content)!.Value.Y, DrawnAt(last, content), 1);
        }
        finally { editor.IsDirty = false; }
    }

    [AvaloniaFact]
    public async Task After_a_star_the_keyboard_stays_where_the_user_went()
    {
        using var ctx = await Round33UiTests.StartAsync();
        var (editor, view) = await Round33UiTests.NewQuotationAsync(ctx);
        using var moving = new Moving(byHand: false);
        try
        {
            var box = view.FindControl<SearchPicker>("ProductBox")!;
            var quantity = view.FindControl<Control>("QtyBox")!;
            box.InputBox.Focus();
            Dispatcher.UIThread.RunJobs();
            var star = box.ToggleStarAsync(_ => Task.CompletedTask, new object(), new Border { Classes = { "star" } });
            await Task.Delay(60);
            quantity.Focus();
            await star;
            Dispatcher.UIThread.RunJobs();
            Assert.True(quantity.IsKeyboardFocusWithin);
            // still in the box: it keeps the keyboard, as always
            box.InputBox.Focus();
            await box.ToggleStarAsync(_ => Task.CompletedTask, new object(), new Border { Classes = { "star" } });
            Assert.True(box.InputBox.IsKeyboardFocusWithin);
        }
        finally { editor.IsDirty = false; }
    }
}
