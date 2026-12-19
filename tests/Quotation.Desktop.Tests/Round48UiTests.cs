using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Quotation.Contracts;
using Quotation.Core.Domain;
using Quotation.Desktop.Controls;
using Quotation.Desktop.Services;
using Quotation.Desktop.ViewModels;
using Quotation.Desktop.Views;

namespace Quotation.Desktop.Tests;

/// <summary>
/// Round 48: description box (DS-1), Unsaved animation (UA-1), 3 / 4 clicks (TC-1), Month button and paging (QH-1), modern
/// menus (RM-3), no background picture (BG-1), shared dictionary (SD-2), look fixes (UX-1), middle click (MC-2), View-only Save
/// (VO-1), Tally counts (TB-1), safety copies (BX-19), Copy PDF command (BX-2).
/// </summary>
public class Round48UiTests
{
    [AvaloniaFact]
    public async Task The_quotation_page_pieces_of_round_48()
    {
        using var ctx = await Round46UiTests.SetupAsync();
        var (editor, view) = await Round46UiTests.NewWithLineAsync(ctx);

        // DS-1: a description box gets the cursor at the end, nothing selected; a number box is selected
        var description = view.FindControl<TextBox>("DescriptionBox")!;
        description.Text = "Brand: Mitutoyo\nRange: 0-150";
        QuotationEditorView.SelectForTyping(description);
        Assert.Equal(description.Text.Length, description.CaretIndex);
        Assert.Equal(description.SelectionStart, description.SelectionEnd);

        // TC-1: 3 clicks = the line, 4 clicks = everything
        ClickSelect.Select(description, 20, 3);
        Assert.Equal("Range: 0-150", description.SelectedText);
        ClickSelect.Select(description, 2, 3);
        Assert.Equal("Brand: Mitutoyo", description.SelectedText);
        ClickSelect.Select(description, 2, 4);
        Assert.Equal(description.Text, description.SelectedText);

        // UA-1: the dot and its ring; MC-2: middle click always approves; TB-1: the menu counts' own class
        Assert.NotNull(view.FindControl<Avalonia.Controls.Shapes.Ellipse>("UnsavedRing"));
        Assert.NotNull(view.FindControl<Avalonia.Controls.Shapes.Ellipse>("UnsavedDot"));
        Assert.True(editor.MiddleClickApproves);
        Assert.Contains(ctx.Window.GetVisualDescendants().OfType<Border>(), b => b.Name == "NavCount" && b.Classes.Contains("navcount"));

        // UX-1 (10): the discount box is wide enough for its hint
        Assert.Equal(150, ctx.Window.FindDescendantOfType<ShellView>()!.FindControl<TextBox>("SubtotalDiscountBox")!.FindAncestorOfType<Grid>()!.ColumnDefinitions[0].Width.Value);

        // RM-3: icons and key caps in the line menu
        var menu = view.BuildLineMenu(editor, editor.Lines[0]);
        var change = menu.Items.OfType<MenuItem>().First();
        Assert.NotNull(change.Icon);
        Assert.NotNull(change.HeaderTemplate);
        Assert.Equal(["Ctrl", "↑"], MenuKit.Keys("Ctrl+Up").Select(k => k == "⌘" ? "Ctrl" : k));
        Assert.Contains(menu.Items.OfType<MenuItem>(), m => m.Classes.Contains("danger"));

        // BX-19: two unsaved screens keep two copies
        editor.KeepRecoveryCopy();
        var second = new QuotationEditorViewModel(ctx.Session, ctx.Shell); // a second screen (second window / Back history)
        await UiHelpers.WaitUntil(() => second.NumberText.Contains("provisional"));
        await second.SelectCustomerAsync((await ctx.Session.Api.SearchCustomersAsync("SONEPAR INDIA PRIVATE")).First().Customer.Id);
        second.SelectProduct((await ctx.Session.Api.SearchProductsAsync("universal bevel")).First().Product);
        second.CommitEntryCommand.Execute(null);
        second.KeepRecoveryCopy();
        Assert.Equal(2, RecoveryStore.For(ctx.Session.Config).LoadAll(ctx.Session.Api.CurrentUser!.Username).Count);
        second.IsDirty = false;
        second.KeepRecoveryCopy();
        Assert.Single(RecoveryStore.For(ctx.Session.Config).LoadAll(ctx.Session.Api.CurrentUser!.Username));
        editor.IsDirty = false;

        // BX-2: the Copy PDF command never contains the file name
        Assert.DoesNotContain(DocumentLauncher.ClipboardArguments, a => a.Contains(".pdf", StringComparison.Ordinal));
    }

