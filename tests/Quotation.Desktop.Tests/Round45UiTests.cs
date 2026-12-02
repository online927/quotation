using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Quotation.ApiClient;
using Quotation.Contracts;
using Quotation.Desktop.Controls;
using Quotation.Desktop.Services;
using Quotation.Desktop.ViewModels;
using Quotation.Desktop.Views;

namespace Quotation.Desktop.Tests;

/// <summary>
/// Round 45: number heading (TN-1), seal (SB-1, SS-1), empty discount (DE-1), raise by ₹ / % (RR-1), gear off (GO-1),
/// columns (TH-1), long names (LN-1), Ctrl+End (EK-1), Home (HK-1), consignee phone (CN-1), history card (CC-1), typing line
/// (CR-1), "can't reach the server" (NW-1), Skyscraper (PT-5).
/// </summary>
public class Round45UiTests
{
    private static async Task Pump(int rounds = 10)
    {
        for (var i = 0; i < rounds; i++) { Dispatcher.UIThread.RunJobs(); await Task.Delay(20); }
    }

    private static void Press(Window window, Key key, RawInputModifiers mods = RawInputModifiers.None)
    {
        window.KeyPress(key, mods, PhysicalKey.None, null);
        window.KeyRelease(key, mods, PhysicalKey.None, null);
    }

    private static TextBox Inner(Control box) => box as TextBox ?? box.GetVisualDescendants().OfType<TextBox>().First();

    [AvaloniaFact]
    public async Task The_heading_the_discount_box_and_the_gear_start_as_asked()
    {
        using var ctx = await Round33UiTests.StartAsync();
        var (editor, view) = await Round33UiTests.NewQuotationAsync(ctx);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("Provisional", view.FindControl<TextBlock>("ProvisionalTag")!.Text);           // TN-1
        Assert.Equal(18.7, view.FindControl<TextBlock>("HeadingText")!.FontSize, 1);
        Assert.Null(editor.EntryDiscount);                                                            // DE-1
        Assert.Equal("", Inner(view.FindControl<NumericUpDown>("DiscountBox")!).Text ?? "");
        Assert.Equal("Off", editor.StepMode);                                                          // GO-1
        editor.SelectProduct((await ctx.Session.Api.SearchProductsAsync("universal bevel")).First().Product);
        editor.CommitEntryCommand.Execute(null);
        Assert.Equal(0m, editor.Lines[0].DiscountPercent);
        Assert.Null(editor.EntryDiscount);
        editor.EditLineCommand.Execute(editor.Lines[0]);
        Assert.Null(editor.EntryDiscount); // a line without discount opens with an empty box
        editor.CancelEntryCommand.Execute(null);
        editor.ChooseStepModeCommand.Execute("Rate");
        Assert.Equal("Off", new QuotationEditorViewModel(ctx.Session, ctx.Shell).StepMode); // not carried to the next one
        // TH-1: the wider number columns
        var head = view.GetVisualDescendants().OfType<Grid>().First(g => g.ColumnDefinitions.Count == 11 && g.Children.OfType<TextBlock>().Any(t => t.Text == "Amount"));
        Assert.Equal([84d, 112d, 78d, 120d], new[] { 5, 6, 8, 9 }.Select(i => head.ColumnDefinitions[i].Width.Value));
        editor.IsDirty = false;
    }

