using System.Diagnostics;
using System.Runtime.CompilerServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace Quotation.Desktop.Services;

/// <summary>How a control is drawn during an animation: moved, sized, turned, see-through. The layout never changes.</summary>
public readonly record struct Pose(double X = 0, double Y = 0, double ScaleX = 1, double ScaleY = 1, double Angle = 0, double Opacity = 1)
{
    public static readonly Pose Rest = new();
    public static Pose Scaled(double scale, double opacity = 1) => new(0, 0, scale, scale, 0, opacity);
}

/// <summary>
/// The engine of the animations (Round 56), for the PC app and the phone. The rules it keeps:
/// the action itself has already happened, only the picture moves; the same animation started again takes the place of
/// the running one; values are put on top of the normal ones and taken away at the end, so a control ends exactly as it
/// is without animations; "Reduce animations" switches everything off; a window that draws no frames (minimised) goes to
/// the end by itself.
/// </summary>
public static class Motion
{
    private sealed class Run
    {
        public required Visual Target;
        public required string Key;
        public required double Seconds, Delay;
        public required Action<double> Step;
        public Action? End;
        public double Time;
        public long LastFrame;
        public bool Ended;
        public int Frames;
    }

    private static readonly List<Run> Runs = [];
    private static readonly HashSet<TopLevel> Waiting = [];
    private static DispatcherTimer? _watch;

    /// <summary>Off in the headless tests (which look at the end states), on in the apps.</summary>
    public static bool Enabled { get; set; } = true;
    /// <summary>Tests: time only moves with <see cref="Advance"/>.</summary>
    internal static bool Manual
    {
        get => _manual;
        set
        {
            _manualNow = Clock; // goes on from the present time
            _manual = value;
        }
    }
    private static bool _manual;
    private static double Clock => Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency;
    private static double _manualNow;

    /// <summary>Animations are shown ("Reduce animations" is off).</summary>
    public static bool On => Enabled && ThemeService.AnimationsOn;

    /// <summary>A running clock in seconds (for "not right after the page opened").</summary>
    public static double Now => Manual ? _manualNow : Clock;

    public static int Running => Runs.Count;
    public static bool IsRunning(Visual target, string key) => Runs.Any(r => r.Target == target && r.Key == key);

    /// <summary>
    /// Calls <paramref name="step"/> with the time (0 … <paramref name="seconds"/>) on every frame, then <paramref name="end"/>
    /// once (also when replaced, when the control leaves the screen, and straight away when animations are off).
    /// </summary>
    public static void Play(Visual target, string key, double seconds, Action<double> step, Action? end = null, double delay = 0)
    {
        Stop(target, key);
        if (!On || target.GetVisualRoot() is null || TopLevel.GetTopLevel(target) is not { } top)
        {
            end?.Invoke();
            return;
        }
        var run = new Run { Target = target, Key = key, Seconds = seconds, Delay = delay, Step = step, End = end, LastFrame = Stopwatch.GetTimestamp() };
        Runs.Add(run);
        step(0);
        if (Manual) return;
        Ask(top);
        _watch ??= new DispatcherTimer(TimeSpan.FromMilliseconds(200), DispatcherPriority.Background, (_, _) => Watch());
        _watch.Start();
    }

    /// <summary>Stops one animation at once (its end is applied).</summary>
    public static void Stop(Visual target, string key)
    {
        for (var i = Runs.Count - 1; i >= 0; i--)
            if (Runs[i].Target == target && Runs[i].Key == key) { Finish(Runs[i]); break; }
    }

    /// <summary>Everything goes to its end at once ("Reduce animations" switched on, tests).</summary>
    public static void StopAll()
    {
        foreach (var run in Runs.ToArray()) Finish(run);
    }

    private static void Finish(Run run)
    {
        if (run.Ended) return;
        run.Ended = true;
        Runs.Remove(run);
        run.End?.Invoke();
        if (Runs.Count == 0) _watch?.Stop();
    }

