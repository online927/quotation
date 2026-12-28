namespace Quotation.Desktop.Services;

/// <summary>
/// The four springs of the app's animations (Round 56): how far a thing has come (0 → 1) after a time. A spring starts
/// fast and settles softly; only <see cref="Bounce"/> goes visibly past its place.
/// </summary>
public readonly record struct Spring(double Speed, double Damping)
{
    /// <summary>Pop-up windows, cards and the sketch.</summary>
    public static readonly Spring Panel = new(15, 0.78);
    /// <summary>Things that follow the choice: pills, the menu's highlight, lines making room.</summary>
    public static readonly Spring Follow = new(22, 0.82);
    /// <summary>Small signs: the stamp, a star, the hop of an icon.</summary>
    public static readonly Spring Bounce = new(25, 0.42);
    /// <summary>Closing: never bounces.</summary>
    public static readonly Spring Closing = new(19, 1);

    /// <summary>The highlight of the menu: quick, never past its place (NV-1).</summary>
    public static readonly Spring Menu = new(28, 1);

    /// <summary>0 at the start, 1 when settled.</summary>
    public double At(double t)
    {
        if (t <= 0) return 0;
        var wt = Speed * t;
        if (Damping >= 1) return 1 - Math.Exp(-wt) * (1 + wt);
        var wd = Speed * Math.Sqrt(1 - Damping * Damping);
        var k = Damping * Speed / wd;
        return 1 - Math.Exp(-Damping * wt) * (Math.Cos(wd * t) + k * Math.Sin(wd * t));
    }

    /// <summary>Seconds until nothing moves any more (less than 0.3 % left).</summary>
    public double Settle => Damping >= 1 ? 8.0 / Speed : 5.8 / (Damping * Speed);
}

/// <summary>Small curves used beside the springs.</summary>
public static class Ease
{
    public static double Clamp(double v) => v < 0 ? 0 : v > 1 ? 1 : v;
    /// <summary>Fast at first, soft at the end.</summary>
    public static double Out(double v) { v = 1 - Clamp(v); return 1 - v * v * v; }
    /// <summary>Slow at first (a thing that falls).</summary>
    public static double In(double v) { v = Clamp(v); return v * v; }
    public static double Mix(double a, double b, double v) => a + (b - a) * v;
}
