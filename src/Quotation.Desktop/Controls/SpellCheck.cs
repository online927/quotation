using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Quotation.Desktop.Services;

namespace Quotation.Desktop.Controls;

/// <summary>
/// Round 44 (N12): <c>ctl:SpellCheck.IsEnabled="True"</c> on a text box underlines wrongly spelt words with a red wavy line.
/// Right-click on one: suggestions, Add to dictionary (this PC), Ignore in this quotation, Fix all mistakes in this box.
/// </summary>
public static class SpellCheck
{
    public static readonly AttachedProperty<bool> IsEnabledProperty =
        AvaloniaProperty.RegisterAttached<TextBox, bool>("IsEnabled", typeof(SpellCheck));

    public static bool GetIsEnabled(TextBox box) => box.GetValue(IsEnabledProperty);
    public static void SetIsEnabled(TextBox box, bool value) => box.SetValue(IsEnabledProperty, value);

    static SpellCheck()
    {
        IsEnabledProperty.Changed.AddClassHandler<TextBox>((box, e) =>
        {
            if (e.NewValue is true) Attach(box);
        });
    }

    private static void Attach(TextBox box)
    {
        box.TemplateApplied += (_, _) => Dispatcher.UIThread.Post(() => AddAdorner(box), DispatcherPriority.Loaded);
        if (box.IsLoaded) AddAdorner(box);
        box.AddHandler(InputElement.PointerPressedEvent, (_, e) => OnPressed(box, e), RoutingStrategies.Tunnel);
    }

    private static void AddAdorner(TextBox box)
    {
        if (box.GetVisualDescendants().OfType<TextPresenter>().FirstOrDefault() is not { } presenter) return;
        if (AdornerLayer.GetAdorner(presenter) is SquiggleAdorner) return;
        var adorner = new SquiggleAdorner(box, presenter) { IsHitTestVisible = false };
        AdornerLayer.SetAdorner(presenter, adorner);
    }

    /// <summary>A right-click on a marked word opens its menu (instead of Cut / Copy / Paste).</summary>
    private static void OnPressed(TextBox box, PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(box).Properties.IsRightButtonPressed || !GetIsEnabled(box)) return;
        if (box.GetVisualDescendants().OfType<TextPresenter>().FirstOrDefault() is not { } presenter) return;
        var hit = presenter.TextLayout.HitTestPoint(e.GetPosition(presenter));
        var index = hit.TextPosition;
        var mistake = SpellChecker.Shared.Mistakes(box.Text).FirstOrDefault(m => index >= m.Start && index <= m.Start + m.Length);
        if (mistake.Word is null) return;
        var menu = new MenuFlyout();
        var suggestions = SpellChecker.Shared.Suggest(mistake.Word);
        foreach (var s in suggestions)
        {
            var item = new MenuItem { Header = s, FontWeight = FontWeight.SemiBold };
            item.Click += (_, _) => Replace(box, mistake.Start, mistake.Length, s);
            menu.Items.Add(item);
        }
        if (suggestions.Count == 0) menu.Items.Add(new MenuItem { Header = "(no suggestions)", IsEnabled = false });
        menu.Items.Add(new Separator());
        var add = new MenuItem { Header = "Add to dictionary" };
        add.Click += (_, _) => { SpellChecker.Shared.AddToDictionary(mistake.Word); Refresh(box); };
        menu.Items.Add(add);
        var ignore = new MenuItem { Header = "Ignore in this quotation" };
        ignore.Click += (_, _) => { SpellChecker.Shared.Ignore(mistake.Word); Refresh(box); };
        menu.Items.Add(ignore);
        var all = new MenuItem { Header = "Fix all mistakes in this box" };
        all.Click += (_, _) => FixAll(box);
        menu.Items.Add(all);
        menu.ShowAt(box, showAtPointer: true);
        e.Handled = true;
    }

    private static void Replace(TextBox box, int start, int length, string with)
    {
        var text = box.Text ?? "";
        if (start + length > text.Length) return;
        box.Text = text[..start] + with + text[(start + length)..];
        box.CaretIndex = start + with.Length;
    }

    /// <summary>Every marked word becomes its first suggestion (words without one stay).</summary>
    public static void FixAll(TextBox box)
    {
        var text = box.Text ?? "";
        foreach (var m in SpellChecker.Shared.Mistakes(text).Reverse())
            if (SpellChecker.Shared.Suggest(m.Word, 1) is [var best]) text = text[..m.Start] + best + text[(m.Start + m.Length)..];
        box.Text = text;
    }

    private static void Refresh(TextBox box)
    {
        if (box.GetVisualDescendants().OfType<TextPresenter>().FirstOrDefault() is { } p && AdornerLayer.GetAdorner(p) is { } a)
            a.InvalidateVisual();
    }

    /// <summary>Draws the red wavy lines under the mistakes of the box's text.</summary>
    private sealed class SquiggleAdorner : Control
    {
        private readonly TextBox _box;
        private readonly TextPresenter _presenter;
        private static readonly Pen Red = new(new SolidColorBrush(Color.Parse("#E5484D")), 1.1);

        public SquiggleAdorner(TextBox box, TextPresenter presenter)
        {
            _box = box;
            _presenter = presenter;
            box.PropertyChanged += (_, e) =>
            {
                if (e.Property == TextBox.TextProperty || e.Property == BoundsProperty) InvalidateVisual();
            };
            presenter.LayoutUpdated += (_, _) => InvalidateVisual();
        }

        public override void Render(DrawingContext context)
        {
            if (!GetIsEnabled(_box)) return;
            var text = _box.Text;
            if (string.IsNullOrEmpty(text) || _presenter.TextLayout is not { } layout) return;
            // Only what is inside the box is drawn (the text may be scrolled).
            var clip = _box.TranslatePoint(new Point(0, 0), _presenter) is { } origin ? new Rect(origin, _box.Bounds.Size) : new Rect(Bounds.Size);
            using var _ = context.PushClip(clip);
            foreach (var (start, length, _) in SpellChecker.Shared.Mistakes(text))
            {
                foreach (var r in layout.HitTestTextRange(start, length))
                {
                    var y = r.Bottom - 1;
                    var geometry = new StreamGeometry();
                    using (var g = geometry.Open())
                    {
                        g.BeginFigure(new Point(r.Left, y), false);
                        var up = true;
                        for (var x = r.Left + 2; x <= r.Right; x += 2)
                        {
                            g.LineTo(new Point(x, up ? y - 1.5 : y));
                            up = !up;
                        }
                        g.EndFigure(false);
                    }
                    context.DrawGeometry(null, Red, geometry);
                }
            }
        }
    }
}
