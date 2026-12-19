using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Quotation.Core.Domain;
using Quotation.Desktop.Services;
using Quotation.Desktop.ViewModels;
using Quotation.Desktop.Views;
using Xunit.Abstractions;

namespace Quotation.Desktop.Tests;

/// <summary>IC-1 (Round 54): the drawing inside every icon-only button sits exactly in the middle of the button.</summary>
public class Round54IconCentreTests(ITestOutputHelper output)
{
    private const double Tolerance = 0.5;

    /// <summary>Buttons whose whole content is drawn shapes (no words): where the drawing is off the button's middle.</summary>
    internal static IEnumerable<string> OffCentre(Visual root, string where)
    {
        foreach (var button in root.GetVisualDescendants().OfType<Button>())
        {
            if (button is ToggleSwitch || !button.IsEffectivelyVisible || button.Bounds.Width < 8 || button.Bounds.Height < 8) continue;
            var leaves = button.GetVisualDescendants().Where(v => v.IsEffectivelyVisible && !v.GetVisualChildren().Any()).ToList();
            var shapes = leaves.OfType<Shape>().Where(s => s.RenderedGeometry is not null).ToList();
            if (shapes.Count == 0 || leaves.OfType<TextBlock>().Any(t => !string.IsNullOrWhiteSpace(t.Text))) continue;
            Rect? ink = null;
            foreach (var shape in shapes)
            {
                if (shape.TransformToVisual(button) is not { } m) continue;
                var r = shape.RenderedGeometry!.Bounds.TransformToAABB(m);
                ink = ink is { } u ? u.Union(r) : r;
            }
            if (ink is not { } box) continue;
            var dx = box.Center.X - button.Bounds.Width / 2;
            var dy = box.Center.Y - button.Bounds.Height / 2;
            if (Math.Abs(dx) > Tolerance || Math.Abs(dy) > Tolerance)
                yield return $"{where}: {button.Name ?? button.Classes.FirstOrDefault() ?? "button"} ({string.Join('.', button.Classes)}) off by {dx:0.0},{dy:0.0} px";
        }
    }

    [AvaloniaFact]
    public async Task Icons_sit_in_the_middle_of_their_buttons_on_every_page()
    {
        using var server = new TestServer(products: 60, customers: 20, today: new DateOnly(2026, 9, 30));
        var config = new ClientConfig { FilePath = System.IO.Path.Combine(server.DataDirectory, "c.json") };
        var session = new AppSession(config, _ => server.CreateApi()) { Documents = new RecordingLauncher(config) };
        await session.Api.LoginAsync("admin", "admin123");
        using var shell = new ShellViewModel(session, () => { });
        var window = new MainWindow { DataContext = new MainWindowViewModel(session) { Content = shell }, Width = 1366, Height = 768 };
        window.Show();
        await UiHelpers.WaitUntil(() => shell.CurrentPage is DashboardViewModel { IsBusy: false });
        var problems = new List<string>();
        foreach (var theme in new[] { Contracts.AppTheme.GlassBlue, Contracts.AppTheme.Midnight })
        {
            session.ApplyTheme(theme);
            foreach (var key in shell.NavItems.Select(n => n.Key).Append("new").ToList())
            {
                if (key == "new") shell.Navigate("new"); else shell.Navigate(key);
                await Task.Delay(250);
                Dispatcher.UIThread.RunJobs();
                window.UpdateLayout();
                problems.AddRange(OffCentre(window, $"{theme}/{key}"));
            }
        }
        problems = problems.Distinct().ToList();
        foreach (var p in problems) output.WriteLine(p);
        Assert.Empty(problems);
    }
}
