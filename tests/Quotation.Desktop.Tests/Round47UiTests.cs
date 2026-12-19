using Avalonia.VisualTree;
using Quotation.Desktop.Views;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Quotation.Core.Calculation;
using Quotation.Desktop.ViewModels;

namespace Quotation.Desktop.Tests;

/// <summary>Round 47: "Discount on subtotal" in the gear next to the date (SD-1) and its lines in the Totals card.</summary>
public class Round47UiTests
{
    [AvaloniaFact]
    public async Task The_gear_gives_a_discount_on_the_subtotal_shown_in_the_totals_and_saved()
    {
        using var ctx = await Round46UiTests.SetupAsync();
        var (editor, view) = await Round46UiTests.NewWithLineAsync(ctx);
        Assert.NotNull(ctx.Window.FindDescendantOfType<ShellView>()!.FindControl<TextBox>("SubtotalDiscountBox")); // GM-1: in the top-bar gear
        Assert.False(view.FindControl<Grid>("SubtotalDiscountRow")!.IsVisible);
        var subtotal = editor.Totals!.Subtotal;

        editor.SubtotalDiscountText = "5%";
        editor.ApplySubtotalDiscountCommand.Execute(null);
        Dispatcher.UIThread.RunJobs();
        var discount = QuotationCalculator.Round2(subtotal * 0.05m);
        Assert.Equal(discount, editor.Totals!.SubtotalDiscount);
        Assert.True(view.FindControl<Grid>("SubtotalDiscountRow")!.IsVisible);
        Assert.Equal("5%", editor.SubtotalDiscountBadge);
        Assert.Equal("−" + IndianFormat.Amount(discount), editor.SubtotalDiscountAmountText);
        Assert.Equal(IndianFormat.Amount(subtotal - discount), editor.TaxableText);
        Assert.Equal(5m, editor.BuildRequest().SubtotalDiscountPercent);
        Assert.True(editor.IsDirty);

        // saved and opened again: the same discount
        Assert.True(await editor.SaveAsync());
        var again = new QuotationEditorViewModel(ctx.Session, ctx.Shell);
        again.Load(await ctx.Session.Api.QuotationAsync(editor.Id!.Value));
        Assert.Equal(discount, again.Totals!.SubtotalDiscount);
        Assert.Equal("5%", again.SubtotalDiscountText);

        // an amount, then 0 removes it; a wrong entry only says how
        editor.SubtotalDiscountText = "500";
        editor.ApplySubtotalDiscountCommand.Execute(null);
        Assert.Equal(500m, editor.Totals!.SubtotalDiscount);
        Assert.Equal("", editor.SubtotalDiscountBadge);
        editor.SubtotalDiscountText = "abc";
        editor.ApplySubtotalDiscountCommand.Execute(null);
        Assert.Equal(500m, editor.Totals!.SubtotalDiscount);
        editor.SubtotalDiscountText = "0";
        editor.ApplySubtotalDiscountCommand.Execute(null);
        Assert.Equal(0m, editor.Totals!.SubtotalDiscount);
        Assert.False(editor.HasSubtotalDiscount);
        editor.IsDirty = false;
    }
}
