using System.ComponentModel;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;
using Quotation.Desktop.Services;
using Quotation.Mobile.ViewModels;

namespace Quotation.Mobile.Views;

public partial class LoginView : UserControl
{
    // MP-1 (Round 56): the PC's sign-in animations (LA-1, LA-3 … LA-6), the same code
    private readonly SignInMotion _motion;
    private LoginViewModel? _vm;
    private Flip? _places;

    public LoginView()
    {
        InitializeComponent();
        _motion = new SignInMotion(LoginForm, UserBox, PasswordBox, SignInButton, null);
        // As LK-1: Next on the keyboard goes to Password (an empty Username: stay), Go signs in.
        UserBox.AddHandler(KeyDownEvent, (_, e) =>
        {
            if (e.Key != Key.Enter) return;
            e.Handled = true;
            if (string.IsNullOrWhiteSpace(UserBox.Text)) return;
            PasswordBox.Focus(NavigationMethod.Tab);
            PasswordBox.SelectAll();
        }, RoutingStrategies.Tunnel);
        PasswordBox.AddHandler(KeyDownEvent, (_, e) =>
        {
            if (e.Key != Key.Enter) return;
            e.Handled = true;
            _vm?.LoginCommand.Execute(null);
        }, RoutingStrategies.Tunnel);
    }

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

    private void OnChanging(object? sender, PropertyChangingEventArgs e)
    {
        if (e.PropertyName == nameof(LoginViewModel.ErrorMessage)) _places ??= _motion.Places();
    }

    private void OnChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (_vm is null) return;
        if (e.PropertyName == nameof(LoginViewModel.IsBusy) && _vm is { IsBusy: true, IsAsking: true }) _motion.Asking();
        if (e.PropertyName != nameof(LoginViewModel.ErrorMessage) || _places is not { } places) return;
        Dispatcher.UIThread.Post(() =>
        {
            if (_places != places) return;
            _places = null;
            var red = this.TryFindResource("BadBrush", ActualThemeVariant, out var r) && r is IBrush b ? b : Brushes.Red;
            if (_vm?.ErrorMessage is { Length: > 0 }) _motion.Message(places, LoginError, _vm.LastResult, red);
            else places.Play(Spring.Closing);
        }, DispatcherPriority.Normal);
    }

    protected override void OnLoaded(RoutedEventArgs e)
    {
        base.OnLoaded(e);
        _motion.Open();
    }
}
