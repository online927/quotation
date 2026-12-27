using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.VisualTree;

namespace Quotation.Desktop.Services;

/// <summary>QA-4: what is missing shows itself: the page glides to it (when it is out of sight), one shake, a red edge.</summary>
public static class Attention
{
    /// <param name="place">What must be in sight.</param>
    /// <param name="box">What shakes and gets the red edge.</param>
    public static void Show(ScrollViewer page, Control place, Control box, IBrush red, Action? focus = null)
    {
        if (page.Content is not Visual content || Ghost.RectOn(place, content) is not { } r) return;
        var from = page.Offset.Y;
        var view = page.Viewport.Height;
        var to = r.Y - 30 < from || r.Bottom + 30 > from + view
            ? Math.Clamp(r.Y - Math.Min(90, view / 4), 0, Math.Max(0, page.Extent.Height - view)) : from;
        focus?.Invoke(); // may scroll the page by itself: the glide starts where the page was
        const double glide = 0.45;
        var far = Math.Abs(to - from) > 1;
        void Go(double y) => page.Offset = new Vector(page.Offset.X, y);
        if (Motion.On && far)
            Motion.Play(page, "glide", glide, t =>
            {
                var v = Ease.Clamp(t / glide);
                Go(Ease.Mix(from, to, v * v * (3 - 2 * v)));
            }, () => Go(to));
        else Go(to);
        Motion.Animate(box, "shake", 0.55, t => new Pose(9 * Math.Sin(t * 34) * Math.Exp(-t * 6.5)), far ? glide - 0.03 : 0);
        Marks.RedEdge(box, red, 2.4);
    }
}
