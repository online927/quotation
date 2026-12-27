using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Media;
using Avalonia.VisualTree;

namespace Quotation.Desktop.Services;

/// <summary>Light on a button, a tick that draws itself, a turning circle, a ring, sparks (AN-3 … AN-5, LA-5, QA-5, QA-9).</summary>
public static class Marks
{
    /// <summary>Where on the button it was pressed last (null: with the keyboard → the middle).</summary>
    private static readonly AttachedProperty<Point?> PressedAtProperty = AvaloniaProperty.RegisterAttached<Control, Control, Point?>("PressedAt");
    private static readonly AttachedProperty<bool> LitProperty = AvaloniaProperty.RegisterAttached<Control, Control, bool>("Lit");

    /// <summary>Remembers the point of the press, so the light starts there.</summary>
    public static void Watch(Button button)
    {
        if (button.GetValue(LitProperty)) return;
        button.SetValue(LitProperty, true);
        button.AddHandler(Avalonia.Input.InputElement.PointerPressedEvent, (_, e) => button.SetValue(PressedAtProperty, e.GetPosition(button)),
            Avalonia.Interactivity.RoutingStrategies.Tunnel, handledEventsToo: true);
        button.AddHandler(Avalonia.Input.InputElement.PointerCaptureLostEvent, (_, _) =>
            Avalonia.Threading.Dispatcher.UIThread.Post(() => button.SetValue(PressedAtProperty, null)),
            Avalonia.Interactivity.RoutingStrategies.Direct, handledEventsToo: true);
    }

    private static Visual Face(Control button) =>
        button.GetVisualDescendants().OfType<ContentPresenter>().FirstOrDefault(p => p.TemplatedParent == button) ?? (Visual)button;

    /// <summary>Light spreads over the button from the point of the press (0.55 s).</summary>
    public static void Light(Button button)
    {
        var face = Face(button);
        var at = button.GetValue(PressedAtProperty) ?? new Point(button.Bounds.Width / 2, button.Bounds.Height / 2);
        var corner = face.GetValue(Border.CornerRadiusProperty);
        Ghost.Play(face, "light", 0.55, (d, size, t) =>
        {
            var v = t / 0.55;
            var reach = Math.Sqrt(Math.Pow(Math.Max(at.X, size.Width - at.X), 2) + Math.Pow(Math.Max(at.Y, size.Height - at.Y), 2)) * 1.05;
            var r = reach * Ease.Out(v);
            using (d.PushClip(new RoundedRect(new Rect(size), corner)))
                d.DrawEllipse(new SolidColorBrush(Colors.White, 0.38 * (1 - v)), null, at, r, r);
        });
    }

    /// <summary>
    /// The button's own content steps aside for a tick that draws itself in the middle, stays a moment, and goes.
    /// </summary>
    public static void Tick(Control button, IBrush? colour = null, double hold = 0.75, double size = 16, Action? end = null, double delay = 0)
    {
        var content = (button as ContentControl)?.Presenter?.Child;
        const double draw = 0.24;
        var total = draw + hold + 0.16;
        var brush = colour ?? Brushes.White;
        if (content is not null)
            Motion.Animate(content, "tickhide", total, t => new Pose(Opacity: t < total - 0.16 ? 1 - Ease.Clamp(t / 0.08) : Ease.Clamp((t - total + 0.16) / 0.16)), delay);
        Ghost.Play(Face(button), "tick", total, (d, s, t) =>
        {
            using (d.PushOpacity(1 - Ease.Clamp((t - draw - hold) / 0.16)))
                DrawTick(d, new Point(s.Width / 2, s.Height / 2), size, Ease.Out(t / draw), brush);
        }, end: end, delay: delay);
    }

    /// <summary>A tick, drawn up to a part (0 … 1) of its length.</summary>
    public static void DrawTick(DrawingContext d, Point middle, double size, double part, IBrush brush)
    {
        if (part <= 0) return;
        Point P(double x, double y) => new(middle.X + (x - 0.5) * size, middle.Y + (y - 0.5) * size);
        var (a, b, c) = (P(0.12, 0.54), P(0.40, 0.80), P(0.90, 0.22));
        var pen = new Pen(brush, Math.Max(2, size / 7), lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round);
        const double corner = 0.36;
        var first = Ease.Clamp(part / corner);
        var line = new StreamGeometry();
        using (var g = line.Open())
        {
            g.BeginFigure(a, false);
            g.LineTo(a + (b - a) * first);
            if (part > corner) g.LineTo(b + (c - b) * Ease.Clamp((part - corner) / (1 - corner)));
            g.EndFigure(false);
        }
        d.DrawGeometry(null, pen, line);
    }

