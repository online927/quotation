using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.VisualTree;
using Path = Avalonia.Controls.Shapes.Path;
using Quotation.Desktop.Services;
using Quotation.Desktop.ViewModels;

namespace Quotation.Desktop.Views;

public partial class DashboardView : UserControl
{
    public DashboardView()
    {
        InitializeComponent();
        DataContextChanged += (_, _) =>
        {
            if (DataContext is DashboardViewModel vm)
                vm.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(DashboardViewModel.Stats)) FillIn(); };
        };
    }

    // ------------------------------------------------------------------ AN-8 (Round 56): the Dashboard fills itself in

    private bool _filled;

    protected override void OnLoaded(Avalonia.Interactivity.RoutedEventArgs e)
    {
        base.OnLoaded(e);
        FillIn();
    }

    /// <summary>Once, when the page opens and its figures are there: numbers count up, graphs, bars and the ring draw
    /// themselves (about 0.9 s). A refresh (F5) or another period does not repeat it.</summary>
    private void FillIn()
    {
        if (_filled || !IsLoaded || DataContext is not DashboardViewModel { Stats: not null }) return;
        _filled = true;
        if (!Motion.On) return;
        Avalonia.Threading.Dispatcher.UIThread.Post(() =>
        {
            UpdateLayout();
            foreach (var number in new[] { ValueTile, CountTile, AverageTile, BiggestNumber, WonNumber }) number.CountUp();
            foreach (var graph in this.GetVisualDescendants().OfType<Path>().Where(p => p.Classes.Contains("spark")))
                Reveal(graph, 0.85, v => new RectangleGeometry(new Rect(-3, -3, (graph.Bounds.Width + 6) * v, graph.Bounds.Height + 6)));
            foreach (var arc in OutcomeRing.Children.OfType<Path>()) Reveal(arc, 0.95, v => Slice(new Point(60, 60), 70, v));
            var i = 0;
            foreach (var bar in TopCustomersList.GetVisualDescendants().OfType<ProgressBar>())
            {
                var (goal, value) = (bar.Value, new Pushed<double>(bar, Avalonia.Controls.Primitives.RangeBase.ValueProperty));
                Motion.Play(bar, "fill", 0.8, t => value.Set(goal * Math.Min(1, Spring.Panel.At(t))), value.Dispose, 0.08 * i++);
            }
        }, Avalonia.Threading.DispatcherPriority.Normal);
    }

    private static void Reveal(Path part, double seconds, Func<double, Geometry> shown)
    {
        var clip = new Pushed<Geometry?>(part, ClipProperty);
        Motion.Play(part, "reveal", seconds, t => clip.Set(shown(Ease.Out(t / seconds))), clip.Dispose);
    }

    /// <summary>A slice of a round, from the top clockwise.</summary>
    private static Geometry Slice(Point middle, double radius, double part)
    {
        if (part >= 0.999) return new RectangleGeometry(new Rect(middle.X - radius, middle.Y - radius, radius * 2, radius * 2));
        var end = -Math.PI / 2 + part * Math.PI * 2;
        var slice = new StreamGeometry();
        using var g = slice.Open();
        g.BeginFigure(middle, true);
        g.LineTo(new Point(middle.X, middle.Y - radius));
        g.ArcTo(new Point(middle.X + Math.Cos(end) * radius, middle.Y + Math.Sin(end) * radius), new Size(radius, radius), 0, part > 0.5, SweepDirection.Clockwise);
        g.EndFigure(true);
        return slice;
    }

    // The festival greeting follows the look on the screens (it can come on after the page opened)
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        ThemeService.ColoursChanged += OnLookChanged;
        OnLookChanged();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        ThemeService.ColoursChanged -= OnLookChanged;
        base.OnDetachedFromVisualTree(e);
    }

    private void OnLookChanged() => (DataContext as DashboardViewModel)?.FestivalChanged();
}
