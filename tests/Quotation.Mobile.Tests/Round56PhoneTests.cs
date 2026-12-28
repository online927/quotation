using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Quotation.Contracts;
using Quotation.Core.Domain;
using Quotation.Desktop.Services;
using Quotation.Mobile.ViewModels;
using Quotation.Mobile.Views;

namespace Quotation.Mobile.Tests;

/// <summary>Round 56: the New quotation page on the phone (PQ-1) and the PC's animations on the phone (MP-1).</summary>
public class Round56PhoneTests
{
    private static async Task<NewQuotationViewModel> OpenNewAsync(PhoneContext ctx)
    {
        await ctx.Main.ShowTabCommand.ExecuteAsync(Tabs.Quotations);
        await Ui.WaitUntil(() => ctx.Main.Page is QuotationsViewModel { IsBusy: false });
        await ((QuotationsViewModel)ctx.Main.Page!).NewCommand.ExecuteAsync(null);
        Dispatcher.UIThread.RunJobs();
        return Assert.IsType<NewQuotationViewModel>(ctx.Main.Page);
    }

    private static T Find<T>(PhoneContext ctx, string name) where T : Control =>
        ctx.Window.GetVisualDescendants().OfType<T>().First(c => c.Name == name);

    private static async Task PickCustomerAsync(PhoneContext ctx, NewQuotationViewModel page, string search)
    {
        await page.ChooseCustomerCommand.ExecuteAsync(null);
        var pick = Assert.IsType<PickCustomerViewModel>(ctx.Main.Page);
        pick.Search = search;
        await Ui.WaitUntil(() => !pick.IsBusy && pick.Items.Count > 0);
        await ctx.ShotAsync("phone-new-2-customer");
        pick.ChooseCommand.Execute(pick.Items[0]);
        await Ui.WaitUntil(() => ctx.Main.Page == page);
    }

    private static async Task<PickItemsViewModel> SearchItemAsync(PhoneContext ctx, NewQuotationViewModel page, string search)
    {
        if (ctx.Main.Page is not PickItemsViewModel) await page.AddItemsCommand.ExecuteAsync(null);
        var pick = Assert.IsType<PickItemsViewModel>(ctx.Main.Page);
        pick.Items.Clear();
        pick.Search = search;
        await Ui.WaitUntil(() => !pick.IsBusy && pick.Items.Count > 0);
        return pick;
    }

