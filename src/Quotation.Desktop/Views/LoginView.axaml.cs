using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;

namespace Quotation.Desktop.Views;

public partial class LoginView : UserControl
{
    public LoginView() => InitializeComponent();

    private DispatcherTimer? _creditTimer;

    /// <summary>EG-5: the tick on the sketch fills in and a small card says "Made by Mohamed" for about 3 seconds.</summary>
    public void OnCreditTick(object? sender, PointerPressedEventArgs e)
    {
        if (this.FindControl<Border>("CreditTick") is not { } tick || this.FindControl<Border>("CreditBubble") is not { } bubble) return;
        var accent = this.TryFindResource("AccentBrush", ActualThemeVariant, out var a) && a is IBrush b ? b : Brushes.SteelBlue;
        tick.Background = accent;
        if (this.FindControl<Avalonia.Controls.Shapes.Path>("CreditTickMark") is { } mark) mark.Stroke = Brushes.White;
        tick.RenderTransform = new ScaleTransform(1.08, 1.08);
        bubble.IsVisible = true;
        _creditTimer?.Stop();
        _creditTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
        _creditTimer.Tick += (_, _) =>
        {
            _creditTimer?.Stop();
            bubble.IsVisible = false;
            tick.Background = Brushes.Transparent;
            tick.RenderTransform = null;
            if (this.FindControl<Avalonia.Controls.Shapes.Path>("CreditTickMark") is { } m) m.Stroke = new SolidColorBrush(Color.Parse("#801E7FD6"));
        };
        _creditTimer.Start();
        e.Handled = true;
    }

    protected override void OnLoaded(RoutedEventArgs e)
    {
        base.OnLoaded(e);
        var target = string.IsNullOrEmpty(this.FindControl<TextBox>("UserBox")?.Text) ? "UserBox" : "PasswordBox";
        this.FindControl<TextBox>(target)?.Focus();
    }
}
