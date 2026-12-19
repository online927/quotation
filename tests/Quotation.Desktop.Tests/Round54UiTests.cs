using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Quotation.Desktop.Controls;
using Quotation.Desktop.Services;
using Quotation.Desktop.ViewModels;
using Quotation.Desktop.Views;
using Avalonia;

namespace Quotation.Desktop.Tests;

/// <summary>Round 54: P&amp;F wheel, datasheet card, no hover on Save, gears moved, credit line, server ring, Help and page tips,
/// Maroon theme name, no Spacing choice.</summary>
public class Round54UiTests
{
    private static async Task Pump()
    {
        for (var i = 0; i < 5; i++) { Dispatcher.UIThread.RunJobs(); await Task.Delay(20); }
    }

    private static Button? Visible(Visual root, string name) =>
        root.GetVisualDescendants().OfType<Button>().SingleOrDefault(b => b.Name == name && b.IsEffectivelyVisible);

    [AvaloniaFact]
    public async Task PW1_the_mouse_wheel_steps_PF_in_round_tens()
    {
        using var ctx = await Round33UiTests.StartAsync();
        var (editor, _) = await Round33UiTests.NewQuotationAsync(ctx);
        editor.PackingForwarding = null;
        editor.StepPacking(1);
        Assert.Equal(10m, editor.PackingForwarding);
        editor.PackingForwarding = 37m;
        editor.StepPacking(1);
        Assert.Equal(40m, editor.PackingForwarding); // snaps up to the next round ten
        editor.PackingForwarding = 37m;
        editor.StepPacking(-1);
        Assert.Equal(30m, editor.PackingForwarding); // and down to the one below
        editor.StepPacking(-1);
        editor.StepPacking(-1);
        editor.StepPacking(-1);
        Assert.Null(editor.PackingForwarding); // never below zero
        editor.PackingForwardingPercent = 5m;
        editor.StepPacking(1);
        Assert.Null(editor.PackingForwardingPercent); // a percent becomes an amount
    }

    [AvaloniaFact]
    public async Task ST2_GM1_no_hover_text_on_save_and_the_gears_moved()
    {
        using var ctx = await Round33UiTests.StartAsync();
        var (editor, view) = await Round33UiTests.NewQuotationAsync(ctx);
        await Pump();
        foreach (var name in new[] { "SaveAsPdfButton", "DownloadPdfButton" })
            if (view.FindControl<Button>(name) is { } b) Assert.Null(ToolTip.GetTip(b));
        // The columns gear is on the top bar (between the user and log out), only on the quotation page.
        var viewGear = Visible(ctx.Window, "ViewGearButton");
        Assert.NotNull(viewGear);
        Assert.Null(view.FindControl<Button>("ViewGearButton"));
        var bar = viewGear!.GetVisualParent<StackPanel>()!;
        var order = bar.Children.Select(c => c.Name).ToList();
        Assert.True(order.IndexOf("UserMenuButton") < order.IndexOf("ViewGearButton") && order.IndexOf("ViewGearButton") < order.IndexOf("LogoutButton"));
        // The Enter-steps gear sits where the settings gear was, before the date.
        var stepGear = view.FindControl<Button>("StepGearButton")!;
        var datePill = view.FindControl<Control>("DatePill")!;
        Assert.Same(stepGear.GetVisualParent(), datePill.GetVisualParent());
        editor.IsDirty = false;
        ctx.Shell.Navigate("history");
        await UiHelpers.WaitUntil(() => ctx.Shell.CurrentPage is QuotationListViewModel);
        await Pump();
        Assert.Null(Visible(ctx.Window, "ViewGearButton"));
    }

