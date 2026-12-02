using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;

namespace Quotation.Desktop.Services;

/// <summary>
/// FB-1: after switching to another app and back, the box that had the cursor comes back exactly as it was — the cursor
/// in the same place, the same selection (usually none), the text as it was typed. Avalonia gave the focus back as a
/// "keyboard" focus and its text box then selected everything, so the next key typed replaced the value.
/// </summary>
public static class FocusKeeper
{
    private sealed record Kept(TextBox Box, string Text, int Caret, int SelectionStart, int SelectionEnd);

    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Window, StrongBox> State = new();
    private sealed class StrongBox { public Kept? Value; }

    public static void Attach(Window window)
    {
        var box = State.GetOrCreateValue(window);
        window.Deactivated += (_, _) => box.Value = Remember(window);
        window.Activated += (_, _) =>
        {
            if (box.Value is not { } kept) return;
            box.Value = null;
            // after Avalonia has given the focus back (and selected all)
            Dispatcher.UIThread.Post(() => Restore(window, kept), DispatcherPriority.Input);
        };
    }

    private static Kept? Remember(Window window) =>
        window.FocusManager?.GetFocusedElement() is TextBox { IsReadOnly: false } box
            ? new Kept(box, box.Text ?? "", box.CaretIndex, box.SelectionStart, box.SelectionEnd)
            : null;

    /// <summary>Puts the cursor, the selection and the typed text back (also used by tests).</summary>
    internal static void Restore(Window window, object kept)
    {
        if (kept is not Kept k || !k.Box.IsEffectivelyVisible || !k.Box.IsEffectivelyEnabled) return;
        if (window.FocusManager?.GetFocusedElement() is { } now && now != k.Box) return; // the user went somewhere else
        if (!k.Box.IsFocused) k.Box.Focus(NavigationMethod.Pointer);
        if ((k.Box.Text ?? "") != k.Text) k.Box.Text = k.Text; // a number box may have re-written the value meanwhile
        k.Box.SelectionStart = k.SelectionStart;
        k.Box.SelectionEnd = k.SelectionEnd;
        k.Box.CaretIndex = k.Caret;
        if (k.SelectionStart != k.SelectionEnd)
        {
            k.Box.SelectionStart = k.SelectionStart;
            k.Box.SelectionEnd = k.SelectionEnd;
        }
    }

    /// <summary>Tests: what would be kept now.</summary>
    internal static object? RememberForTest(Window window) => Remember(window);
}
