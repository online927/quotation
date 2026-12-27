using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Data;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace Quotation.Desktop.Services;

/// <summary>
/// AN-2: the chosen pill glides to the new choice. Switched on by the STYLE of every pill group (Border.pillbar,
/// Border.heroseg, TabControl.pills, TabControl.sidetabs), so a new group has it by itself. <see cref="Glide"/> is the
/// same movement for other highlights (side menu, the phone's bottom menu, the sign-in boxes, the line being edited).
/// </summary>
public sealed class PillSlide : AvaloniaObject
{
    /// <summary>Set on the group: its choices are the toggle buttons in it, or the tabs of a TabControl.</summary>
    public static readonly AttachedProperty<bool> EnabledProperty =
        AvaloniaProperty.RegisterAttached<PillSlide, Control, bool>("Enabled");

    public static bool GetEnabled(Control c) => c.GetValue(EnabledProperty);
    public static void SetEnabled(Control c, bool value) => c.SetValue(EnabledProperty, value);

    private static readonly AttachedProperty<Group?> GroupProperty =
        AvaloniaProperty.RegisterAttached<PillSlide, Control, Group?>("Group");

    static PillSlide() => EnabledProperty.Changed.AddClassHandler<Control>((c, _) =>
    {
        if (GetEnabled(c) && c.GetValue(GroupProperty) is null) c.SetValue(GroupProperty, new Group(c));
    });

    /// <summary>A choice made while the page is being shown is not a change by the user: no slide.</summary>
    public const double Quiet = 0.35;

    private sealed class Group
    {
        private readonly Control _host;
        private double _shownAt = double.NegativeInfinity;
        private Control? _from, _to;
        private bool _posted;

        public Group(Control host)
        {
            _host = host;
            if (host.GetVisualRoot() is not null) _shownAt = Motion.Now;
            host.AttachedToVisualTree += (_, _) => _shownAt = Motion.Now;
            if (host is TabControl tabs)
                tabs.SelectionChanged += (_, e) =>
                {
                    if (e.Source != tabs) return;
                    if (e.RemovedItems.Count > 0) _from ??= Item(tabs, e.RemovedItems[0]);
                    if (e.AddedItems.Count > 0) _to = Item(tabs, e.AddedItems[0]);
                    Later();
                };
            else
                host.AddHandler(ToggleButton.IsCheckedChangedEvent, (_, e) =>
                {
                    if (e.Source is not ToggleButton button) return;
                    if (button.IsChecked == true) _to = button;
                    else if (_from is null) _from = button;
                    Later();
                }, RoutingStrategies.Bubble, handledEventsToo: true);
        }

        private static Control? Item(TabControl tabs, object? item) => item as TabItem ?? (item is null ? null : tabs.ContainerFromItem(item));

        /// <summary>After both choices changed, but before the next frame is drawn.</summary>
        private void Later()
        {
            if (_posted) return;
            _posted = true;
            Dispatcher.UIThread.Post(() =>
            {
                _posted = false;
                var (from, to) = (_from, _to);
                _from = _to = null;
                if (from is null || to is null || from == to || !Motion.On || Motion.Now - _shownAt < Quiet) return;
                Visual? on = _host is TabControl tabs ? tabs.GetVisualDescendants().OfType<ItemsPresenter>().FirstOrDefault() : _host;
                if (on is not null && PartOf(from) is { } a && PartOf(to) is { } b) Glide(on, a, b);
            }, DispatcherPriority.Normal);
        }
    }

    /// <summary>The part of a choice that carries the highlight's colour.</summary>
    public static Control? PartOf(Control choice) =>
        choice.GetVisualDescendants().OfType<Control>().FirstOrDefault(v => v.TemplatedParent == choice &&
            (v is Border { Name: "seg" or "pill" or "PART_LayoutRoot" or "PART_Highlight" } || v is ContentPresenter { Name: "PART_ContentPresenter" }));