    [AvaloniaFact]
    public async Task A_quotation_is_made_from_customer_and_items_and_approved()
    {
        using var ctx = await PhoneContext.StartAsync();
        var page = await OpenNewAsync(ctx);
        Assert.False(page.HasUnsavedWork);
        Assert.Equal("New quotation", page.Title);
        await ctx.ShotAsync("phone-new-1-empty");

        await PickCustomerAsync(ctx, page, "SONEPAR INDIA PRIVATE LIMITED");
        Assert.Contains("SONEPAR", page.CustomerName, StringComparison.OrdinalIgnoreCase);

        var pick = await SearchItemAsync(ctx, page, "530-104-VERNIER CALIPER 0-150MM");
        Assert.False(Find<Border>(ctx, "BottomBar").IsVisible); // "Done" instead of the menu
        var caliper = pick.Items[0];
        for (var i = 0; i < 5; i++) pick.MoreCommand.Execute(caliper);
        Assert.Equal("5", caliper.QuantityText);
        pick.LessCommand.Execute(caliper);
        pick.MoreCommand.Execute(caliper);
        Assert.Equal("Done · 1 item", pick.DoneText);
        pick = await SearchItemAsync(ctx, page, "187-901-10-UNIVERSAL BEVEL PROTRACTOR");
        pick.MoreCommand.Execute(pick.Items[0]);
        pick.LessCommand.Execute(pick.Items[0]);       // back to nothing: the line goes
        Assert.Single(page.Lines);
        pick.MoreCommand.Execute(pick.Items[0]);
        await ctx.ShotAsync("phone-new-3-items");
        pick.DoneCommand.Execute(null);
        await Ui.WaitUntil(() => ctx.Main.Page == page);
        Assert.Equal(2, page.Lines.Count);

        // The panel of an item: typed values count at once; what is no number changes nothing
        page.OpenItemCommand.Execute(page.Lines[0]);
        var sheet = page.Sheet!;
        sheet.Rate = "3,250.50";
        sheet.Discount = "5";
        sheet.MoreCommand.Execute(null);
        Assert.Equal("6", sheet.Quantity);
        sheet.Quantity = "abc";
        Assert.Equal(6, page.Lines[0].Dto.Quantity);
        sheet.Quantity = "5";
        sheet.Description = "With test certificate";
        Assert.Equal("15,439.88", sheet.AmountText);
        await ctx.ShotAsync("phone-new-4-panel");
        Assert.True(ctx.Main.GoBack()); // Back closes the panel first
        Assert.False(page.IsSheetOpen);
        Assert.Equal(ctx.Main.Page, page);
        page.Reference = "PO 12";
        await ctx.ShotAsync("phone-new-5-total");
        var shown = page.GrandTotal;

        await page.ApproveCommand.ExecuteAsync(null);
        Assert.Null(page.ErrorMessage);
        var detail = Assert.IsType<QuotationDetailViewModel>(ctx.Main.Page);
        await Ui.WaitUntil(() => detail is { IsBusy: false, Quotation: not null });
        var q = detail.Quotation!;
        Assert.Equal(QuotationStatus.Generated, q.Status);
        Assert.Equal(QuotationSource.Manual, q.Source);
        Assert.Equal(shown, detail.GrandTotal);         // the phone's total is the server's
        Assert.Equal("PO 12", q.BuyersReference);
        Assert.Equal((3250.50m, 5m, "With test certificate"), (q.Lines[0].Rate, q.Lines[0].DiscountPercent, q.Lines[0].Description));
        Assert.False(detail.CanEdit);
        Assert.True(ctx.Main.GoBack());                 // to the list, not to the finished page
        Assert.IsType<QuotationsViewModel>(ctx.Main.Page);
    }

    [AvaloniaFact]
    public async Task Names_not_in_tally_are_taken_as_typed()
    {
        using var ctx = await PhoneContext.StartAsync();
        var page = await OpenNewAsync(ctx);
        await page.ChooseCustomerCommand.ExecuteAsync(null);
        var customers = (PickCustomerViewModel)ctx.Main.Page!;
        customers.Search = "Brand New Works";
        customers.UseTypedCommand.Execute(null);
        await page.AddItemsCommand.ExecuteAsync(null);
        var items = (PickItemsViewModel)ctx.Main.Page!;
        items.Search = "Special gauge";
        items.UseTypedCommand.Execute(null);
        Assert.Equal(page, ctx.Main.Page);
        Assert.True(page.IsSheetOpen);                  // its rate is asked at once
        page.Sheet!.DoneCommand.Execute(null);

        // QA-4: no rate yet: nothing is saved, the item is named
        await page.ApproveCommand.ExecuteAsync(null);
        Assert.Equal(page.Lines[0], page.Missing);
        Assert.Equal("Item 1: enter the rate", page.ItemsMissing);
        page.OpenItem(page.Lines[0]);
        page.Sheet!.Rate = "900";
        await page.ApproveCommand.ExecuteAsync(null);
        Assert.Null(page.ErrorMessage);
        var detail = Assert.IsType<QuotationDetailViewModel>(ctx.Main.Page);
        await Ui.WaitUntil(() => detail is { IsBusy: false, Quotation: not null });
        Assert.Equal("Brand New Works", detail.Quotation!.Buyer.Name);
        Assert.Equal(1062m, detail.Quotation.GrandTotal);
    }