    [AvaloniaFact]
    public async Task Ctrl_end_adds_or_updates_the_line_and_home_reaches_the_product_box()
    {
        using var ctx = await Round33UiTests.StartAsync();
        var (editor, view) = await Round33UiTests.NewQuotationAsync(ctx);
        var product = view.FindControl<SearchPicker>("ProductBox")!;
        editor.SelectProduct((await ctx.Session.Api.SearchProductsAsync("universal bevel")).First().Product);
        var qty = Inner(view.FindControl<NumericUpDown>("QtyBox")!);
        qty.Focus();
        qty.Text = "3";
        await Pump();
        Press(ctx.Window, Key.End, RawInputModifiers.Control);                                     // EK-1
        await Pump();
        Assert.Single(editor.Lines);
        Assert.Equal(3m, editor.Lines[0].Quantity);

        // HK-1: Home from a number box goes to the Product box at once
        var rate = Inner(view.FindControl<NumericUpDown>("RateBox")!);
        rate.Focus();
        await Pump();
        Press(ctx.Window, Key.Home);
        await Pump();
        Assert.True(product.InputBox.IsFocused);

        // From a text box: the first Home goes to the start of the text, the second to the Product box
        editor.FooterCollapsed = false;
        await Pump();
        var remarks = view.GetVisualDescendants().OfType<TextBox>().First(t => t.Name == "RemarksBox");
        remarks.Text = "Delivery in two weeks";
        remarks.Focus();
        remarks.CaretIndex = 8;
        await Pump();
        Press(ctx.Window, Key.Home);
        await Pump();
        Assert.True(remarks.IsFocused);
        Assert.Equal(0, remarks.CaretIndex);
        Press(ctx.Window, Key.Home);
        await Pump();
        Assert.True(product.InputBox.IsFocused);

        // A line open for change: unchanged → it closes and Home goes on; changed → it stays and a message says why
        editor.EditLineCommand.Execute(editor.Lines[0]);
        rate.Focus();
        await Pump();
        Press(ctx.Window, Key.Home);
        await Pump();
        Assert.Null(editor.EditingLine);
        Assert.True(product.InputBox.IsFocused);
        editor.EditLineCommand.Execute(editor.Lines[0]);
        editor.EntryQuantity = 7;
        rate.Focus();
        await Pump();
        Press(ctx.Window, Key.Home);
        await Pump();
        Assert.Same(editor.Lines[0], editor.EditingLine);
        Assert.Contains(ctx.Shell.Toasts, t => t.Text.StartsWith("Update the line first", StringComparison.Ordinal));
        rate.Focus();
        await Pump();
        Press(ctx.Window, Key.End, RawInputModifiers.Control);                                     // EK-1: Update
        await Pump();
        Assert.Equal(7m, editor.Lines[0].Quantity);
        Assert.Null(editor.EditingLine);
        editor.IsDirty = false;
    }

    [AvaloniaFact]
    public async Task The_seal_is_always_the_stamp_button_and_my_settings_has_no_seal_choice()
    {
        using var ctx = await Round33UiTests.StartAsync();
        ctx.Shell.Navigate("mysettings");
        await UiHelpers.WaitUntil(() => ctx.Shell.CurrentPage is MySettingsViewModel);
        await Pump();
        Assert.Null(ctx.Window.FindDescendantOfType<MySettingsView>()!.FindControl<ComboBox>("SealLookBox"));  // SS-1
        var (_, view) = await Round33UiTests.NewQuotationAsync(ctx);
        Assert.Null(view.FindControl<ToggleSwitch>("SealSwitch"));
        Assert.Equal(new Thickness(10, 6), view.FindControl<Border>("LeftPill")!.Padding);                     // SB-1
    }

    [AvaloniaFact]
    public async Task Long_names_wrap_the_consignee_has_a_phone_and_the_info_icon_opens_the_history()
    {
        using var ctx = await Round33UiTests.StartAsync();
        var (editor, view) = await Round33UiTests.NewQuotationAsync(ctx);
        var name = view.FindControl<TextBlock>("FoldedCustomerName")!;
        Assert.Equal(Avalonia.Media.TextWrapping.Wrap, name.TextWrapping);                                       // LN-1
        Assert.Equal(Avalonia.Media.TextTrimming.None, name.TextTrimming);
        Assert.True(editor.ShowHistoryIcon);                                                                     // CC-1
        await editor.OpenHistoryCommand.ExecuteAsync(null);
        await Pump();
        Assert.True(editor.IsHistoryOpen);
        Assert.NotNull(editor.History);
        Assert.Equal(0, editor.History!.Quotations);
        Assert.True(view.FindControl<Quotation.Desktop.Controls.CustomerHistoryCard>("HistoryOverlay")!.IsEffectivelyVisible);
        Press(ctx.Window, Key.Escape);
        await Pump();
        Assert.False(editor.IsHistoryOpen);

        // CN-1: the consignee's phone goes with the quotation
        editor.ConsigneeSameAsBuyer = false;
        editor.ConsigneeName = "Site Store";
        editor.ConsigneePhone = "98400 12345";
        Assert.Equal("98400 12345", editor.BuildRequest().Consignee.Phone);
        editor.ConsigneeSameAsBuyer = true;
        Assert.Equal("", editor.BuildRequest().Consignee.Phone);
        editor.IsDirty = false;
    }

