using System.Globalization;
using System.Text.RegularExpressions;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace Quotation.Desktop.Services;

/// <summary>
/// A text whose digits roll to a new amount (AN-7), or that counts up from 0 once when its page opens (AN-8). Its Text is
/// always the real one; only the drawing is on its way.
/// </summary>
public class MotionText : TextBlock
{
    protected override Type StyleKeyOverride => typeof(TextBlock);

    /// <summary>The digits that change roll, like a counter.</summary>
    public static readonly StyledProperty<bool> RollsProperty = AvaloniaProperty.Register<MotionText, bool>(nameof(Rolls));
    public bool Rolls { get => GetValue(RollsProperty); set => SetValue(RollsProperty, value); }

    /// <summary>No rolling while this is true (a quotation is being opened).</summary>
    public static readonly StyledProperty<bool> QuietProperty = AvaloniaProperty.Register<MotionText, bool>(nameof(Quiet));
    public bool Quiet { get => GetValue(QuietProperty); set => SetValue(QuietProperty, value); }

    private double _shownAt = double.NegativeInfinity;
    private string? _old;
    private double _time = -1;
    private string? _counting;

    internal const double RollSeconds = 0.5;
    public const double CountSeconds = 0.9;

    /// <summary>What is drawn now (tests).</summary>
    internal bool IsRolling => _time >= 0;
    internal string? CountingText => _counting;

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _shownAt = Motion.Now;
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property != TextProperty || !Rolls) return;
        var old = change.GetOldValue<string?>();
        var now = change.GetNewValue<string?>();
        if (Quiet || !Motion.On || !IsEffectivelyVisible || string.IsNullOrEmpty(old) || string.IsNullOrEmpty(now)
            || Motion.Now - _shownAt < PillSlide.Quiet || !now.Any(char.IsDigit) || !old.Any(char.IsDigit)) return;
        RollFrom(old);
    }

    /// <summary>The digits roll from another text to the present one.</summary>
    public void RollFrom(string old, double delay = 0)
    {
        _old = old;
        Motion.Play(this, "roll", RollSeconds, t => { _time = t; InvalidateVisual(); }, () => { _time = -1; _old = null; InvalidateVisual(); }, delay);
    }

    /// <summary>Counts from 0 to the present value ("₹ 12.4 L", "1,204"); another text while counting ends it.</summary>
    public void CountUp(double delay = 0)
    {
        var goal = Text ?? "";
        if (Numbers.Match(goal) is not { Success: true } m
            || !decimal.TryParse(m.Value.Replace(",", ""), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var value) || value == 0) return;
        var places = m.Value.Contains('.') ? m.Value.Length - m.Value.IndexOf('.') - 1 : 0;
        var commas = m.Value.Contains(',');
        Motion.Play(this, "count", CountSeconds, t =>
        {
            if (Text != goal) { Avalonia.Threading.Dispatcher.UIThread.Post(() => Motion.Stop(this, "count")); _counting = null; InvalidateVisual(); return; }
            var part = Math.Round(value * (decimal)Ease.Out(t / CountSeconds), places);
            _counting = goal[..m.Index] + Written(part, places, commas) + goal[(m.Index + m.Length)..];
            InvalidateVisual();
        }, () => { _counting = null; InvalidateVisual(); }, delay);
    }

    private static readonly Regex Numbers = new(@"\d[\d,]*(\.\d+)?", RegexOptions.CultureInvariant);

    /// <summary>With Indian commas (12,34,567.89) when the goal has commas.</summary>
    private static string Written(decimal value, int places, bool commas)
    {
        var text = value.ToString("F" + places, CultureInfo.InvariantCulture);
        if (!commas) return text;
        var dot = text.IndexOf('.');
        var whole = dot < 0 ? text : text[..dot];
        var rest = dot < 0 ? "" : text[dot..];
        if (whole.Length > 3)
        {
            var head = whole[..^3];
            var tail = whole[^3..];
            var groups = new List<string>();
            while (head.Length > 2) { groups.Insert(0, head[^2..]); head = head[..^2]; }
            if (head.Length > 0) groups.Insert(0, head);
            whole = string.Join(",", groups) + "," + tail;
        }
        return whole + rest;
    }

    protected override void RenderTextLayout(DrawingContext context, Point origin)
    {
        if (_counting is { } counting)
        {
            var right = TextAlignment == TextAlignment.Right || HorizontalAlignment == Avalonia.Layout.HorizontalAlignment.Right;
            var text = Written(counting);
            context.DrawText(text, new Point(right ? Bounds.Width - text.Width : origin.X, origin.Y));
            return;
        }
        if (_time < 0 || _old is not { } old || Text is not { } now)
        {
            base.RenderTextLayout(context, origin);
            return;
        }
        // Compared from the right end, so ₹9,500.00 → ₹10,250.00 rolls only what changes.
        var height = TextLayout.Height;
        for (var i = 0; i < now.Length; i++)
        {
            var place = TextLayout.HitTestTextPosition(i);
            var x = origin.X + place.X;
            var fromRight = now.Length - i;
            var was = old.Length - fromRight is >= 0 and var o ? old[o] : ' ';
            var c = now[i];
            if (c == ' ') continue;
            if (was == c) { context.DrawText(Written(c.ToString()), new Point(x, origin.Y)); continue; }
            // the digits on the right start first, like a counter
            var p = Spring.Follow.At(Math.Max(0, _time - Math.Min(fromRight, 8) * 0.012));
            var up = !(char.IsDigit(was) && char.IsDigit(c)) || c > was ? 1 : -1;
            using (context.PushClip(new Rect(x - 1, origin.Y, place.Width + 2, height)))
            {
                if (was != ' ') context.DrawText(Written(was.ToString()), new Point(x, origin.Y - up * height * p));
                context.DrawText(Written(c.ToString()), new Point(x, origin.Y + up * height * (1 - p)));
            }
        }
    }

    private FormattedText Written(string text) =>
        new(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface(FontFamily, FontStyle, FontWeight, FontStretch), FontSize, Foreground);
}
