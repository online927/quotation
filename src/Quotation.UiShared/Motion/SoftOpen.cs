using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace Quotation.Desktop.Services;

/// <summary>
/// AN-1: pop-up windows open with a soft spring and close quickly without a bounce. The window itself is there (or gone)
/// at once, with the keyboard; only its picture moves. Set on the dark background (its child is the window), or on a card.
/// </summary>
public sealed class SoftOpen : AvaloniaObject
{
    /// <summary>"grow": from 88 %; "drop": also comes down 14 px (Ctrl+K); "sheet": rises from below (phone); "card": the
    /// control itself is the window (no dark background).</summary>
    public static readonly AttachedProperty<string?> KindProperty = AvaloniaProperty.RegisterAttached<SoftOpen, Control, string?>("Kind");
    public static string? GetKind(Control c) => c.GetValue(KindProperty);
    public static void SetKind(Control c, string? value) => c.SetValue(KindProperty, value);

    private static readonly AttachedProperty<bool> WatchedProperty = AvaloniaProperty.RegisterAttached<SoftOpen, Control, bool>("Watched");
    /// <summary>When a picture of the closing window is on its way (tests).</summary>
    internal const string OpenKey = "open", CloseKey = "close";

    static SoftOpen() => KindProperty.Changed.AddClassHandler<Control>((c, _) =>
    {
        if (c.GetValue(WatchedProperty)) return;
        c.SetValue(WatchedProperty, true);
        c.PropertyChanged += (_, e) =>
        {
            if (e.Property != Visual.IsVisibleProperty || !Motion.On) return;
            if (c.IsVisible) Opened(c); else Closed(c);
        };
    });

    private static Control? CardOf(Control c) => GetKind(c) == "card" ? c : (c as Decorator)?.Child ?? (c as Panel)?.Children.LastOrDefault()
        ?? ((c as ContentControl)?.Content as Decorator)?.Child;

    private static void Opened(Control c)
    {
        if (c.GetVisualParent() is Visual parent) Motion.Stop(parent, CloseKey);
        if (CardOf(c) is { } card) Open(c, card, GetKind(c) ?? "grow");
    }

    /// <summary>Plays the opening: the window grows (or rises), the dark background fades in.</summary>
    public static void Open(Control back, Control card, string kind)
    {
        var s = Spring.Panel;
        if (back != card) Motion.Animate(back, "fade", 0.14, t => new Pose(Opacity: Ease.Clamp(t / 0.14)));
        Motion.Animate(card, OpenKey, s.Settle, t => PoseAt(s.At(t), Ease.Clamp(t / 0.14), kind, card.Bounds.Height));
    }

    private static Pose PoseAt(double p, double opacity, string kind, double height) => kind switch
    {
        "sheet" => new Pose(0, Math.Max(-6, (1 - p) * Math.Max(height, 240))),
        "drop" => new Pose(0, (1 - p) * -14, Ease.Mix(0.88, 1, p), Ease.Mix(0.88, 1, p), 0, opacity),
        _ => Pose.Scaled(Ease.Mix(0.88, 1, p), opacity),
    };

    private static void Closed(Control c)
    {
        if (CardOf(c) is not { } card || c.GetVisualParent() is not { } parent || c.GetVisualRoot() is null) return;
        var back = c == card ? null : (c as Border)?.Background ?? (c as Panel)?.Background;
        var place = Ghost.RectOn(card, parent);
        Motion.Stop(card, OpenKey);
        Motion.Stop(c, "fade");
        if (place is null || Ghost.Picture(card, parent) is not { } picture) return;
        var shade = Ghost.RectOn(c, parent) ?? default;
        Close(parent, picture, place.Value, back, shade, GetKind(c) == "sheet");
    }

    /// <summary>The picture of a window that has just gone: smaller and see-through in 0.11 s (a sheet goes down).</summary>
    public static void Close(Visual on, Bitmap picture, Rect place, IBrush? back, Rect shade, bool sheet)
    {
        var seconds = sheet ? 0.18 : 0.11;
        Ghost.Play(on, CloseKey, seconds, (d, _, t) =>
        {
            var v = Ease.Clamp(t / seconds);
            using (d.PushOpacity(1 - v))
                if (back is not null) d.FillRectangle(back, shade);
            var scale = sheet ? 1 : 1 - 0.06 * v;
            var y = sheet ? place.Height * Ease.In(v) : 0;
            var r = new Rect(place.Center.X - place.Width * scale / 2, place.Center.Y - place.Height * scale / 2 + y, place.Width * scale, place.Height * scale);
            using (d.PushOpacity(sheet ? 1 : 1 - v)) d.DrawImage(picture, r);
        }, end: picture.Dispose);
    }

    /// <summary>
    /// The same for a card in a Popup (customer details): it is gone at once when it closes, so its picture is taken when it
    /// has opened.
    /// </summary>
    public static void Watch(Avalonia.Controls.Primitives.Popup popup)
    {
        RenderTargetBitmap? picture = null;
        Rect place = default;
        void Take()
        {
            if (!popup.IsOpen || popup.Child is not { } card || TopLevel.GetTopLevel(popup) is not { } top || card.GetVisualRoot() is null) return;
            picture?.Dispose();
            picture = Ghost.Picture(card);
            if (picture is not null) place = new Rect(top.PointToClient(card.PointToScreen(default)), card.Bounds.Size);
        }
        popup.Opened += (_, _) =>
        {
            if (!Motion.On || popup.Child is not { } card) return;
            Open(card, card, "card");
            DispatcherTimer.RunOnce(Take, TimeSpan.FromSeconds(0.45), DispatcherPriority.Background);
        };
        popup.Closed += (_, _) =>
        {
            if (picture is not { } last) return;
            picture = null;
            if (Motion.On && popup.GetVisualParent() is Visual && TopLevel.GetTopLevel(popup) is { } top) Close(top, last, place, null, default, false);
            else last.Dispose();
        };
    }
}