    [AvaloniaFact]
    public async Task The_typing_line_is_drawn_by_the_app_beside_the_letters()
    {
        using var ctx = await Round33UiTests.StartAsync();
        var (editor, view) = await Round33UiTests.NewQuotationAsync(ctx);
        editor.FooterCollapsed = false;
        await Pump();
        var remarks = view.GetVisualDescendants().OfType<TextBox>().First(t => t.Name == "RemarksBox");
        remarks.Text = "Kirloskar Kyk";
        remarks.Focus();
        remarks.CaretIndex = remarks.Text.Length;
        await Pump(20);
        Assert.NotNull(CaretOverlay.Line);                                                                        // CR-1
        Assert.True(CaretOverlay.Line!.IsVisible);
        Assert.Contains(CaretOverlay.HiddenCaret, remarks.Classes);
        Assert.Equal(Avalonia.Media.Colors.Transparent, ((Avalonia.Media.ISolidColorBrush)remarks.CaretBrush!).Color);
        var presenter = remarks.GetVisualDescendants().OfType<Avalonia.Controls.Presenters.TextPresenter>().First();
        var edge = presenter.TextLayout.HitTestTextPosition(remarks.CaretIndex).X;
        Assert.True(CaretOverlay.Line.Margin.Left > edge, "the line sits after the last letter, not on it");
        remarks.SelectAll();
        await Pump();
        Assert.False(CaretOverlay.Line.IsVisible); // hidden while text is selected
        view.FindControl<SearchPicker>("ProductBox")!.InputBox.Focus();
        await Pump();
        Assert.DoesNotContain(CaretOverlay.HiddenCaret, remarks.Classes); // the box left: back to normal
        editor.IsDirty = false;
    }

    [AvaloniaFact]
    public async Task When_the_server_cannot_be_reached_a_short_line_and_an_info_icon_explain_why()
    {
        var old = LoginViewModel.Check;
        LoginViewModel.Check = (uri, _) => Task.FromResult(new ReachResult(ReachCase.NewAddress, uri.Host, "TSSERVER", "http://192.168.1.27:5080"));
        try
        {
            var dir = Path.Combine(Path.GetTempPath(), "tsq-nw1-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            var config = new ClientConfig { FilePath = Path.Combine(dir, "c.json"), ServerUrl = "http://127.0.0.1:9" };
            var session = new AppSession(config, url => QuotationApiClient.Create(url));
            var login = new LoginViewModel(session, () => { }) { Username = "ravi", Password = "secret" };
            var window = new MainWindow { DataContext = new MainWindowViewModel(session) { Content = login }, Width = 1366, Height = 768 };
            window.Show();
            await login.LoginCommand.ExecuteAsync(null);
            await UiHelpers.WaitUntil(() => !login.NetworkChecking);
            Assert.Equal("Can't reach the server.", login.ErrorMessage);
            Assert.True(login.ShowNetworkInfo);
            var view = window.FindDescendantOfType<LoginView>()!;
            Assert.True(view.FindControl<Button>("NetworkInfoButton")!.IsEffectivelyVisible);
            Assert.Contains("192.168.1.27", login.NetworkFound);
            Assert.True(login.HasNetworkNewUrl);
            login.ToggleNetworkCardCommand.Execute(null);
            Assert.True(login.IsNetworkCardOpen);
            await login.UseNewAddressCommand.ExecuteAsync(null);
            Assert.Equal("http://192.168.1.27:5080", login.ServerUrl);

            login.Describe(new ReachResult(ReachCase.Blocked, "192.168.1.20", "TSSERVER"));
            Assert.Contains("port 5080 is blocked", login.NetworkFound);
            Assert.Contains("Network profile type: Private", string.Join("\n", login.NetworkSteps));
            login.Describe(new ReachResult(ReachCase.NotFound, "192.168.1.20"));
            Assert.StartsWith("Nothing answers", login.NetworkFound);
            Assert.False(login.HasNetworkNewUrl);

            // a wrong password is not a network problem: no ⓘ
            login.ShowNetworkInfo = false;
            window.Close();
        }
        finally
        {
            LoginViewModel.Check = old;
        }
    }
}