    [AvaloniaFact]
    public async Task Something_missing_is_shown_and_leaving_asks_first()
    {
        using var ctx = await PhoneContext.StartAsync();
        var page = await OpenNewAsync(ctx);
        var pick = await SearchItemAsync(ctx, page, "530-104-VERNIER CALIPER 0-150MM");
        pick.MoreCommand.Execute(pick.Items[0]);
        ctx.Main.GoBack();
        await page.SaveDraftCommand.ExecuteAsync(null);
        Assert.Equal("Choose the customer", page.CustomerMissing);
        Assert.Equal("Customer", page.Missing);
        await ctx.ShotAsync("phone-new-7-missing");

        // Back, or a tab: "Leave without saving ?"; No stays
        Assert.True(page.HasUnsavedWork);
        Assert.True(ctx.Main.GoBack());
        Assert.Equal("Leave without saving ?", ctx.Main.Question!.Title);
        ctx.Main.AnswerCommand.Execute("no");
        await Ui.WaitUntil(() => ctx.Main.Question is null);
        Assert.Equal(page, ctx.Main.Page);
        Find<RadioButton>(ctx, "NavHome").IsChecked = true;
        var leave = ctx.Main.ShowTabCommand.ExecuteAsync(Tabs.Home);
        ctx.Main.AnswerCommand.Execute("no");
        await leave;
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(page, ctx.Main.Page);
        Assert.True(Find<RadioButton>(ctx, "NavQuotations").IsChecked);
        leave = ctx.Main.ShowTabCommand.ExecuteAsync(Tabs.Home);
        ctx.Main.AnswerCommand.Execute("yes");
        await leave;
        Assert.IsType<HomeViewModel>(ctx.Main.Page);
    }

    [AvaloniaFact]
    public async Task A_draft_is_changed_and_keeps_what_the_phone_does_not_show()
    {
        using var ctx = await PhoneContext.StartAsync();
        var api = ctx.Main.Session.Api;
        var customer = (await api.SearchCustomersAsync("SONEPAR INDIA PRIVATE LIMITED")).First().Customer;
        var caliper = (await api.SearchProductsAsync("530-104-VERNIER CALIPER 0-150MM")).First().Product;
        var draft = await api.CreateQuotationAsync(new SaveQuotationRequest
        {
            Date = DateOnly.FromDateTime(DateTime.Today).AddDays(-1), CustomerId = customer.Id, ConsigneeSameAsBuyer = false,
            Consignee = new PartyDto { Name = "Site office", Address = "Chennai", StateName = "Tamil Nadu", StateCode = "33" },
            Remarks = "Keep me", SubtotalDiscountPercent = 4, PackingForwarding = 100, Destination = "Chennai", DispatchedThrough = "VRL", DeliveryNote = "DN 1",
            GstByBuyer = false, Lines = [new QuotationLineDto { ProductId = caliper.Id, Quantity = 3, Rate = 3250, DueOn = "2 weeks" }],
        });
        var detail = new QuotationDetailViewModel(ctx.Main, draft.Id);
        await ctx.Main.PushAsync(detail);
        Assert.True(detail.CanEdit);
        await ctx.ShotAsync("phone-new-6-draft");
        await detail.EditCommand.ExecuteAsync(null);
        var page = Assert.IsType<NewQuotationViewModel>(ctx.Main.Page);
        Assert.False(page.HasUnsavedWork);
        Assert.Equal(detail.GrandTotal, page.GrandTotal);
        page.OpenItem(page.Lines[0]);
        page.Sheet!.Quantity = "4";
        page.Sheet.DoneCommand.Execute(null);
        await page.SaveDraftCommand.ExecuteAsync(null);
        Assert.Equal(detail, ctx.Main.Page);
        await Ui.WaitUntil(() => !detail.IsBusy);
        var q = await api.QuotationAsync(draft.Id);
        Assert.Equal(page.GrandTotal, detail.GrandTotal);
        Assert.Equal((4m, "2 weeks"), (q.Lines.Single().Quantity, q.Lines.Single().DueOn));
        Assert.Equal(("Site office", "33", "Keep me", 4m, 100m), (q.Consignee.Name, q.Consignee.StateCode, q.Remarks, q.SubtotalDiscountPercent!.Value, q.PackingForwarding));
        Assert.Equal((draft.Date, "Chennai", "VRL", "DN 1", QuotationStatus.Draft), (q.Date, q.Destination, q.DispatchedThrough, q.DeliveryNote, q.Status));

        // Changed on the PC meanwhile: the phone does not overwrite it
        await detail.EditCommand.ExecuteAsync(null);
        page = (NewQuotationViewModel)ctx.Main.Page!;
        var pc = new NewQuotationViewModel(ctx.Main, q);
        var request = pc.ToRequest();
        request.Remarks = "From the PC";
        await api.UpdateQuotationAsync(q.Id, request);
        page.OpenItem(page.Lines[0]);
        page.Sheet!.Quantity = "9";
        await page.SaveDraftCommand.ExecuteAsync(null);
        Assert.False(string.IsNullOrEmpty(page.ErrorMessage));
        Assert.Equal(page, ctx.Main.Page);
        q = await api.QuotationAsync(draft.Id);
        Assert.Equal((4m, "From the PC"), (q.Lines.Single().Quantity, q.Remarks));
    }

