using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace Quotation.Desktop.Services;

/// <summary>How a sign-in ended (the sign-in screens of the PC and the phone tell their animations).</summary>
public enum SignInResult { Ok, WrongPassword, Other }

/// <summary>LA-1, LA-3 … LA-6: the sign-in screen's animations, one code for the PC app and the phone.</summary>
public sealed class SignInMotion
{
    private readonly TextBox _user, _password;
    private readonly Button _button;
    private readonly Panel _form;
    private readonly Control? _sketch;

    public SignInMotion(Panel form, TextBox user, TextBox password, Button button, Control? sketch)
    {
        (_form, _user, _password, _button, _sketch) = (form, user, password, button, sketch);
        Marks.Watch(button);
        user.GotFocus += (_, _) => Focused(password, user);
        password.GotFocus += (_, _) => Focused(user, password);
        user.LostFocus += (_, _) => _left = (user, Motion.Now);
        password.LostFocus += (_, _) => _left = (password, Motion.Now);
    }

    private (TextBox Box, double At)? _left;

    /// <summary>LA-3: the white box glides from one box to the other; the texts stay on top of it.</summary>
    private void Focused(TextBox from, TextBox to)
    {
        if (!Motion.On || _left is not { } left || left.Box != from || Motion.Now - left.At > 0.25) return;
        Dispatcher.UIThread.Post(() =>
        {
            if (to.IsFocused && EdgeOf(from) is { } a && EdgeOf(to) is { } b) PillSlide.Glide(_form, a, b, resting: true);
        }, DispatcherPriority.Normal);
    }

    private static Border? EdgeOf(TextBox box) => box.GetVisualDescendants().OfType<Border>().FirstOrDefault(b => b.Name == "PART_BorderElement");

    /// <summary>LA-1: greeting, line, boxes and button rise one after another; the sketch swings in and settles.</summary>
    public void Open()
    {
        if (_button.IsEffectivelyEnabled) KeepColours();
        if (!Motion.On) return;
        var i = 0;
        foreach (var part in _form.Children.Where(c => c.IsVisible)) Motion.Rise(part, 18, 0.3, 0.05 + 0.055 * i++);
        if (_sketch is null) return;
        var swing = new Spring(13, 0.5);
        Motion.Animate(_sketch, "swing", 1.0, t => new Pose(0, -70 * (1 - Spring.Panel.At(t)), Angle: -13 * (1 - swing.At(t)), Opacity: Ease.Clamp(t / 0.16)), 0.08);
    }

    /// <summary>LA-5: the server is being asked: light from the click, then a small turning circle.</summary>
    public void Asking()
    {
        if (!Motion.On) return;
        Marks.Light(_button);
        Marks.Turn(_button);
        // the button keeps its colour while it waits (it takes no second click)
        if (_background is null || _button.Presenter is not { } face || _held.Count > 0) return;
        _held.Add(face.SetValue(Border.BackgroundProperty, _background, Avalonia.Data.BindingPriority.Animation)!);
        _held.Add(face.SetValue(Avalonia.Controls.Presenters.ContentPresenter.ForegroundProperty, _foreground, Avalonia.Data.BindingPriority.Animation)!);
    }

    private IBrush? _background, _foreground;
    private readonly List<IDisposable> _held = [];

    private void KeepColours()
    {
        _background = _button.Presenter?.Background;
        _foreground = _button.Presenter?.Foreground;
    }

    private void LetGo()
    {
        foreach (var h in _held) h.Dispose();
        _held.Clear();
    }

    /// <summary>The answer has come. For Ok the task ends when the tick has been seen (less than half a second).</summary>
    public async Task AnsweredAsync(SignInResult result)
    {
        Marks.StopTurning(_button);
        if (!Motion.On || result != SignInResult.Ok || _button.GetVisualRoot() is null) { LetGo(); return; }
        Marks.Tick(_button, size: 20, hold: 0.6);
        await Task.Delay(TimeSpan.FromSeconds(0.34));
        Leave();
        LetGo();
    }

    /// <summary>LA-4: a message has appeared under the boxes: it slides in, the button moves down smoothly; a wrong password
    /// also shakes its box with a red edge.</summary>
    public void Message(Flip before, Control message, SignInResult result, IBrush red)
    {
        if (!Motion.On) return;
        before.Play(Spring.Closing);
        Motion.Animate(message, "message", 0.24, t => new Pose(0, -8 * (1 - Ease.Out(t / 0.24)), Opacity: Ease.Clamp((t - 0.06) / 0.18)));
        if (result != SignInResult.WrongPassword) return;
        Motion.Animate(_password, "shake", 0.55, t => new Pose(10 * Math.Sin(t * 34) * Math.Exp(-t * 6.5)));
        Marks.RedEdge(_password, red, 1.3);
    }

    public Flip Places() => Flip.Remember(_form, _form.Children);

    // ------------------------------------------------------------------ LA-6: signed in, the app opens

    private static (RenderTargetBitmap Picture, Rect Place, double Angle, double At)? _leaving;

    /// <summary>A picture of the sketch goes with the app's first moment.</summary>
    private void Leave()
    {
        _leaving?.Picture.Dispose();
        _leaving = null;
        if (_sketch is null || TopLevel.GetTopLevel(_sketch) is not { } top || Ghost.RectOn(_sketch, top) is not { } place) return;
        // the picture is taken upright and turned while it is drawn
        if (Ghost.Picture(_sketch) is { } picture) _leaving = (picture, place, -4, Motion.Now);
    }

    /// <summary>The app's first page is there: the menu slides in, the page rises, the sketch grows and melts into it.</summary>
    public static void AppOpens(Control app, Control? menu, Control? top, Control? page, Control? bottom = null)
    {
        if (_leaving is { } old && Motion.Now - old.At > 3) { old.Picture.Dispose(); _leaving = null; }
        if (!Motion.On) return;
        if (menu is not null) Motion.SlideFrom(menu, -Math.Max(menu.Bounds.Width, 60), 0, new Spring(15, 1), key: "enter");
        if (top is not null) Motion.SlideFrom(top, 0, -Math.Max(top.Bounds.Height, 40), new Spring(17, 1), key: "enter");
        if (bottom is not null) Motion.SlideFrom(bottom, 0, Math.Max(bottom.Bounds.Height, 60), new Spring(15, 1), key: "enter");
        if (page is not null) Motion.Animate(page, "enter", 0.42, t => new Pose(0, 26 * (1 - Ease.Out(t / 0.42)), Opacity: Ease.Clamp((t - 0.04) / 0.26)));
        if (_leaving is not { } leaving) return;
        _leaving = null;
        Ghost.Play(app, "melt", 0.42, (d, _, t) =>
        {
            var e = Ease.Out(t / 0.42);
            var grow = 1 + 1.7 * Ease.Clamp(t / 0.4) * Ease.Clamp(t / 0.4) * (3 - 2 * Ease.Clamp(t / 0.4));
            var c = leaving.Place.Center + new Point(-200 * e, 30 * e);
            var m = Matrix.CreateScale(grow, grow) * Matrix.CreateRotation(leaving.Angle * (1 - e) * Math.PI / 180) * Matrix.CreateTranslation(c.X, c.Y);
            using (d.PushOpacity(1 - Ease.Clamp((t - 0.08) / 0.26)))
            using (d.PushTransform(m))
                d.DrawImage(leaving.Picture, new Rect(-leaving.Place.Width / 2, -leaving.Place.Height / 2, leaving.Place.Width, leaving.Place.Height));
        }, end: leaving.Picture.Dispose);
    }
}
