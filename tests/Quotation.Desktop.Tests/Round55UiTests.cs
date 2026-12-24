using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Quotation.Contracts;
using Quotation.Core.Domain;
using Quotation.Desktop.ViewModels;
using Quotation.Desktop.Views;

namespace Quotation.Desktop.Tests;

/// <summary>
/// Round 55: copy items from an earlier quotation (CQ-1), the Duplicate icon on an opened quotation (DU-1), the
/// quotation number copied with a click (NC-1) and no hover texts where they were removed (HV-1).
/// </summary>
public class Round55UiTests
{
    private static async Task<(Guid Draft, Guid Approved, string ApprovedNumber)> EarlierQuotationsAsync(Round33UiTests.Ctx ctx)
    {
        var api = ctx.Session.Api;
        var sonepar = (await api.SearchCustomersAsync("SONEPAR INDIA PRIVATE")).First().Customer;
        var other = (await api.SearchCustomersAsync("LAKSHMI")).First().Customer;
        var bevel = (await api.SearchProductsAsync("universal bevel")).First().Product;
        var caliper = (await api.SearchProductsAsync("vernier caliper")).First().Product;
        SaveQuotationRequest For(CustomerSummaryDto c, params QuotationLineDto[] lines) => new()
        {
            Date = DateOnly.FromDateTime(DateTime.Today).AddDays(-3), CustomerId = c.Id, Buyer = new PartyDto { Name = c.Name },
            ConsigneeSameAsBuyer = true, Lines = [.. lines],
        };
        var draft = await api.CreateQuotationAsync(For(sonepar,
            new QuotationLineDto { ProductId = bevel.Id, Quantity = 4, Rate = 14000m, DiscountPercent = 5, Description = "With test certificate" },
            new QuotationLineDto { ItemName = "OLD GAUGE (typed by hand)", Quantity = 1, Rate = 900m }));
        var approved = await api.CreateQuotationAsync(For(sonepar, new QuotationLineDto { ProductId = caliper.Id, Quantity = 2, Rate = 3000m }));
        var number = (await api.ApproveQuotationAsync(approved.Id)).Number!;
        await api.CreateQuotationAsync(For(other, new QuotationLineDto { ProductId = caliper.Id, Quantity = 9, Rate = 3000m }));
        var proforma = For(sonepar, new QuotationLineDto { ProductId = caliper.Id, Quantity = 7, Rate = 3000m });
        proforma.DocType = DocumentType.ProformaInvoice;
        var admin = await ctx.Server.LoginAsAdminAsync();
        var all = await admin.SettingsAsync();
        all.Quotation.ProformaEnabled = true;
        await admin.SaveSettingsAsync(all);
        await api.CreateQuotationAsync(proforma);
        return (draft.Id, approved.Id, number);
    }