    [AvaloniaFact]
    public async Task Paste_speak_and_photo_fill_the_page()
    {
        using var ctx = await PhoneContext.StartAsync();
        var page = await OpenNewAsync(ctx);
        await page.PasteAsync("[17/11/26, 10:42 am] Rahul: Sonepar India Private Limited\n\n187-901-10, 2, 15600\n\n530-104, 5, 3250, 5");
        Assert.Null(page.ErrorMessage);
        Assert.Contains("SONEPAR", page.CustomerName, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(2, page.Lines.Count);
        Assert.Equal(5m, page.Lines[1].Dto.DiscountPercent);
        Assert.All(page.Lines, l => Assert.NotNull(l.Dto.ProductId));

        ctx.Phone.Speech.Enqueue("530-104 vernier caliper 0-150mm 1 nos at 3,159");
        ctx.Phone.Speech.Enqueue("two special gauges at nine hundred");
        await page.SpeakCommand.ExecuteAsync(null);
        Assert.False(page.IsListening);
        Assert.Equal(4, page.Lines.Count);
        Assert.Equal((1m, 3159m), (page.Lines[2].Dto.Quantity, page.Lines[2].Dto.Rate));
        Assert.Equal((2m, 900m), (page.Lines[3].Dto.Quantity, page.Lines[3].Dto.Rate));
        Assert.Contains("SONEPAR", page.CustomerName, StringComparison.OrdinalIgnoreCase);

        ctx.Server.AiProvider = new ScriptedProvider(_ => Task.CompletedTask) { FinalText = "SONEPAR INDIA PRIVATE LIMITED\n\n187-901-10 universal bevel protractor, 2" };
        ctx.Phone.Photo = [0xFF, 0xD8, 0xFF, 0xE0, 1, 2, 3];
        await page.PhotoCommand.ExecuteAsync(null);
        Assert.Null(page.ErrorMessage);
        Assert.Equal(5, page.Lines.Count);
        await ctx.ShotAsync("phone-new-8-filled");
    }

    [AvaloniaFact]
    public async Task Enter_goes_from_username_to_password_to_sign_in()
    {
        using var ctx = await PhoneContext.StartAsync(signIn: false);
        var (user, password) = (Find<TextBox>(ctx, "UserBox"), Find<TextBox>(ctx, "PasswordBox"));
        void Enter() { ctx.Window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, "\r"); Dispatcher.UIThread.RunJobs(); }
        user.Text = "";
        user.Focus();
        Enter();
        Assert.True(user.IsFocused);
        user.Text = "ravi";
        Enter();
        Assert.True(password.IsFocused);
        password.Text = "wrong";
        Enter();
        await Ui.WaitUntil(() => !string.IsNullOrEmpty(ctx.Main.Login.ErrorMessage));
        Assert.Equal(SignInResult.WrongPassword, ctx.Main.Login.LastResult);
        password.Text = "ravi-pass";
        password.Focus();
        Enter();
        await Ui.WaitUntil(() => ctx.Main.IsSignedIn);
    }

