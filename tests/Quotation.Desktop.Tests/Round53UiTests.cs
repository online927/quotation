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

/// <summary>
/// Round 53: every gear option in both editing modes (GS-3), the Product box after the last line (GS-4) and a line changed
/// in the list doing everything the boxes below do (LM-1).
/// </summary>
public class Round53UiTests
{
    private static async Task Pump(int rounds = 10)
    {
        for (var i = 0; i < rounds; i++) { Dispatcher.UIThread.RunJobs(); await Task.Delay(20); }
    }

    internal static async Task<(Round33UiTests.Ctx Ctx, QuotationEditorViewModel Editor, QuotationEditorView View)> ThreeLinesAsync(bool inList)
    {
        var ctx = await Round33UiTests.StartAsync();
        ctx.Session.Config.EditLineInList = inList;
        var (editor, view) = await Round33UiTests.NewQuotationAsync(ctx);
        Assert.True(await editor.OpenPastedListAsync("187-901-10 x 1\n530-104 x 2\n112-201 x 3"));
        await UiHelpers.WaitUntil(() => !editor.PasteStillSearching);
        Assert.True(editor.PasteAddCount == 3, string.Join(" | ", editor.PasteRows.Select(r => $"{r.Query}: {r.State} {r.Selected?.Product.Name}")));
        editor.AddPastedLinesCommand.Execute(null);
        await Pump();
        Assert.Equal(3, editor.Lines.Count);
        return (ctx, editor, view);
    }

    private static string BoxName(string column, bool inList) => (column, inList) switch
    {
        ("Name", true) => "InlineProductBox",
        ("Quantity", true) => "InlineQtyBox",
        ("Rate", true) => "InlineRateBox",
        ("Discount", true) => "InlineDiscountBox",
        ("Description", true) => "InlineDescriptionBox",
        ("Delivery", true) => "InlineDeliveryBox",
        ("Name", false) => "ProductBox",
        ("Quantity", false) => "QtyBox",
        ("Rate", false) => "RateBox",
        ("Discount", false) => "DiscountBox",
        ("Description", false) => "DescriptionBox",
        _ => "DeliveryBox",
    };

    private static bool FocusedIn(Control view, string name)
    {
        var focused = TopLevel.GetTopLevel(view)!.FocusManager!.GetFocusedElement() as Control;
        return focused is not null && focused.GetSelfAndVisualAncestors().OfType<Control>().Any(c => c.Name == name);
    }

