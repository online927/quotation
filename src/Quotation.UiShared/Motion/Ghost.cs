using System.Runtime.CompilerServices;
using Avalonia;
using Avalonia.Collections;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.VisualTree;

namespace Quotation.Desktop.Services;

/// <summary>
/// A thin drawing over (or under) the content of a control, only while an animation runs: the gliding pill, light, ticks,
/// a flying copy of a line. It takes no clicks and no room, and is gone afterwards.
/// </summary>
public sealed class Ghost : Control
{
    private Action<DrawingContext, Size>? _draw;
    private Visual? _host;

    private Ghost()
    {
        IsHitTestVisible = false;
        Focusable = false;
        ClipToBounds = false;
    }

    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "get_VisualChildren")]
    private static extern IAvaloniaList<Visual> Children(Visual visual);

    /// <summary>
    /// Puts a drawing on the control. <paramref name="behind"/>: under its content (over its own background). Do not use it on
    /// a panel whose children come and go.
    /// </summary>
    public static Ghost On(Visual host, Action<DrawingContext, Size> draw, bool behind = false)
    {
        var ghost = new Ghost { _draw = draw, _host = host };
        var children = Children(host);
        if (behind) children.Insert(0, ghost); else children.Add(ghost);
        ghost.Place();
        return ghost;
    }

    /// <summary>Draws again (one frame of the animation).</summary>
    public void Redraw()
    {
        Place();
        InvalidateVisual();
    }

    private void Place()
    {
        if (_host is null) return;
        var size = _host.Bounds.Size;
        if (IsArrangeValid && Bounds.Size == size) return;
        Measure(size);
        Arrange(new Rect(size));
    }

    protected override Size MeasureOverride(Size availableSize) => default;
    protected override Size ArrangeOverride(Size finalSize) => finalSize;

    public void Remove()
    {
        if (_host is null) return;
        Children(_host).Remove(this);
        _host = null;
    }

    public override void Render(DrawingContext context)
    {
        if (_host is not null) _draw?.Invoke(context, Bounds.Size);
    }

    /// <summary>Draws on a control for some time: <paramref name="draw"/> gets the time in seconds;
    /// <paramref name="step"/> runs before each frame, also when nothing is drawn (the control is out of sight).</summary>
    public static void Play(Visual host, string key, double seconds, Action<DrawingContext, Size, double> draw, bool behind = false,
        double delay = 0, Action? end = null, Action<double>? step = null)
    {
        Motion.Stop(host, key);
        if (!Motion.On || host.GetVisualRoot() is null) { end?.Invoke(); return; }
        var time = 0.0;
        var ghost = On(host, (c, s) => draw(c, s, time), behind);
        Motion.Play(host, key, seconds, t => { time = t; step?.Invoke(t); ghost.Redraw(); }, () => { ghost.Remove(); end?.Invoke(); }, delay);
    }

    /// <summary>A picture of a control as it is now (null when it has no size). Works for a control that was just hidden by its parent.</summary>
    public static RenderTargetBitmap? Picture(Visual visual, Visual? on = null)
    {
        var size = visual.Bounds.Size;
        if (size.Width < 1 || size.Height < 1 || size.Width > 4000 || size.Height > 4000) return null;
        var scale = TopLevel.GetTopLevel(on ?? visual)?.RenderScaling ?? 1;
        try
        {
            var bitmap = new RenderTargetBitmap(new PixelSize((int)Math.Ceiling(size.Width * scale), (int)Math.Ceiling(size.Height * scale)),
                new Vector(96 * scale, 96 * scale));
            bitmap.Render(visual);
            return bitmap;
        }
        catch (Exception)
        {
            return null; // no picture, no animation; the action itself is already done
        }
    }

    /// <summary>Where a control is on another one.</summary>
    public static Rect? RectOn(Visual visual, Visual host)
    {
        if (visual.Bounds.Width <= 0 || visual.GetVisualRoot() is null) return null;
        // the resting place: animations that move the control are not counted (the layout places add up)
        double x = 0, y = 0;
        Visual? v = visual;
        while (v is not null && v != host)
        {
            x += v.Bounds.X;
            y += v.Bounds.Y;
            v = v.GetVisualParent();
        }
        return v is null ? null : new Rect(x, y, visual.Bounds.Width, visual.Bounds.Height);
    }
}