    private sealed class Flight
    {
        public Rect Now;
        public Control Part = null!;
        public List<IDisposable> Hidden = [];
    }

    private static readonly AttachedProperty<Flight?> FlightProperty =
        AvaloniaProperty.RegisterAttached<PillSlide, Visual, Flight?>("Flight");

    /// <summary>
    /// The highlight of <paramref name="from"/> glides to <paramref name="to"/> (parts whose background is the highlight),
    /// drawn on <paramref name="on"/> under the texts. Called again in the middle it goes on from where it is.
    /// </summary>
    /// <param name="resting">The highlight would pass behind a coloured background (the sign-in boxes): both plain
    /// backgrounds are drawn under it instead.</param>
    public static void Glide(Visual on, Control from, Control to, Spring? spring = null, bool resting = false, Rect? startAt = null)
    {
        if (!Motion.On || on.GetVisualRoot() is null) return;
        var flying = on.GetValue(FlightProperty);
        var start = flying?.Now;
        Motion.Stop(on, "glide");
        (on as Avalonia.Layout.Layoutable)?.UpdateLayout();
        start ??= startAt ?? Ghost.RectOn(from, on);
        if (start is not { } a || Ghost.RectOn(to, on) is not { } first || a == first) return;
        var background = to.GetValue(Border.BackgroundProperty);
        var edge = to.GetValue(Border.BorderBrushProperty);
        var thick = to.GetValue(Border.BorderThicknessProperty);
        var corner = to.GetValue(Border.CornerRadiusProperty);
        var shadow = to.GetValue(Border.BoxShadowProperty);
        if (background is null && edge is null) return;
        var s = spring ?? Spring.Follow;
        var flight = new Flight { Now = a, Part = to };
        flight.Hidden.Add(to.SetValue(Border.BackgroundProperty, Brushes.Transparent, BindingPriority.Animation)!);
        flight.Hidden.Add(to.SetValue(Border.BorderBrushProperty, Brushes.Transparent, BindingPriority.Animation)!);
        flight.Hidden.Add(to.SetValue(Border.BoxShadowProperty, default, BindingPriority.Animation)!);
        IBrush? plain = null;
        if (resting)
        {
            plain = from.GetValue(Border.BackgroundProperty);
            flight.Hidden.Add(from.SetValue(Border.BackgroundProperty, Brushes.Transparent, BindingPriority.Animation)!);
        }
        on.SetValue(FlightProperty, flight);
        var pen = edge is null || thick.Left + thick.Top + thick.Right + thick.Bottom <= 0 ? null : new Pen(edge, Math.Max(thick.Left, thick.Bottom));
        Ghost.Play(on, "glide", s.Settle, (c, _, _) =>
        {
            if (plain is not null)
            {
                c.DrawRectangle(plain, null, new RoundedRect(Ghost.RectOn(from, on) ?? a, corner));
                c.DrawRectangle(plain, null, new RoundedRect(Ghost.RectOn(to, on) ?? first, corner));
            }
            c.DrawRectangle(background, pen, new RoundedRect(flight.Now, corner), shadow);
        }, behind: true, end: () =>
        {
            on.SetValue(FlightProperty, null);
            foreach (var hidden in flight.Hidden) hidden?.Dispose();
        }, step: t =>
        {
            // the target is measured on every frame: a text or the window may have changed
            var b = Ghost.RectOn(to, on) ?? first;
            var p = s.At(t);
            flight.Now = new Rect(Ease.Mix(a.X, b.X, p), Ease.Mix(a.Y, b.Y, p), Math.Max(1, Ease.Mix(a.Width, b.Width, p)), Math.Max(1, Ease.Mix(a.Height, b.Height, p)));
        });
    }

    /// <summary>The highlight is on its way on this control (tests).</summary>
    internal static Rect? GlideNow(Visual on) => on.GetValue(FlightProperty)?.Now;
}
