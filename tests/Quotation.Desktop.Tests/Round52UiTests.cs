using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.LogicalTree;
using Avalonia.VisualTree;
using Quotation.Contracts;
using Quotation.Desktop.Services;
using Quotation.Desktop.ViewModels;
using Quotation.Desktop.Views;
using Avalonia;
using Quotation.Desktop.Controls;

namespace Quotation.Desktop.Tests;

/// <summary>Round 52: gear same discount / delivery on an open line (GL-1), wheel in Delivery (DW-1), customer line (CA-1).</summary>
public class Round52UiTests
{
    private static async Task Pump(int rounds = 10)
    {
        for (var i = 0; i < rounds; i++) { Dispatcher.UIThread.RunJobs(); await Task.Delay(20); }
    }

    private static async Task<(Round33UiTests.Ctx Ctx, QuotationEditorViewModel Editor, QuotationEditorView View)> TwoLinesAsync(bool inList)
    {
        var ctx = await Round33UiTests.StartAsync();
        ctx.Session.Config.EditLineInList = inList;
        var (editor, view) = await Round33UiTests.NewQuotationAsync(ctx);
        Assert.True(await editor.OpenPastedListAsync("187-901-10 x 1\n530-104 x 2"));
        await UiHelpers.WaitUntil(() => !editor.PasteStillSearching);
        editor.AddPastedLinesCommand.Execute(null);
        await Pump();
        return (ctx, editor, view);
    }

    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Same_discount_and_delivery_stay_on_the_line_that_is_open(bool inList)
    {
        var (ctx, editor, _) = await TwoLinesAsync(inList);
        using var _ctx = ctx;
        editor.EditLineCommand.Execute(editor.Lines[0]);
        await Pump();
        editor.AllLinesDiscountText = "10";
        editor.ApplyDiscountToAllCommand.Execute(null);
        Assert.Equal(10, editor.EntryDiscount);
        editor.ApplyDeliveryToAll("1 week");
        Assert.Equal("1 week", editor.EntryDueOn);
        editor.SaveLineCommand.Execute(null);
        await Pump();
        Assert.Equal(10, editor.Lines[0].DiscountPercent);
        Assert.Equal("1 week", editor.Lines[0].DueOn);
        Assert.Equal(10, editor.Lines[1].DiscountPercent);
        editor.IsDirty = false;
    }

    [AvaloniaFact]
    public async Task The_wheel_in_the_delivery_box_goes_through_the_delivery_times_only_while_typing_there()
    {
        var (ctx, editor, view) = await TwoLinesAsync(inList: false);
        using var _ctx = ctx;
        editor.StepDelivery(1);
        Assert.Equal("Ex-stock", editor.EntryDueOn);
        editor.StepDelivery(1);
        Assert.Equal("1 week", editor.EntryDueOn);
        editor.StepDelivery(-1);
        editor.StepDelivery(-1);
        editor.StepDelivery(-1);                       // stops at the start
        Assert.Equal("", editor.EntryDueOn);
        for (var i = 0; i < 9; i++) editor.StepDelivery(1);
        Assert.Equal("4–6 weeks", editor.EntryDueOn);  // stops at the end

        var box = view.FindControl<TextBox>("DeliveryBox")!;
        editor.EntryDueOn = "";
        box.BringIntoView();
        await Pump();
        var at = box.TranslatePoint(new Point(20, box.Bounds.Height / 2), ctx.Window)!.Value;
        ctx.Window.MouseWheel(at, new Vector(0, -1));   // not in the box: nothing changes
        await Pump();
        Assert.Equal("", editor.EntryDueOn);
        box.Focus();
        await Pump();
        at = box.TranslatePoint(new Point(20, box.Bounds.Height / 2), ctx.Window)!.Value; // the page may have moved
        ctx.Window.MouseWheel(at, new Vector(0, -1));   // wheel down = next
        await Pump();
        Assert.Equal("Ex-stock", editor.EntryDueOn);
        editor.IsDirty = false;
    }

    [Fact]
    public void Customer_suggestions_show_state_gstin_and_the_first_address_line()
    {
        var c = new CustomerSummaryDto(1, "SONEPAR INDIA", "", "Plot No. 12, MIDC Industrial Area\nChakan, Pune", "Maharashtra", "27",
            "27AAACS1234F1ZS", "", "", "");
        Assert.Equal("Maharashtra  27AAACS1234F1ZS  ·  Plot No. 12, MIDC Industrial Area", CustomerHitText.Of(c));
        Assert.Equal("Maharashtra  27AAACS1234F1ZS", CustomerHitText.Of(c with { Address = "" }));
        Assert.Equal("Plot 4", CustomerHitText.Of(c with { StateName = "", Gstin = "", Address = "\r\nPlot 4\r\nCity" }));
    }
}
