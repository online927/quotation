using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace Quotation.Desktop.Controls;

/// <summary>
/// TC-1 (Round 48): clicks in a typing box: 2 = the word (as before), 3 = the line clicked (from the line break before to
/// the one after), 4 = everything in the box. A one-line box: 3 and 4 both select the box.
/// </summary>
public static class ClickSelect
{
    private static bool _installed;

    public static void Install()
    {
        if (_installed) return;
        _installed = true;
        // after the box's own handling (it selects all on a third click)
        InputElement.PointerPressedEvent.AddClassHandler<TextBox>(OnPressed, RoutingStrategies.Bubble, handledEventsToo: true);
    }

    private static void OnPressed(TextBox box, PointerPressedEventArgs e)
    {
        if (e.ClickCount < 3 || !e.GetCurrentPoint(box).Properties.IsLeftButtonPressed) return;
        if (e.Source is Visual v && v.FindAncestorOfType<TextBox>(includeSelf: true) != box) return;
        var presenter = box.GetVisualDescendants().OfType<TextPresenter>().FirstOrDefault();
        var index = presenter is null ? box.CaretIndex : presenter.TextLayout.HitTestPoint(e.GetPosition(presenter)).TextPosition;
        var count = e.ClickCount;
        Dispatcher.UIThread.Post(() => Select(box, index, count), DispatcherPriority.Input);
    }

    /// <summary>3 clicks: the line at <paramref name="index"/>; 4 or more: everything (tests use it too).</summary>
    public static void Select(TextBox box, int index, int clicks)
    {
        var text = box.Text ?? "";
        if (clicks >= 4 || text.Length == 0)
        {
            box.SelectAll();
            return;
        }
        var (from, to) = LineAt(text, index);
        box.SelectionStart = from;
        box.SelectionEnd = to;
    }

    /// <summary>The line (without its line break) around <paramref name="index"/>.</summary>
    public static (int From, int To) LineAt(string text, int index)
    {
        index = Math.Clamp(index, 0, text.Length);
        var from = index == 0 ? 0 : text.LastIndexOf('\n', index - 1) + 1;
        var to = text.IndexOf('\n', index);
        if (to < 0) to = text.Length;
        if (to > from && text[to - 1] == '\r') to--;
        return (from, to);
    }
}