    [AvaloniaFact]
    public async Task Items_are_copied_from_an_earlier_quotation_of_this_or_any_customer()
    {
        using var ctx = await Round33UiTests.StartAsync();
        var (draftId, _, approvedNumber) = await EarlierQuotationsAsync(ctx);
        var (editor, view) = await Round33UiTests.NewQuotationAsync(ctx);
        try
        {
            // 1A: the button for everyone who can edit; the Tally switch is off, so only the Quotation side
            Assert.False(editor.ShowCopyInvoice);
            Assert.True(view.FindControl<Button>("CopyInvoiceButton")!.IsVisible);
            await editor.OpenInvoicesAsync();
            Dispatcher.UIThread.RunJobs();
            Assert.True(editor.IsInvoiceOpen);
            Assert.True(editor.CopyFromQuotation);
            Assert.False(view.FindControl<Border>("CopySourcePills")!.IsVisible);
            Assert.Equal("Copy items from a quotation", editor.CopyTitle);
            Assert.True(editor.QuoteThisCustomer);

            // This customer: both quotations (the draft too), no proforma, no other customer, newest first
            await UiHelpers.WaitUntil(() => editor.PastQuotations.Count == 2);
            Assert.Contains(editor.PastQuotations, r => r.Id == draftId && r.Status == "Draft");
            Assert.Contains(editor.PastQuotations, r => r.Number == approvedNumber && r.Status == "Approved");
            Assert.All(editor.PastQuotations, r => Assert.Equal("ravi", r.Who));   // MADE BY

            // The draft's items: the hand-typed item is not in Tally: unticked and skipped
            editor.SelectedPastQuotation = editor.PastQuotations.Single(r => r.Id == draftId);
            await UiHelpers.WaitUntil(() => editor.PastItems.Count == 2);
            Assert.True(editor.PastItems[0].IsTicked);
            Assert.True(editor.PastItems[1].NotInTally);
            Assert.False(editor.PastItems[1].IsTicked);
            Assert.Equal("5%", editor.PastItems[0].DiscountText);
            Assert.Equal("Add 1 item", editor.PastAddText);
            Assert.True(editor.QuoteKeepDetails);
            Assert.True(editor.QuoteUseTodayRate);

            // Quoted rate, keeping the discount and the description
            editor.QuoteUseQuotedRate = true;
            editor.AddPastItemsCommand.Execute(null);
            Assert.False(editor.IsInvoiceOpen);
            var line = Assert.Single(editor.Lines);
            Assert.Equal(4m, line.Quantity);
            Assert.Equal(14000m, line.Rate);
            Assert.Equal(5m, line.DiscountPercent);
            Assert.Equal("With test certificate", line.Description);
            Assert.Equal("SONEPAR INDIA PRIVATE LIMITED", editor.BuyerName.ToUpperInvariant().Trim()[..29]);
            Assert.StartsWith("1 item added from quotation ", ctx.Shell.Toasts.Last().Text);

            // Opens on the Quotation side again; Any customer finds the other customer's quotation with a search
            await editor.OpenInvoicesAsync();
            Assert.True(editor.CopyFromQuotation);
            editor.QuoteAnyCustomer = true;
            Dispatcher.UIThread.RunJobs();
            Assert.True(view.FindControl<TextBox>("QuoteSearchBox")!.IsVisible);
            editor.QuoteSearch = "LAKSHMI";
            await UiHelpers.WaitUntil(() => editor.PastQuotations.Count == 1 && editor.PastQuotations[0].Who.Contains("LAKSHMI", StringComparison.OrdinalIgnoreCase));
            editor.SelectedPastQuotation = editor.PastQuotations[0];
            await UiHelpers.WaitUntil(() => editor.PastItems.Count == 1);
            editor.QuoteKeepDetails = false;
            var today = editor.PastItems[0].TodayRate;
            editor.AddPastItemsCommand.Execute(null);
            Assert.Equal(2, editor.Lines.Count);
            Assert.Equal(today, editor.Lines[1].Rate);       // today's rate (default)
            Assert.Equal(0m, editor.Lines[1].DiscountPercent);

            // Esc closes the window
            await editor.OpenInvoicesAsync();
            ctx.Window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, "");
            Dispatcher.UIThread.RunJobs();
            Assert.False(editor.IsInvoiceOpen);
        }
        finally
        {
            editor.IsDirty = false;
        }
    }

    [AvaloniaFact]
    public async Task With_no_customer_it_opens_on_any_customer_and_with_the_tally_switch_the_side_used_last()
    {
        using var ctx = await Round33UiTests.StartAsync(setUp: s =>
            s.Tally.Data.AddVoucher("GST Sales", DateOnly.FromDateTime(DateTime.Today).AddDays(-2), "TS/2526/1184",
                "SONEPAR INDIA PRIVATE LIMITED", "187-901-10-UNIVERSAL BEVEL PROTRACTOR", 15000m, quantity: 2));
        await EarlierQuotationsAsync(ctx);
        ctx.Shell.Navigate("new");
        var editor = Assert.IsType<QuotationEditorViewModel>(ctx.Shell.CurrentPage);
        await UiHelpers.WaitUntil(() => editor.NumberText.Contains("provisional"));
        Dispatcher.UIThread.RunJobs();
        var view = ctx.Window.FindDescendantOfType<QuotationEditorView>()!;
        try
        {
            Assert.True(view.FindControl<Button>("CopyInvoiceButton")!.IsVisible);
            await editor.OpenInvoicesAsync();
            Dispatcher.UIThread.RunJobs();
            Assert.True(editor.QuoteAnyCustomer);
            Assert.False(view.FindControl<RadioButton>("QuoteThisCustomerRadio")!.IsEnabled);
            await UiHelpers.WaitUntil(() => editor.PastQuotations.Count == 3);   // every customer's quotations, no proforma
            editor.CloseInvoicesCommand.Execute(null);

            // The administrator turns on "Copy from Tally invoice": the switch shows; it opens on the side used last
            var admin = await ctx.Server.LoginAsAdminAsync();
            var all = await admin.SettingsAsync();
            all.Quotation.CopyFromTallyInvoice = true;
            await admin.SaveSettingsAsync(all);
            await ctx.Session.GetSettingsAsync(refresh: true);
            editor.IsDirty = false;
            (editor, view) = await Round33UiTests.NewQuotationAsync(ctx);   // a new page reads the settings again
            Assert.True(editor.ShowCopyInvoice);
            await editor.OpenInvoicesAsync();
            Dispatcher.UIThread.RunJobs();
            Assert.True(view.FindControl<Border>("CopySourcePills")!.IsVisible);
            Assert.False(editor.CopyFromQuotation);              // never switched yet: the Tally side
            Assert.Equal("TS/2526/1184", editor.Invoices[0].Number);
            editor.CopyFromQuotation = true;
            await UiHelpers.WaitUntil(() => editor.PastQuotations.Count == 2);
            Assert.True(view.FindControl<DockPanel>("QuotationSide")!.IsVisible);
            Assert.False(view.FindControl<DockPanel>("TallySide")!.IsVisible);
            editor.CloseInvoicesCommand.Execute(null);
            await editor.OpenInvoicesAsync();
            Assert.True(editor.CopyFromQuotation);               // the side used last
            Assert.True(ctx.Session.Config.CopyFromQuotation);
        }
        finally
        {
            editor.IsDirty = false;
        }
    }

    [AvaloniaFact]
    public async Task An_opened_quotation_has_the_duplicate_icon_and_ctrl_shift_d_the_new_page_has_none()
    {
        using var ctx = await Round33UiTests.StartAsync();
        var (_, approvedId, approvedNumber) = await EarlierQuotationsAsync(ctx);
        var (fresh, freshView) = await Round33UiTests.NewQuotationAsync(ctx);
        Assert.False(fresh.ShowDuplicate);
        Assert.False(freshView.FindControl<Button>("DuplicateButton")!.IsVisible);
        fresh.IsDirty = false;

        ctx.Shell.OpenQuotation(approvedId);
        await UiHelpers.WaitUntil(() => ctx.Shell.CurrentPage is QuotationEditorViewModel { Id: not null } e && e.Number == approvedNumber);
        var editor = (QuotationEditorViewModel)ctx.Shell.CurrentPage!;
        Dispatcher.UIThread.RunJobs();
        var view = ctx.Window.FindDescendantOfType<QuotationEditorView>()!;
        var button = view.FindControl<Button>("DuplicateButton")!;
        Assert.True(editor.ShowDuplicate);
        Assert.True(button.IsVisible);
        Assert.Equal("Duplicate (Ctrl+Shift+D)", ToolTip.GetTip(button));
        Assert.Contains(ctx.Shell.KeyBar, k => k.Label == "Duplicate");

        view.GetVisualDescendants().OfType<Button>().First(b => b.IsEffectivelyVisible && b.Focusable && b.Name == "DuplicateButton").Focus();
        Dispatcher.UIThread.RunJobs();
        var binding = view.KeyBindings.Single(k => k.Gesture == new KeyGesture(Key.D, KeyModifiers.Control | KeyModifiers.Shift));
        Assert.Same(editor.DuplicateCommand, binding.Command);
        await editor.DuplicateCommand.ExecuteAsync(null);
        await UiHelpers.WaitUntil(() => ctx.Shell.CurrentPage is QuotationEditorViewModel { Id: not null } e && e.Id != approvedId && e.Number != approvedNumber);
        var copy = (QuotationEditorViewModel)ctx.Shell.CurrentPage!;
        Assert.Single(copy.Lines);
        Assert.Equal(2m, copy.Lines[0].Quantity);
    }

    [AvaloniaFact]
    public async Task A_click_on_the_number_copies_it_a_provisional_number_is_not_copied()
    {
        using var ctx = await Round33UiTests.StartAsync();
        var (_, approvedId, approvedNumber) = await EarlierQuotationsAsync(ctx);
        var (fresh, freshView) = await Round33UiTests.NewQuotationAsync(ctx);
        var ticket = freshView.FindControl<Border>("NumberTicket")!;
        Assert.Null(ToolTip.GetTip(ticket));   // HV-1: no hover text
        await ctx.Window.Clipboard!.SetTextAsync("before");
        Click(ctx, ticket);
        await UiHelpers.WaitUntil(() => ctx.Shell.Toasts.Any(t => t.Text == "The number is given when you save"));
        Assert.Equal("before", await ctx.Window.Clipboard!.TryGetTextAsync());
        fresh.IsDirty = false;

        ctx.Shell.OpenQuotation(approvedId);
        await UiHelpers.WaitUntil(() => ctx.Shell.CurrentPage is QuotationEditorViewModel e && e.Number == approvedNumber);
        Dispatcher.UIThread.RunJobs();
        var view = ctx.Window.FindDescendantOfType<QuotationEditorView>()!;
        Click(ctx, view.FindControl<Border>("NumberTicket")!);
        await UiHelpers.WaitUntil(() => ctx.Shell.Toasts.Any(t => t.Text == "Copied: " + approvedNumber));
        Assert.Equal(approvedNumber, await ctx.Window.Clipboard!.TryGetTextAsync());
    }

    [AvaloniaFact]
    public async Task Changing_the_item_in_the_list_keeps_its_name_in_the_box()
    {
        var (ctx, editor, view) = await Round53UiTests.ThreeLinesAsync(true);
        using var _ = ctx;
        try
        {
            editor.EditLineCommand.Execute(editor.Lines[1]);
            await UiHelpers.WaitUntil(() => view.GetVisualDescendants().OfType<Button>().Any(b => b.Name == "InlineNameButton" && b.IsEffectivelyVisible));
            var name = editor.Lines[1].ItemName;
            Click(ctx, view.GetVisualDescendants().OfType<Button>().First(b => b.Name == "InlineNameButton" && b.IsEffectivelyVisible));
            await UiHelpers.WaitUntil(() => editor.Lines[1].IsChangingItem);
            Dispatcher.UIThread.RunJobs();
            var picker = view.GetVisualDescendants().OfType<Quotation.Desktop.Controls.SearchPicker>().First(p => p.Name == "InlineProductBox" && p.IsEffectivelyVisible);
            Assert.Equal(name, picker.Text);             // IN-1: the name stays (all selected)
            Assert.Equal(name.Length, picker.InputBox.SelectionEnd - picker.InputBox.SelectionStart);
        }
        finally
        {
            editor.IsDirty = false;
        }
    }

    private static void Click(Round33UiTests.Ctx ctx, Control target)
    {
        Dispatcher.UIThread.RunJobs();
        var p = target.TranslatePoint(new Point(target.Bounds.Width / 2, target.Bounds.Height / 2), ctx.Window)!.Value;
        ctx.Window.MouseDown(p, MouseButton.Left);
        ctx.Window.MouseUp(p, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
    }
}