    [AvaloniaFact]
    public async Task CL1_SR1_credit_line_on_the_F1_card_and_a_red_ring_without_the_server()
    {
        using var ctx = await Round33UiTests.StartAsync();
        var credit = ctx.Window.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Name == "CreditLineText");
        Assert.Equal("Quotations • Inspired by Excel, Books and Tally", credit.Text);
        Assert.False(credit.IsEffectivelyVisible);
        ctx.Shell.ShowShortcuts = true;
        await Pump();
        Assert.True(credit.IsEffectivelyVisible);
        ctx.Shell.ShowShortcuts = false;
        var chip = ctx.Window.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "StatusChip");
        Assert.DoesNotContain("noserver", chip.Classes);
        ctx.Shell.ServerReachable = false;
        await Pump();
        Assert.Contains("noserver", chip.Classes);
        ctx.Shell.ServerReachable = true;
        await Pump();
        Assert.DoesNotContain("noserver", chip.Classes);
    }

    [AvaloniaFact]
    public async Task GD1_C_the_question_mark_shows_tips_for_the_page_and_Esc_closes_them()
    {
        using var ctx = await Round33UiTests.StartAsync();
        var card = ctx.Window.GetVisualDescendants().OfType<Border>().Single(b => b.Name == "PageTipsCard");
        Assert.False(card.IsVisible);
        Visible(ctx.Window, "PageTipsButton")!.Command!.Execute(null);
        await Pump();
        Assert.True(card.IsVisible);
        Assert.Equal("On this page: Dashboard", ctx.Shell.PageTipsTitle);
        Assert.NotEmpty(ctx.Shell.CurrentTips.Tips);
        ctx.Window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
        ctx.Window.KeyRelease(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
        await Pump();
        Assert.False(ctx.Shell.ShowPageTips);
        Assert.IsType<DashboardViewModel>(ctx.Shell.CurrentPage); // Esc only closed the tips
        // On the quotation page the tips are the quotation ones, and "Open Help →" opens My Settings › Help there.
        var (editor, _) = await Round33UiTests.NewQuotationAsync(ctx);
        ctx.Shell.TogglePageTipsCommand.Execute(null);
        Assert.Contains("Quotation", ctx.Shell.PageTipsTitle);
        editor.IsDirty = false;
        await ctx.Shell.OpenHelpCommand.ExecuteAsync(null);
        await UiHelpers.WaitUntil(() => ctx.Shell.CurrentPage is MySettingsViewModel { HelpOpen: true });
        var mine = (MySettingsViewModel)ctx.Shell.CurrentPage!;
        Assert.Equal("quote", mine.SelectedTopic!.Id);
        Assert.False(ctx.Shell.ShowPageTips);
    }

    [AvaloniaFact]
    public async Task GD1_A_help_is_a_folded_card_in_My_Settings_with_search_topics_and_Esc_back()
    {
        using var ctx = await Round33UiTests.StartAsync();
        ctx.Shell.Navigate("mysettings");
        await UiHelpers.WaitUntil(() => ctx.Shell.CurrentPage is MySettingsViewModel);
        var mine = (MySettingsViewModel)ctx.Shell.CurrentPage!;
        await Pump();
        var view = ctx.Window.FindDescendantOfType<MySettingsView>()!;
        Assert.True(mine.HelpFolded);
        Assert.False(view.FindControl<StackPanel>("HelpCardBody")!.IsVisible);
        Assert.DoesNotContain(mine.HelpTopics, t => t.AdminOnly); // ravi is not an admin
        mine.ToggleHelpFoldCommand.Execute(null);
        await Pump();
        Assert.True(view.FindControl<StackPanel>("HelpCardBody")!.IsEffectivelyVisible);
        mine.HelpSearch = "seal";
        Assert.Contains(mine.ShownTopics, t => t.Id == "save");
        mine.HelpSearch = "zzzz-nothing";
        Assert.True(mine.NoTopicFound);
        mine.HelpSearch = "";
        mine.ShowTopicCommand.Execute(mine.HelpTopics.First(t => t.Id == "lines"));
        await Pump();
        Assert.True(mine.HelpOpen);
        Assert.Equal("My Settings › Help", mine.Title);
        Assert.False(view.FindControl<Grid>("SettingsLayout")!.IsVisible);
        Assert.Equal("Lines: add, change, move", view.FindControl<TextBlock>("HelpArticleTitle")!.Text);
        Assert.True(mine.HasNextTopic);
        mine.ShowNextTopicCommand.Execute(null);
        Assert.Equal("paste", mine.SelectedTopic!.Id);
        // "Keyboard shortcuts" opens the F1 card
        mine.ShowTopicCommand.Execute(mine.HelpTopics.First(t => t.Id == HelpContent.KeysTopic));
        Assert.True(ctx.Shell.ShowShortcuts);
        ctx.Shell.ShowShortcuts = false;
        // Esc goes back to the settings, not away from My Settings
        ctx.Window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
        ctx.Window.KeyRelease(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
        await Pump();
        Assert.False(mine.HelpOpen);
        Assert.Same(mine, ctx.Shell.CurrentPage);
    }

    [AvaloniaFact]
    public void GD1_help_text_shows_bold_words_and_key_caps()
    {
        var text = new HelpText { Markup = "**Save** with [Ctrl+S] now" };
        var inlines = text.Inlines!.ToList();
        Assert.Contains(inlines, i => i is Avalonia.Controls.Documents.Run { Text: "Save", FontWeight: Avalonia.Media.FontWeight.SemiBold });
        Assert.Equal(2, inlines.OfType<Avalonia.Controls.Documents.InlineUIContainer>().Count());
        Assert.All(HelpContent.Topics, t => Assert.NotEmpty(t.Steps));
        Assert.Contains(HelpContent.Topics, t => t.AdminOnly);
    }

    [AvaloniaFact]
    public void TN2_SP1_the_theme_is_called_Maroon_and_there_is_no_spacing_choice()
    {
        Assert.Equal("Maroon", ThemeNames.Of(Contracts.AppTheme.GlassMaroon));
        Assert.Null(typeof(MySettingsViewModel).GetProperty("SpacingIndex"));
    }

    [AvaloniaFact]
    public void DA1_the_datasheet_name_stays_on_one_line_above_its_buttons()
    {
        var view = new ProductsView();
        var name = view.FindControl<TextBlock>("DatasheetName")!;
        Assert.Equal(Avalonia.Media.TextWrapping.NoWrap, name.TextWrapping);
        Assert.Equal(Avalonia.Media.TextTrimming.CharacterEllipsis, name.TextTrimming);
        var buttons = view.FindControl<StackPanel>("DatasheetButtons")!;
        Assert.Equal(Avalonia.Layout.Orientation.Horizontal, buttons.Orientation);
        Assert.Equal(3, buttons.Children.Count);
    }
}
