using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace Quotation.Desktop.Services;

/// <summary>
/// A text whose digits roll to a new amount (AN-7). Its Text is always the real one; only the
/// drawing is on its way.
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

    internal const double RollSeconds = 0.5;

    /// <summary>What is drawn now (tests).</summary>
    internal bool IsRolling => _time >= 0;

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

    protected override void RenderTextLayout(DrawingContext context, Point origin)
    {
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