    [AvaloniaFact]
    public async Task Animations_play_and_reduce_animations_switches_them_off()
    {
        var before = Motion.Enabled;
        try
        {
            Motion.Enabled = true;
            Motion.Manual = true;
            using var ctx = await PhoneContext.StartAsync(signIn: false);
            ctx.Main.Login.Username = "ravi";
            ctx.Main.Login.Password = "ravi-pass";
            var signIn = ctx.Main.Login.LoginCommand.ExecuteAsync(null);
            await Ui.WaitUntil(() => ctx.Main.Page is HomeViewModel { Data: not null, IsBusy: false });
            await signIn;
            Dispatcher.UIThread.RunJobs();
            // Round 58: signed in, the app is simply there (LA-7) with its four numbers (AN-11)
            Assert.All(new Control[] { Find<ContentControl>(ctx, "PageHost"), Find<Border>(ctx, "BottomBar") }, c => Assert.False(Motion.IsRunning(c, "enter")));
            Motion.Advance(3);
            Assert.Equal(0, Motion.Running);

            // The pill glides, the bottom menu's highlight is at once on the tab (AN-12)
            await ctx.Main.ShowTabCommand.ExecuteAsync(Tabs.Quotations);
            Dispatcher.UIThread.RunJobs();
            var menu = Find<Avalonia.Controls.Primitives.UniformGrid>(ctx, "BottomMenu");
            Assert.Null(PillSlide.GlideNow(menu));
            Motion.Advance(3);
            var bar = ctx.Window.GetVisualDescendants().OfType<Border>().First(b => b.Classes.Contains("pillbar"));
            Find<RadioButton>(ctx, "DraftsTab").IsChecked = true;
            Dispatcher.UIThread.RunJobs();
            Assert.NotNull(PillSlide.GlideNow(bar));
            Motion.Advance(3);

            // An item picked is simply there (QA-10); items read from an enquiry still drop in (QA-8)
            var page = await OpenNewAsync(ctx);
            var pick = await SearchItemAsync(ctx, page, "530-104-VERNIER CALIPER 0-150MM");
            pick.MoreCommand.Execute(pick.Items[0]);
            pick.DoneCommand.Execute(null);
            await Ui.WaitUntil(() => ctx.Main.Page == page);
            Dispatcher.UIThread.RunJobs();
            Control Line(int i) => Find<ItemsControl>(ctx, "LineList").ContainerFromIndex(i)!;
            Assert.Single(page.Lines);
            Assert.False(Motion.IsRunning(Line(0), "arrive"));
            await page.PasteAsync("Sonepar India Private Limited\n\n187-901-10, 2, 15600");
            Dispatcher.UIThread.RunJobs();
            Assert.False(Motion.IsRunning(Line(0), "arrive"));
            Assert.True(Motion.IsRunning(Line(1), "arrive"));
            Motion.Advance(3);
            var leave = ctx.Main.ShowTabCommand.ExecuteAsync(Tabs.Quotations);
            ctx.Main.AnswerCommand.Execute("yes");
            await leave;

            // Off (the user's choice in My Settings on the PC): nothing plays
            ThemeService.ApplyDisplay(null, null, true);
            await ctx.Main.ShowTabCommand.ExecuteAsync(Tabs.Products);
            Dispatcher.UIThread.RunJobs();
            Assert.Null(PillSlide.GlideNow(menu));
            Assert.Equal(0, Motion.Running);
        }
        finally
        {
            ThemeService.ApplyDisplay(null, null, false);
            Motion.StopAll();
            Motion.Manual = false;
            Motion.Enabled = before;
        }
    }
}
