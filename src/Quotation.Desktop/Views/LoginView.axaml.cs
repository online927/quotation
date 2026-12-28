using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;
using Quotation.Desktop.Services;
using Quotation.Desktop.ViewModels;

namespace Quotation.Desktop.Views;

public partial class LoginView : UserControl
{
    private readonly SignInMotion _motion;
    private LoginViewModel? _vm;
    private Flip? _places;

    public LoginView()
    {
        InitializeComponent();
        _motion = new SignInMotion(LoginForm, UserBox, PasswordBox, SignInButton, Sketch);
        // LK-1: Enter in Username goes to Password (an empty Username: stay); Enter in Password signs in. "test" has no
        // password: Enter opens the preview.
        UserBox.AddHandler(KeyDownEvent, (_, e) =>
        {
            if (e.Key != Key.Enter || e.KeyModifiers != KeyModifiers.None || DataContext is not LoginViewModel vm || vm.IsPreview) return;
            e.Handled = true;
            if (string.IsNullOrWhiteSpace(vm.Username)) return;
            PasswordBox.Focus(NavigationMethod.Tab);
            PasswordBox.SelectAll();
        }, RoutingStrategies.Tunnel);
    }

    // ------------------------------------------------------------------ LA-1, LA-3 … LA-5 (Round 56)

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_vm is not null)
        {
            _vm.PropertyChanging -= OnChanging;
            _vm.PropertyChanged -= OnChanged;
            _vm.Answered = null;
        }
        _vm = DataContext as LoginViewModel;
        if (_vm is null) return;
        _vm.PropertyChanging += OnChanging;
        _vm.PropertyChanged += OnChanged;
        _vm.Answered = _motion.AnsweredAsync;
    }

    private void OnChanging(object? sender, System.ComponentModel.PropertyChangingEventArgs e)
    {
        if (e.PropertyName == nameof(LoginViewModel.ErrorMessage)) _places ??= _motion.Places();
    }

    private void OnChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (_vm is null) return;
        if (e.PropertyName == nameof(LoginViewModel.IsBusy) && _vm.IsBusy) _motion.Asking();
        if (e.PropertyName != nameof(LoginViewModel.ErrorMessage) || _places is not { } places) return;
        Dispatcher.UIThread.Post(() =>
        {
            if (_places != places) return;
            _places = null;
            if (_vm?.ErrorMessage is { Length: > 0 }) _motion.Message(places, LoginMessage, _vm.LastResult, Red);
            else places.Play(Spring.Closing);
        }, DispatcherPriority.Normal);
    }

    private IBrush Red => this.TryFindResource("BadBrush", ActualThemeVariant, out var r) && r is IBrush b ? b : Brushes.Red;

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
        _motion.Open();
        var target = string.IsNullOrEmpty(this.FindControl<TextBox>("UserBox")?.Text) ? "UserBox" : "PasswordBox";
        this.FindControl<TextBox>(target)?.Focus();
    }
}