    private static void Enter(Window w) => w.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);

    [AvaloniaTheory]
    [InlineData(true, "Quantity")] [InlineData(false, "Quantity")]
    [InlineData(true, "Rate")] [InlineData(false, "Rate")]
    [InlineData(true, "Discount")] [InlineData(false, "Discount")]
    [InlineData(true, "Description")] [InlineData(false, "Description")]
    [InlineData(true, "Quantity,Rate")] [InlineData(false, "Quantity,Rate")]
    [InlineData(true, "Rate,Discount")] [InlineData(false, "Rate,Discount")]
    [InlineData(true, "Name,Quantity")] [InlineData(false, "Name,Quantity")]
    [InlineData(true, "Name")] [InlineData(false, "Name")]
    public async Task Gear_columns_walk_the_chosen_boxes_then_the_next_line_then_the_product_box(bool inList, string columns)
    {
        var (ctx, editor, view) = await ThreeLinesAsync(inList);
        using var _ctx = ctx;
        foreach (var c in columns.Split(',')) editor.ChooseStepModeCommand.Execute(c);
        var chosen = editor.StepColumns;
        Assert.Equal(columns.Split(',').Length, chosen.Count);
        editor.EditLineCommand.Execute(editor.Lines[0]);
        await Pump(20);
        for (var line = 0; line < 3; line++)
        {
            Assert.Same(editor.Lines[line], editor.EditingLine);
            Assert.Equal(inList, editor.InListEditing);
            Assert.Contains($"line {line + 1} of 3", editor.StepInfo);
            foreach (var column in chosen)
            {
                await Pump(10);
                Assert.True(FocusedIn(view, BoxName(column, inList)), $"line {line + 1}: cursor should be in {column}");
                Enter(ctx.Window);
                await Pump(15);
            }
        }
        Assert.Null(editor.EditingLine);                                     // GS-4: after the last line …
        await Pump(10);
        Assert.True(FocusedIn(view, "ProductBox"), "after the last line the cursor goes to the Product box");
        editor.IsDirty = false;
    }

    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Next_line_walks_every_box_and_ends_in_the_product_box(bool inList)
    {
        var (ctx, editor, view) = await ThreeLinesAsync(inList);
        using var _ctx = ctx;
        editor.ChooseStepModeCommand.Execute("Line");
        editor.EditLineCommand.Execute(editor.Lines[0]);
        await Pump(20);
        // LE-1 (Round 55): in the list too, Enter in Description goes on (Delivery is reached with Tab or the mouse)
        string[] boxes = ["Quantity", "Rate", "Discount", "Description"];
        for (var line = 0; line < 3; line++)
        {
            Assert.Same(editor.Lines[line], editor.EditingLine);
            foreach (var box in boxes)
            {
                await Pump(10);
                Assert.True(FocusedIn(view, BoxName(box, inList)), $"line {line + 1}: cursor should be in {box}");
                Enter(ctx.Window);
                await Pump(15);
            }
        }
        Assert.Null(editor.EditingLine);
        await Pump(10);
        Assert.True(FocusedIn(view, "ProductBox"));
        editor.IsDirty = false;
    }

    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Without_the_gear_a_changed_line_stays_picked(bool inList)
    {
        var (ctx, editor, _) = await ThreeLinesAsync(inList);
        using var _ctx = ctx;
        editor.EditLineCommand.Execute(editor.Lines[1]);
        await Pump();
        editor.SaveLineCommand.Execute(null);
        await Pump();
        Assert.Null(editor.EditingLine);
        Assert.Same(editor.Lines[1], editor.SelectedLine);                    // ED-1 kept
        editor.IsDirty = false;
    }

    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Gear_bulk_options_work_with_a_line_open_and_with_none(bool inList)
    {
        var (ctx, editor, _) = await ThreeLinesAsync(inList);
        using var _ctx = ctx;
        foreach (var l in editor.Lines) l.Rate = 1000;
        foreach (var open in new[] { true, false })
        {
            if (open) { editor.EditLineCommand.Execute(editor.Lines[0]); await Pump(); }
            editor.AllLinesDiscountText = open ? "10" : "5";
            editor.ApplyDiscountToAllCommand.Execute(null);
            editor.ApplyDeliveryToAll(open ? "1 week" : "Ex-stock");
            editor.RaiseRatesText = "50";
            editor.RaiseAllRatesCommand.Execute(null);
            if (open) { editor.SaveLineCommand.Execute(null); await Pump(); }
            Assert.All(editor.Lines, l => Assert.Equal(open ? 10 : 5, l.DiscountPercent));
            Assert.All(editor.Lines, l => Assert.Equal(open ? "1 week" : "Ex-stock", l.DueOn));
            Assert.All(editor.Lines, l => Assert.Equal(open ? 1050 : 1100, l.Rate));
        }
        editor.RaiseRatesText = "5%";
        editor.RaiseAllRatesCommand.Execute(null);
        Assert.Equal(1155, editor.Lines[2].Rate);
        editor.RaiseRatesText = "-5%";
        editor.RaiseAllRatesCommand.Execute(null);
        Assert.Equal(1097.25m, editor.Lines[2].Rate);

        // gear next to the date: discount on the subtotal, hidden columns
        editor.SubtotalDiscountText = "5%";
        editor.ApplySubtotalDiscountCommand.Execute(null);
        Assert.True(editor.HasSubtotalDiscount);
        editor.SubtotalDiscountText = "0";
        editor.ApplySubtotalDiscountCommand.Execute(null);
        Assert.False(editor.HasSubtotalDiscount);
        editor.IsDirty = false;
    }

    [AvaloniaFact]
    public async Task A_new_quotation_starts_with_the_gear_switches_off()
    {
        var (ctx, editor, _) = await ThreeLinesAsync(inList: true);
        using var _ctx = ctx;
        editor.ChooseStepModeCommand.Execute("Rate");
        Assert.True(editor.StepModeOn);
        editor.IsDirty = false;
        var (fresh, _) = await Round33UiTests.NewQuotationAsync(ctx);
        Assert.False(fresh.StepModeOn);
        fresh.IsDirty = false;
    }

    private static Control Named(Control view, string name) => view.GetVisualDescendants().OfType<Control>().First(c => c.Name == name);
    private static TextBox Input(Control view, string name) => Named(view, name) as TextBox ?? Named(view, name).GetVisualDescendants().OfType<TextBox>().First();

    [AvaloniaFact]
    public async Task A_line_opened_in_the_list_has_the_same_boxes_as_the_boxes_below()
    {
        var (ctx, editor, view) = await ThreeLinesAsync(inList: true);
        using var _ctx = ctx;
        editor.EditLineCommand.Execute(editor.Lines[0]);
        await Pump();
        foreach (var (below, inline) in new[] { ("QtyBox", "InlineQtyBox"), ("RateBox", "InlineRateBox"), ("DiscountBox", "InlineDiscountBox") })
        {
            var a = (NumericUpDown)Named(view, below);
            var b = (NumericUpDown)Named(view, inline);
            Assert.Equal(a.Minimum, b.Minimum);
            Assert.Equal(a.Maximum, b.Maximum);
            Assert.Equal(a.FormatString, b.FormatString);
        }
        var d1 = (TextBox)Named(view, "DescriptionBox");
        var d2 = (TextBox)Named(view, "InlineDescriptionBox");
        Assert.Equal(SpellCheck.GetIsEnabled(d1), SpellCheck.GetIsEnabled(d2));
        Assert.Equal(TitleCase.GetEnabled(d1), TitleCase.GetEnabled(d2));
        Assert.Equal(d1.AcceptsReturn, d2.AcceptsReturn);
        Assert.Equal(d1.MinHeight, d2.MinHeight);
        Assert.Equal(d1.MaxHeight, d2.MaxHeight);
        Assert.NotNull(Named(view, "InlineDeliveryPickButton"));

        // HSN / GST columns follow the gear before the date, like the other lines
        editor.HideHsn = false;
        editor.HideGst = false;
        await Pump();
        Assert.True(Named(view, "InlineHsnText").IsVisible);
        Assert.True(Named(view, "InlineGstText").IsVisible);
        editor.HideHsn = true;
        editor.HideGst = true;
        await Pump();
        Assert.False(Named(view, "InlineHsnText").IsVisible);

        // the amount follows the typing
        var before = editor.EntryAmountText;
        editor.EntryRate = 12345;
        Assert.NotEqual(before, editor.EntryAmountText);
        editor.IsDirty = false;
    }

    [AvaloniaFact]
    public async Task The_keys_of_the_boxes_below_work_in_a_line_opened_in_the_list()
    {
        var (ctx, editor, view) = await ThreeLinesAsync(inList: true);
        using var _ctx = ctx;
        var w = ctx.Window;

        // maths in a number box
        editor.EditLineCommand.Execute(editor.Lines[0]);
        await Pump();
        Input(view, "InlineQtyBox").Focus();
        Input(view, "InlineQtyBox").Text = "=2*5";             // a sum starts with "=", as in the boxes below
        await Pump();
        Assert.NotNull(MathBox.Chip((NumericUpDown)Named(view, "InlineQtyBox")));
        Input(view, "InlineRateBox").Focus();                   // leaving the box puts the answer in
        await Pump();
        Assert.Equal(10, editor.EntryQuantity);

        // Ctrl+End updates from any box
        Input(view, "InlineRateBox").Focus();
        await Pump();
        w.KeyPressQwerty(PhysicalKey.End, RawInputModifiers.Control);
        await Pump();
        Assert.False(editor.InListEditing);
        Assert.Equal(10, editor.Lines[0].Quantity);

        // Esc leaves the line as it was
        editor.EditLineCommand.Execute(editor.Lines[1]);
        await Pump();
        var qty = editor.Lines[1].Quantity;
        Input(view, "InlineQtyBox").Focus();
        Input(view, "InlineQtyBox").Text = "99";
        await Pump();
        w.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
        await Pump();
        Assert.False(editor.InListEditing);
        Assert.Equal(qty, editor.Lines[1].Quantity);

        // Shift+Tab from Qty opens the item search; Esc keeps the item
        editor.EditLineCommand.Execute(editor.Lines[1]);
        await Pump(20);
        Input(view, "InlineQtyBox").Focus();
        await Pump();
        w.KeyPressQwerty(PhysicalKey.Tab, RawInputModifiers.Shift);
        await Pump(20);
        Assert.True(editor.Lines[1].IsChangingItem);
        w.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
        await Pump(20);
        Assert.False(editor.Lines[1].IsChangingItem);

        // Home from a number box of an unchanged line: the Product box
        Input(view, "InlineQtyBox").Focus();
        await Pump();
        w.KeyPressQwerty(PhysicalKey.Home, RawInputModifiers.None);
        await Pump(20);
        Assert.False(editor.InListEditing);
        Assert.True(FocusedIn(view, "ProductBox"));

        // Ctrl+D copies the picked line, Alt+D removes it (with Undo in the corner)
        editor.SelectedLine = editor.Lines[0];
        view.Focus();
        await Pump();
        w.KeyPressQwerty(PhysicalKey.D, RawInputModifiers.Control);
        await Pump();
        Assert.Equal(4, editor.Lines.Count);
        editor.SelectedLine = editor.Lines[1];
        view.Focus();
        await Pump();
        w.KeyPressQwerty(PhysicalKey.D, RawInputModifiers.Alt);
        await Pump();
        Assert.Equal(3, editor.Lines.Count);

        // the mouse wheel in the line's Delivery box
        editor.EditLineCommand.Execute(editor.Lines[0]);
        await Pump(20);
        var delivery = Input(view, "InlineDeliveryBox");
        delivery.Focus();
        await Pump();
        var at = delivery.TranslatePoint(new Point(20, delivery.Bounds.Height / 2), w)!.Value;
        w.MouseWheel(at, new Vector(0, -1));
        await Pump();
        Assert.Equal("Ex-stock", editor.EntryDueOn);
        editor.IsDirty = false;
    }
}