    private static void Ask(TopLevel top)
    {
        if (!Waiting.Add(top)) return;
        top.RequestAnimationFrame(_ =>
        {
            Waiting.Remove(top);
            if (Manual) return; // tests: only Advance moves the time
            var any = false;
            foreach (var run in Runs.ToArray())
            {
                if (run.Ended) continue;
                var root = TopLevel.GetTopLevel(run.Target);
                if (root is null || !On) { Finish(run); continue; }
                if (root != top) continue;
                // A slow frame (a page being built) does not make the picture jump.
                var now = Stopwatch.GetTimestamp();
                // Its first frames often build that page: they count as ordinary short ones, so the start is always seen.
                Move(run, Math.Min((now - run.LastFrame) / (double)Stopwatch.Frequency, run.Frames++ < 3 ? 0.017 : 0.05));
                run.LastFrame = now;
                any |= !run.Ended;
            }
            if (any) Ask(top);
        });
    }

    private static void Move(Run run, double seconds)
    {
        run.Time += seconds;
        var t = run.Time - run.Delay;
        if (t >= run.Seconds)
        {
            run.Step(run.Seconds);
            Finish(run);
        }
        else if (t > 0) run.Step(t);
    }

    /// <summary>No frames for a while (minimised, hidden, screen locked): the end state, no waiting.</summary>
    private static void Watch()
    {
        var now = Stopwatch.GetTimestamp();
        foreach (var run in Runs.ToArray())
            if ((now - run.LastFrame) / (double)Stopwatch.Frequency > 0.6) Finish(run);
    }

    /// <summary>Tests: lets the given time pass in steps of a frame.</summary>
    internal static void Advance(double seconds)
    {
        while (seconds > 1e-9)
        {
            var step = Math.Min(seconds, 1 / 60.0);
            seconds -= step;
            _manualNow += step;
            foreach (var run in Runs.ToArray())
            {
                if (run.Ended) continue;
                if (TopLevel.GetTopLevel(run.Target) is null || !On) Finish(run);
                else Move(run, step);
            }
        }
    }

    // ------------------------------------------------------------------ how a control is drawn

    private sealed class Look(Visual visual)
    {
        private readonly Dictionary<string, Pose> _poses = [];
        private readonly MatrixTransform _matrix = new();
        private readonly Matrix _base = visual.RenderTransform?.Value ?? Matrix.Identity;
        private readonly double _baseOpacity = visual.Opacity;
        private IDisposable? _transform;
        private Pushed<double>? _opacity;

        public void Set(string key, Pose pose)
        {
            _poses[key] = pose;
            Draw();
        }

        public bool Clear(string key)
        {
            if (!_poses.Remove(key)) return false;
            if (_poses.Count > 0) { Draw(); return false; }
            _transform?.Dispose();
            _opacity?.Dispose();
            return true;
        }

        public double ShiftOf(string key) => _poses.TryGetValue(key, out var pose) ? pose.Y : 0;

        private void Draw()
        {
            double x = 0, y = 0, sx = 1, sy = 1, angle = 0, opacity = 1;
            foreach (var p in _poses.Values)
            {
                x += p.X; y += p.Y; sx *= p.ScaleX; sy *= p.ScaleY; angle += p.Angle; opacity *= p.Opacity;
            }
            _matrix.Matrix = _base * Matrix.CreateScale(sx, sy) * Matrix.CreateRotation(angle * Math.PI / 180) * Matrix.CreateTranslation(x, y);
            _transform ??= visual.SetValue(Visual.RenderTransformProperty, _matrix, BindingPriority.Animation);
            if (_opacity is null && opacity >= 0.999) return;
            _opacity ??= new Pushed<double>(visual, Visual.OpacityProperty);
            _opacity.Set(Ease.Clamp(opacity) * _baseOpacity);
        }
    }

    private static readonly ConditionalWeakTable<Visual, Look> Looks = [];

    private static void SetPose(Visual visual, string key, Pose pose) => Looks.GetValue(visual, v => new Look(v)).Set(key, pose);
    private static void ClearPose(Visual visual, string key)
    {
        if (Looks.TryGetValue(visual, out var look) && look.Clear(key)) Looks.Remove(visual);
    }

