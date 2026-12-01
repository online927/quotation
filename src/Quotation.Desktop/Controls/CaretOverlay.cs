using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace Quotation.Desktop.Controls;

/// <summary>
/// CR-1: the typing line of every text box, drawn by the app instead of by Avalonia. Avalonia puts it exactly on the edge
/// between two letters, so it cut through letters whose ink reaches that edge (k, K, o, y, j). Ours is a thin line in the
/// theme's accent colour, put in the middle of the empty space between the two letters (1.5 px after the last letter at
/// the end, 1.5 px before the first at the start); where two letters touch it stays on the edge and its colour keeps it
/// apart. It blinks like the normal one and hides while text is selected or the box is left. Where no adorner layer is
/// found (rare), the box keeps Avalonia's own line.
/// </summary>
public static class CaretOverlay
{
    private static bool _installed;
    private static TextBox? _box;
    private static TextPresenter? _presenter;
    private static AdornerLayer? _layer;
    private static Border? _line;
    private static readonly DispatcherTimer Blink = new() { Interval = TimeSpan.FromMilliseconds(530) };

    /// <summary>The class that hides Avalonia's own line while ours is shown (style in App.axaml).</summary>
    public const string HiddenCaret = "owncaret";

    /// <summary>Turns the app's own typing line on for every text box (once, at start).</summary>
    public static void Install()
    {
        if (_installed) return;
        _installed = true;
        InputElement.GotFocusEvent.AddClassHandler<TextBox>((box, e) =>
        {
            if (e.Source == box) Dispatcher.UIThread.Post(() => Attach(box), DispatcherPriority.Loaded);
        });
        InputElement.LostFocusEvent.AddClassHandler<TextBox>((box, e) =>
        {
            if (e.Source == box && box == _box) Detach();
        });
        Blink.Tick += (_, _) =>
        {
            if (_line is { } line) line.Opacity = line.Opacity > 0 ? 0 : 1;
        };
    }

    /// <summary>The line shown now (tests).</summary>
    internal static Border? Line => _line;

    private static void Attach(TextBox box)
    {
        if (!box.IsFocused || box == _box) return;
        Detach();
        if (box.GetVisualDescendants().OfType<TextPresenter>().FirstOrDefault() is not { } presenter) return;
        if (AdornerLayer.GetAdornerLayer(presenter) is not { } layer) return; // keep Avalonia's line
        _box = box;
        _presenter = presenter;
        _layer = layer;
        _line = new Border
        {
            Width = 1.2, IsHitTestVisible = false, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top,
            Background = box.TryFindResource("AccentBrush", box.ActualThemeVariant, out var accent) && accent is IBrush brush ? brush : Brushes.DodgerBlue,
        };
        AdornerLayer.SetAdornedElement(_line, presenter);
        layer.Children.Add(_line);
        box.Classes.Add(HiddenCaret); // App.axaml: TextBox.owncaret hides Avalonia's own line
        box.PropertyChanged += OnBoxChanged;
        presenter.PropertyChanged += OnPresenterChanged;
        Place();
    }

    private static void Detach()
    {
        Blink.Stop();
        if (_box is { } box)
        {
            box.PropertyChanged -= OnBoxChanged;
            box.Classes.Remove(HiddenCaret);
        }
        if (_presenter is { } presenter) presenter.PropertyChanged -= OnPresenterChanged;
        if (_line is { } line) _layer?.Children.Remove(line);
        _box = null;
        _presenter = null;
        _layer = null;
        _line = null;
    }

    private static void OnBoxChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property == TextBox.CaretIndexProperty || e.Property == TextBox.TextProperty || e.Property == TextBox.SelectionStartProperty
            || e.Property == TextBox.SelectionEndProperty || e.Property == Visual.BoundsProperty || e.Property == InputElement.IsEnabledProperty
            || e.Property == TextBox.IsReadOnlyProperty)
            Dispatcher.UIThread.Post(Place, DispatcherPriority.Loaded);
    }

    private static void OnPresenterChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property == Visual.BoundsProperty) Dispatcher.UIThread.Post(Place, DispatcherPriority.Loaded);
    }

    /// <summary>Puts the line where the cursor is and restarts the blinking.</summary>
    private static void Place()
    {
        if (_box is not { } box || _presenter is not { } presenter || _line is not { } line) return;
        var show = box.IsFocused && box.IsEffectivelyEnabled && !box.IsReadOnly && box.SelectionStart == box.SelectionEnd;
        line.IsVisible = show;
        if (!show)
        {
            Blink.Stop();
            return;
        }
        var text = box.Text ?? "";
        var at = Math.Clamp(box.CaretIndex, 0, text.Length);
        Rect r;
        try
        {
            r = presenter.TextLayout.HitTestTextPosition(at);
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or IndexOutOfRangeException)
        {
            line.IsVisible = false;
            return;
        }
        var shown = box.PasswordChar != default ? new string(box.PasswordChar, text.Length) : text;
        var x = GapX(presenter, shown, at, r.X);
        x = Math.Clamp(x, 0, Math.Max(0, presenter.Bounds.Width - line.Width));
        line.Height = Math.Max(1, r.Height);
        line.Margin = new Thickness(x - line.Width / 2, r.Y, 0, 0);
        line.Opacity = 1;
        Blink.Stop();
        Blink.Start();
    }

    /// <summary>
    /// Where the line goes: the middle of the empty space between the ink of the letter before and the letter after the
    /// cursor (from the font's glyph sizes), or 1.5 px after / before the ink at the end / start; the edge itself when the
    /// two letters touch or the font cannot be read.
    /// </summary>
    internal static double GapX(TextPresenter presenter, string text, int at, double boundary)
    {
        var typeface = new Typeface(presenter.FontFamily, presenter.FontStyle, presenter.FontWeight, presenter.FontStretch);
        if (!FontManager.Current.TryGetGlyphTypeface(typeface, out var glyphs)) return boundary;
        var scale = presenter.FontSize / glyphs.Metrics.DesignEmHeight;
        var spacing = presenter.LetterSpacing;
        (double Advance, double Left, double Right)? Ink(char c)
        {
            if (char.IsWhiteSpace(c) || !glyphs.TryGetGlyph(c, out var g) || !glyphs.TryGetGlyphMetrics(g, out var m)) return null;
            return (glyphs.GetGlyphAdvance(g) * scale + spacing, m.XBearing * scale, (m.XBearing + m.Width) * scale);
        }
        var before = at > 0 && at <= text.Length && text[at - 1] != '\n' ? Ink(text[at - 1]) : null;
        var after = at < text.Length && text[at] != '\n' && text[at] != '\r' ? Ink(text[at]) : null;
        double? inkRight = before is { } b ? boundary - b.Advance + b.Right : null;
        double? inkLeft = after is { } a ? boundary + a.Left : null;
        if (inkRight is { } right && inkLeft is { } left) return left - right >= 1 ? (left + right) / 2 : boundary;
        if (inkRight is { } onlyRight) return Math.Max(boundary, onlyRight + 1.5);
        if (inkLeft is { } onlyLeft) return Math.Min(boundary, onlyLeft - 1.5);
        return boundary;
    }
}
