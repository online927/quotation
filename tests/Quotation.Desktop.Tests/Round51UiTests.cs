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

namespace Quotation.Desktop.Tests;

/// <summary>Round 51 (XP-1): a line changed in the list has every feature of the boxes below (Excel paste, delivery list).</summary>
public class Round51UiTests
{
    private static async Task Pump(int rounds = 10)
    {
        for (var i = 0; i < rounds; i++) { Dispatcher.UIThread.RunJobs(); await Task.Delay(20); }
    }

    [AvaloniaFact]
    public async Task An_excel_column_pasted_in_a_line_opened_in_the_list_fills_the_lines_down()
    {
        using var ctx = await Round33UiTests.StartAsync();
        ctx.Session.Config.EditLineInList = true;
        var (editor, view) = await Round33UiTests.NewQuotationAsync(ctx);
        Assert.True(await editor.OpenPastedListAsync("187-901-10 x 1\n530-104 x 2"));
        await UiHelpers.WaitUntil(() => !editor.PasteStillSearching);
        editor.AddPastedLinesCommand.Execute(null);
        await Pump();
        Assert.Equal(2, editor.Lines.Count);

        editor.EditLineCommand.Execute(editor.Lines[0]);
        await Pump();
        Assert.True(editor.InListEditing);
        Control Box(string name) => view.GetVisualDescendants().OfType<Control>().First(c => c.Name == name);
        TextBox Input(string name) => Box(name) as TextBox ?? Box(name).GetVisualDescendants().OfType<TextBox>().First();
        var clipboard = TopLevel.GetTopLevel(view)!.Clipboard!;

        await clipboard.SetTextAsync("1500\r\n2500\r\n");
        Input("InlineRateBox").Focus();
        ctx.Window.KeyPressQwerty(PhysicalKey.V, RawInputModifiers.Control);
        await UiHelpers.WaitUntil(() => editor.Lines[1].Rate == 2500);
        Assert.Equal(1500, editor.Lines[0].Rate);
        Assert.Equal(1500, editor.EntryRate);                 // the opened line shows the pasted value

        await clipboard.SetTextAsync("3\n4");
        Input("InlineQtyBox").Focus();
        ctx.Window.KeyPressQwerty(PhysicalKey.V, RawInputModifiers.Control);
        await UiHelpers.WaitUntil(() => editor.Lines[1].Quantity == 4);
        Assert.Equal(3, editor.Lines[0].Quantity);

        await clipboard.SetTextAsync("5\n10");
        Input("InlineDiscountBox").Focus();
        ctx.Window.KeyPressQwerty(PhysicalKey.V, RawInputModifiers.Control);
        await UiHelpers.WaitUntil(() => editor.Lines[1].DiscountPercent == 10);

        // One cell is an ordinary paste into the box
        await clipboard.SetTextAsync("777");
        Input("InlineRateBox").Text = "";
        Input("InlineRateBox").Focus();
        ctx.Window.KeyPressQwerty(PhysicalKey.V, RawInputModifiers.Control);
        await Pump();
        Assert.Equal("777", Input("InlineRateBox").Text);
        Assert.Equal(2500, editor.Lines[1].Rate);

        // The ▾ delivery list and the Description height, as in the boxes below
        Assert.NotNull(view.GetVisualDescendants().OfType<Button>().FirstOrDefault(b => b.Name == "InlineDeliveryPickButton"));
        Assert.Equal(44, Input("InlineDescriptionBox").MinHeight);
        Assert.Contains("Ex-stock", QuotationEditorViewModel.AllDeliveryChoices);
        editor.IsDirty = false;
    }
}
