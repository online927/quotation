using Avalonia;
using Avalonia.Layout;
using Avalonia.VisualTree;

namespace Quotation.Desktop.Services;

/// <summary>
/// Things that changed place glide from where they were: remember the places, change the page, then <see cref="Play"/>.
/// </summary>
public sealed class Flip
{
    private readonly Visual _on;
    private readonly List<(Layoutable Control, double Y)> _places = [];

    private Flip(Visual on) => _on = on;

    public static Flip Remember(Visual on, IEnumerable<Layoutable> controls)
    {
        var flip = new Flip(on);
        if (!Motion.On) return flip;
        foreach (var c in controls)
            if (c.IsEffectivelyVisible && Ghost.RectOn(c, on) is { } r) flip._places.Add((c, r.Y + Motion.ShiftOf(c, "flip"))); // where it is drawn, also in the middle of a movement
        return flip;
    }

    /// <summary>After the change: the new places are worked out and everything that moved up or down glides there.</summary>
    public void Play(Spring? spring = null)
    {
        if (_places.Count == 0 || !Motion.On) return;
        (_on as Layoutable)?.UpdateLayout();
        foreach (var (c, y) in _places)
        {
            if (Ghost.RectOn(c, _on) is not { } now) continue;
            if (Math.Abs(now.Y - y) > 0.5) Motion.SlideFrom(c, 0, y - now.Y, spring ?? Spring.Follow, key: "flip");
            else Motion.Stop(c, "flip");
        }
    }
}