    [AvaloniaFact]
    public async Task History_has_a_month_button_and_loads_more_at_the_end()
    {
        using var ctx = await Round46UiTests.SetupAsync();
        for (var i = 0; i < 3; i++)
        {
            var (e, _) = await Round46UiTests.NewWithLineAsync(ctx);
            await e.ApproveCommand.ExecuteAsync(null);
            e.IsDirty = false;
        }
        var size = QuotationListViewModel.PageSize;
        QuotationListViewModel.PageSize = 2;
        try
        {
            // the list without its screen (on screen a short list reaches its end at once and loads the rest by itself)
            var list = new QuotationListViewModel(ctx.Session, ctx.Shell, QuotationListPreset.History);
            await UiHelpers.WaitUntil(() => list is { IsBusy: false, Rows.Count: 2, TotalCount: 3 });
            Assert.True(list.HasMore);
            Assert.Equal("Showing 2 of 3 quotations", list.MoreText);
            Assert.Equal(2, list.MonthChoices.Count); // All months + this month
            Assert.Equal(3, list.MonthChoices[1].Count);
            await list.LoadMoreCommand.ExecuteAsync(null);
            Assert.Equal(3, list.Rows.Count);
            Assert.False(list.HasMore);

            list.MonthFilter = list.MonthChoices[1];
            await UiHelpers.WaitUntil(() => list.Summary.Contains(" in ", StringComparison.Ordinal) && !list.IsBusy);
            Assert.StartsWith("3 document(s) in " + DateTime.Today.ToString("MMMM yyyy", System.Globalization.CultureInfo.InvariantCulture), list.Summary);
            list.DateFilter = DateTime.Today; // a day clears the month
            Assert.True(list.MonthFilter.IsAll);
        }
        finally
        {
            QuotationListViewModel.PageSize = size;
        }
    }

    [AvaloniaFact]
    public async Task Settings_pieces_and_the_shared_dictionary()
    {
        using var ctx = await Round46UiTests.SetupAsync();
        // BG-1: no background picture card; an old one is forgotten
        ctx.Session.Config.BackgroundPicture = Path.Combine(Path.GetTempPath(), "tsq-old-bg-" + Guid.NewGuid().ToString("N") + ".png");
        ctx.Session.ForgetBackgroundPicture();
        Assert.Equal("", ctx.Session.Config.BackgroundPicture);
        ctx.Shell.Navigate("mysettings");
        await UiHelpers.WaitUntil(() => ctx.Window.FindDescendantOfType<MySettingsView>() is not null);
        var my = ctx.Window.FindDescendantOfType<MySettingsView>()!;
        Assert.Null(my.FindControl<Border>("BackgroundPictureCard"));
        Assert.Null(my.FindControl<ToggleSwitch>("MiddleClickSwitch"));
        Assert.Equal("", my.FindControl<ToggleSwitch>("WithoutGstSwitch")!.OffContent);      // UX-1 (6): no "Off"

        // SD-2: a word added on one PC is shared; the administrator sees it in Settings
        await ctx.Session.Api.AddDictionaryWordsAsync(["Protracter"]);
        await SharedDictionary.SyncAsync(ctx.Session, force: true);
        Assert.True(SpellChecker.Shared.IsCorrect("Protracter"));
        ctx.Shell.Navigate("settings");
        await UiHelpers.WaitUntil(() => ctx.Shell.CurrentPage is SettingsViewModel { DictionaryWords.Count: 1 });
        var settings = (SettingsViewModel)ctx.Shell.CurrentPage!;
        await settings.RemoveDictionaryWordCommand.ExecuteAsync(settings.DictionaryWords[0]);
        Assert.Empty(settings.DictionaryWords);
        // (the word list is an app resource; when a test run has not loaded it every word counts as correct, as in Round 44)
        if (SpellChecker.HasDictionary) Assert.False(SpellChecker.Shared.IsCorrect("Protracter"));

        // UX-1 (7): the Follow-ups page's empty words
        var follow = new FollowUpsViewModel(ctx.Session, ctx.Shell);
        Assert.Equal("Nothing due", follow.EmptyTitle);
    }

    [AvaloniaFact]
    public async Task A_view_only_user_gets_the_save_button_on_approved_quotations()
    {
        using var ctx = await Round46UiTests.SetupAsync();
        var (editor, _) = await Round46UiTests.NewWithLineAsync(ctx);
        await editor.ApproveCommand.ExecuteAsync(null);
        var approvedId = editor.Id!.Value;
        editor.IsDirty = false;
        var draft = (await Round46UiTests.NewWithLineAsync(ctx)).Editor;
        await draft.SaveAsync();
        draft.IsDirty = false;
        await ctx.Session.Api.CreateUserAsync(new CreateUserRequest("viewer", "VIEWER", "viewer-pass", UserRole.ViewOnly));
        await ctx.Session.Api.LoginAsync("viewer", "viewer-pass");
        var approved = new QuotationEditorViewModel(ctx.Session, ctx.Shell);
        approved.Load(await ctx.Session.Api.QuotationAsync(approvedId));
        Assert.True(approved.ShowDownload);                                                 // VO-1 → Round 50 (DL-2): Download
        Assert.False(approved.ShowSaveButton);
        var notYet = new QuotationEditorViewModel(ctx.Session, ctx.Shell);
        notYet.Load(await ctx.Session.Api.QuotationAsync(draft.Id!.Value));
        Assert.False(notYet.ShowSaveButton);
        Assert.False(notYet.ShowDownload);
    }
}