    /// <summary>A small turning circle in the middle of the button while something is awaited; <see cref="StopTurning"/> ends it.</summary>
    public static void Turn(Control button, IBrush? colour = null)
    {
        var content = (button as ContentControl)?.Presenter?.Child;
        var brush = colour ?? Brushes.White;
        if (content is not null) Motion.Animate(content, "turnhide", 60, _ => new Pose(Opacity: 0));
        Ghost.Play(Face(button), "turn", 60, (d, s, t) => DrawTurning(d, new Point(s.Width / 2, s.Height / 2), 8, t, brush));
    }

    public static void StopTurning(Control button)
    {
        if ((button as ContentControl)?.Presenter?.Child is { } content) Motion.Stop(content, "turnhide");
        Motion.Stop(Face(button), "turn");
    }

    private static void DrawTurning(DrawingContext d, Point middle, double radius, double t, IBrush brush)
    {
        var from = t * Math.PI * 2 * 1.2;
        const double sweep = Math.PI * 1.45;
        Point P(double a) => new(middle.X + Math.Cos(a) * radius, middle.Y + Math.Sin(a) * radius);
        var arc = new StreamGeometry();
        using (var g = arc.Open())
        {
            g.BeginFigure(P(from), false);
            g.ArcTo(P(from + sweep), new Size(radius, radius), 0, true, SweepDirection.Clockwise);
            g.EndFigure(false);
        }
        d.DrawGeometry(null, new Pen(brush, 2.2, lineCap: PenLineCap.Round), arc);
    }

    private static IBrush? Find(Control c, string key) => c.TryFindResource(key, c.ActualThemeVariant, out var r) ? r as IBrush : null;

    private static readonly AttachedProperty<double> HoppedAtProperty = AvaloniaProperty.RegisterAttached<Control, Control, double>("HoppedAt");

    /// <summary>AN-5: the icon hops once while the work is done …</summary>
    public static void Hop(Control button)
    {
        if (!Motion.On || (button as ContentControl)?.Presenter?.Child is not { } icon) return;
        button.SetValue(HoppedAtProperty, Motion.Now);
        Motion.Hop(icon);
    }

    /// <summary>… and becomes a green tick for about a second, only when it worked.</summary>
    public static void Worked(Control button, double size = 15)
    {
        if (!Motion.On || !button.IsEffectivelyVisible) return;
        Tick(button, Find(button, "GreenBrush") ?? Brushes.Green, hold: 0.8, size: size, delay: Math.Max(0, 0.5 - (Motion.Now - button.GetValue(HoppedAtProperty))));
    }

    /// <summary>
    /// AN-4: the stamp lifts 8 px and comes down (0.2 s); on the hit the button takes its colour, with one soft ring. Off:
    /// it lifts off and the colour fades. The button's state has already changed; its old colour is drawn over it until the hit.
    /// </summary>
    public static void Stamp(Button button, bool on)
    {
        if (!Motion.On || button.Presenter?.Child is not { } icon || !button.IsEffectivelyVisible) return;
        const double hit = 0.2;
        var accent = Find(button, "AccentBrush") ?? Brushes.SteelBlue;
        var plain = Find(button, "SubtleFillBrush");
        var page = Find(button, "PopupBrush");
        var corner = button.Presenter.CornerRadius;
        var path = icon.GetVisualDescendants().OfType<Avalonia.Controls.Shapes.Path>().FirstOrDefault() ?? icon as Avalonia.Controls.Shapes.Path;
        if (!on)
        {
            Ghost.Play(button.Presenter, "stamp", 0.16, (d, s, t) =>
            {
                using (d.PushOpacity(1 - t / 0.16)) d.DrawRectangle(accent, null, new RoundedRect(new Rect(s), corner));
            }, behind: true);
            Motion.Animate(icon, "stampicon", 0.3, t =>
            {
                var up = Math.Sin(t / 0.3 * Math.PI);
                return new Pose(0, -4 * up, 1 + 0.06 * up, 1 + 0.06 * up);
            });
            return;
        }
        var stroke = path?.SetValue(Avalonia.Controls.Shapes.Shape.StrokeProperty, Find(button, "TextBrush"), Avalonia.Data.BindingPriority.Animation);
        Ghost.Play(button.Presenter, "stamp", hit, (d, s, _) =>
        {
            if (page is not null) d.DrawRectangle(page, null, new RoundedRect(new Rect(s), corner));
            if (plain is not null) d.DrawRectangle(plain, null, new RoundedRect(new Rect(s), corner));
        }, behind: true, end: () => stroke?.Dispose());
        Motion.Animate(icon, "stampicon", hit + 0.45, t =>
        {
            if (t < hit * 0.62) { var p = Ease.Out(t / (hit * 0.62)); return new Pose(0, -8 * p, 1 + 0.16 * p, 1 + 0.16 * p); }
            if (t < hit) { var p = Ease.In((t - hit * 0.62) / (hit * 0.38)); return new Pose(0, -8 * (1 - p), 1.16 - 0.2 * p, 1.16 - 0.2 * p); }
            var k = 1 - Spring.Bounce.At(t - hit);
            return new Pose(0, 1.6 * k, 1 - 0.06 * k, 1 - 0.06 * k);
        });
        Ring(button, accent, 0.45, hit, 9);
    }

