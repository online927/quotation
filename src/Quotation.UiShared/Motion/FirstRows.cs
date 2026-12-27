using Avalonia.Controls;
using Avalonia.VisualTree;

namespace Quotation.Desktop.Services;

/// <summary>
/// AN-10: the first rows of a list appear one after another, only when its page opens; not while searching, filtering,
/// scrolling or loading more.
/// </summary>
public static class FirstRows
{
    /// <summary>Call once, before the page is shown.</summary>
    public static void Watch(Control page, ItemsControl list, double distance = 12)
    {
        double opened = double.NaN, first = double.NaN;
        var count = 0;
        page.AttachedToVisualTree += (_, _) => (opened, first, count) = (Motion.Now, double.NaN, 0);
        page.DetachedFromVisualTree += (_, _) => opened = double.NaN;
        list.ContainerPrepared += (_, e) =>
        {
            if (!Motion.On || double.IsNaN(opened) || e.Container.GetVisualRoot() is null) return;
            var now = Motion.Now;
            if (double.IsNaN(first))
            {
                if (now - opened > 6) { opened = double.NaN; return; } // typed or filtered meanwhile
                first = now;
            }
            if (now - first > 0.12 || count >= 40) { opened = double.NaN; return; }
            Motion.Rise(e.Container, distance, 0.18, 0.03 + Math.Min(count++, 9) * 0.024);
        };
        page.AddHandler(Avalonia.Input.InputElement.TextInputEvent, (_, _) => opened = double.NaN, Avalonia.Interactivity.RoutingStrategies.Tunnel);
    }
}