    /// <summary>
    /// Draws the control in changing poses. During <paramref name="delay"/> it stays in the first pose. At the end it is
    /// drawn normally again.
    /// </summary>
    public static void Animate(Visual visual, string key, double seconds, Func<double, Pose> pose, double delay = 0, Action? end = null) =>
        Play(visual, key, seconds, t => SetPose(visual, key, pose(t)), () => { ClearPose(visual, key); end?.Invoke(); }, delay);

    /// <summary>Holds a control in a pose without time (a line in the hand); <see cref="Release"/> lets it go.</summary>
    public static void Hold(Visual visual, string key, Pose pose) { if (On) SetPose(visual, key, pose); }
    public static void Release(Visual visual, string key) => ClearPose(visual, key);

    /// <summary>How far a control is drawn from its place by one animation just now (0: it does not move).</summary>
    public static double ShiftOf(Visual visual, string key) => Looks.TryGetValue(visual, out var look) ? look.ShiftOf(key) : 0;

    /// <summary>A key that is free on this control: a second flight does not end the one still on its way.</summary>
    public static string FreeKey(Visual target, string key)
    {
        var free = key;
        for (var i = 2; IsRunning(target, free); i++) free = key + i;
        return free;
    }

    /// <summary>The control comes from a place (dx, dy away) to where it is, with a spring.</summary>
    public static void SlideFrom(Visual visual, double dx, double dy, Spring? spring = null, double delay = 0, double opacity = 1, string key = "slide")
    {
        var s = spring ?? Spring.Follow;
        Animate(visual, key, s.Settle, t =>
        {
            var left = 1 - s.At(t);
            return new Pose(dx * left, dy * left, Opacity: Ease.Mix(opacity, 1, Ease.Clamp(t / 0.14)));
        }, delay);
    }

    /// <summary>The control rises softly into its place (sign-in, list rows).</summary>
    public static void Rise(Visual visual, double distance, double seconds, double delay = 0) =>
        Animate(visual, "rise", seconds, t => new Pose(0, distance * (1 - Ease.Out(t / seconds)), Opacity: Ease.Clamp(t / (seconds * 0.8))), delay);

    /// <summary>A value drops into its place from a little above.</summary>
    public static void Drop(Visual visual, double height = 14, double delay = 0, Action? end = null) =>
        Animate(visual, "drop", 0.32, t => new Pose(0, -height * (1 - Spring.Follow.At(t)), Opacity: Ease.Clamp(t / 0.1)), delay, end);

    /// <summary>One shake from side to side (something is missing or wrong).</summary>
    public static void Shake(Visual visual, double width = 10, double seconds = 0.5) =>
        Animate(visual, "shake", seconds, t => new Pose(width * Math.Sin(t / seconds * Math.PI * 6) * (1 - t / seconds)));

    /// <summary>A little jump with a bounce (chips, stars).</summary>
    public static void Pop(Visual visual, double from = 0.7, double delay = 0) =>
        Animate(visual, "pop", Spring.Bounce.Settle, t => Pose.Scaled(from + (1 - from) * Spring.Bounce.At(t)), delay);

    /// <summary>An icon hops once.</summary>
    public static void Hop(Visual visual, double height = 9, double seconds = 0.52) =>
        Animate(visual, "hop", seconds, t =>
        {
            var v = t / seconds;
            var y = v < 0.6 ? Math.Sin(v / 0.6 * Math.PI) * height : Math.Sin((v - 0.6) / 0.4 * Math.PI) * height * 0.22;
            return new Pose(0, -y);
        });
}

/// <summary>A value put on top of a control's own value; the own value is back after <see cref="Dispose"/>.</summary>
public sealed class Pushed<T> : IObservable<T>, IDisposable
{
    private readonly IDisposable _binding;
    private IObserver<T>? _observer;
    private T? _value;
    private bool _has;

    public Pushed(AvaloniaObject target, StyledProperty<T> property) => _binding = target.Bind(property, this, BindingPriority.Animation);

    public void Set(T value)
    {
        _value = value;
        _has = true;
        _observer?.OnNext(value);
    }

    public IDisposable Subscribe(IObserver<T> observer)
    {
        _observer = observer;
        if (_has) observer.OnNext(_value!);
        return this;
    }

    private bool _gone;
    public void Dispose()
    {
        if (_gone) return;
        _gone = true;
        _observer = null;
        _binding?.Dispose();
    }
}