    /// <summary>QA-9: a star given jumps, with a few sparks; one taken away only dips.</summary>
    public static void Star(Control star, bool given)
    {
        if (!Motion.On) return;
        if (!given)
        {
            Motion.Animate(star, "star", 0.2, t => Pose.Scaled(1 - 0.18 * Math.Sin(t / 0.2 * Math.PI)));
            return;
        }
        var jump = new Spring(22, 0.32);
        Motion.Animate(star, "star", 0.7, t => Pose.Scaled(t < 0.06 ? 1 - 0.3 * t / 0.06 : 0.7 + 0.3 * jump.At(t - 0.06)));
        Sparks(star, new SolidColorBrush(Color.FromRgb(0xF7, 0xB5, 0x1D)));
    }

    /// <summary>One soft ring spreads from the edge of the control.</summary>
    public static void Ring(Control control, IBrush brush, double seconds = 0.45, double delay = 0, double reach = 12)
    {
        var corner = Face(control).GetValue(Border.CornerRadiusProperty).TopLeft;
        if (control is Border b) corner = b.CornerRadius.TopLeft;
        Ghost.Play(control, "ring", seconds, (d, s, t) =>
        {
            if (t <= 0) return;
            var v = t / seconds;
            var grow = reach * Ease.Out(v);
            var r = Math.Min(corner, s.Height / 2);
            r = r <= 0 ? 0 : r + grow;
            using (d.PushOpacity(0.5 * (1 - v)))
                d.DrawRectangle(null, new Pen(brush, 2), new RoundedRect(new Rect(s).Inflate(grow), r));
        }, delay: delay);
    }

    /// <summary>A few sparks fly out of the control (a star given).</summary>
    public static void Sparks(Control control, IBrush brush) =>
        Ghost.Play(control, "sparks", 0.42, (d, s, t) =>
        {
            var v = t / 0.42;
            var far = Ease.Mix(5, 15, Ease.Out(v));
            using (d.PushOpacity(1 - v))
                for (var i = 0; i < 6; i++)
                {
                    var a = i * Math.PI / 3 + 0.5;
                    d.DrawEllipse(brush, null, new Point(s.Width / 2 + Math.Cos(a) * far, s.Height / 2 + Math.Sin(a) * far), 1.7, 1.7);
                }
        });

    /// <summary>A red edge around a box that fades (wrong password, something missing).</summary>
    public static void RedEdge(Control box, IBrush brush, double seconds = 1.6)
    {
        var part = box.GetVisualDescendants().OfType<Border>().FirstOrDefault(x => x.Name == "PART_BorderElement") ?? (Control)box;
        var corner = part.GetValue(Border.CornerRadiusProperty);
        Ghost.Play(part, "rededge", seconds, (d, s, t) =>
        {
            using (d.PushOpacity(t < seconds * 0.55 ? 1 : 1 - (t - seconds * 0.55) / (seconds * 0.45)))
                d.DrawRectangle(null, new Pen(brush, 1.8), new RoundedRect(new Rect(s).Deflate(0.9), corner));
        });
    }
}
