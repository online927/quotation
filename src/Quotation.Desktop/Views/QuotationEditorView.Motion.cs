using System.ComponentModel;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Quotation.Desktop.Controls;
using Quotation.Desktop.Services;
using Quotation.Desktop.ViewModels;

namespace Quotation.Desktop.Views;

/// <summary>
/// The quotation page's animations (Round 56: AN-3 … AN-7, QA-1, QA-3 … QA-8, XA-1). The page has already changed when they
/// play; what is typed or clicked meanwhile works as always.
/// </summary>
public partial class QuotationEditorView
{
    private QuotationEditorViewModel? _shown;
    private double _shownAt = double.NegativeInfinity;

    private void WireMotion()
    {
        Marks.Watch(SaveAsPdfButton);
        SoftOpen.Watch(DetailsPopup);
        AttachedToVisualTree += (_, _) => _shownAt = Motion.Now;
        DataContextChanged += (_, _) =>
        {
            if (_shown is { } old)
            {
                old.Moment -= OnMoment;
                old.PropertyChanging -= OnPageChanging;
                old.PropertyChanged -= OnPageChanged;
            }
            _shown = Vm;
            if (_shown is not { } vm) return;
            _shownAt = Motion.Now;
            vm.Moment += OnMoment;
            vm.PropertyChanging += OnPageChanging;
            vm.PropertyChanged += OnPageChanged;
        };
    }

    /// <summary>The page is on the screen and not just being opened.</summary>
    private bool Lively => Motion.On && this.GetVisualRoot() is not null && Motion.Now - _shownAt > PillSlide.Quiet;

    private void OnMoment(string moment)
    {
        if (moment == Moments.Missing) { ShowMissingBox(); return; } // also without animations
        if (!Lively) return;
        switch (moment)
        {
            case Moments.LinesChanging or Moments.ValuesChanging: Remember(); break;
            case Moments.LinesChanged: Soon(() => LinesMoved(flyIn: false)); break;
            case Moments.LineAdded: Soon(() => LinesMoved(flyIn: true)); break;
            case Moments.ValuesRunDown: Soon(() => ValuesChanged(-1)); break;
            case Moments.ValuesDrop: Soon(() => ValuesChanged(1)); break;
            case Moments.SealOn: Marks.Stamp(SealButton, true); break;
            case Moments.SealOff: Marks.Stamp(SealButton, false); break;
            case Moments.Copying: Marks.Hop(CopyPdfButton); break;
            case Moments.Copied: Marks.Worked(CopyPdfButton); break;
            case Moments.Downloading: Marks.Hop(DownloadPdfButton); break;
            case Moments.Downloaded: if (_savedAt < Motion.Now - 1.5) Marks.Worked(DownloadPdfButton); break;
            case Moments.SaveStarted: SaveStarted(); break;
            case Moments.Saved: Saved(); break;
        }
    }

    /// <summary>After the page's bindings have settled, still before the next frame.</summary>
    private static void Soon(Action action) => Dispatcher.UIThread.Post(action, DispatcherPriority.Normal);

    // ------------------------------------------------------------------ where the lines are

    private sealed record Seen(double Y, double Height, RenderTargetBitmap? Picture, Dictionary<string, string> Texts);

    private readonly Dictionary<QuotationLineViewModel, Seen> _lines = [];
    private double _entryY, _footerY;
    private string _total = "";
    private Rect? _productBox;
    private bool _remembered;

    private Border? RowOf(QuotationLineViewModel line)
    {
        if (Vm is not { } vm) return null;
        var i = vm.Lines.IndexOf(line);
        return i < 0 ? null : RowAt(i);
    }

    private Border? RowAt(int i) => LinesList.ContainerFromIndex(i)?.GetVisualDescendants().OfType<Border>().FirstOrDefault(b => b.Classes.Contains("row"));

    /// <summary>The part of the page that can be seen, on <see cref="DocumentContent"/>.</summary>
    private (double Top, double Bottom) Window()
    {
        var top = PageScroller.Offset.Y;
        return (top - 40, top + PageScroller.Viewport.Height + 40);
    }

    private static readonly string[] Cells = ["QtyCell", "RateCell", "DiscCell", "AmountCell", "DescCell", "DueOnChip"];

    private static string TextOf(Control? cell) => cell switch
    {
        TextBlock t => t.IsVisible ? t.Text ?? "" : "",
        Border { IsVisible: true, Child: TextBlock t } => t.Text ?? "",
        _ => "",
    };

    private static Control? Cell(Visual row, string name) => row.GetVisualDescendants().OfType<Control>().FirstOrDefault(c => c.Name == name);

    /// <summary>Remembers places, texts and (for a line that may go) pictures of the lines on the screen.</summary>
    private void Remember()
    {
        if (Vm is not { } vm) return;
        Forget();
        // a change right after another one: the lines go on from where they are drawn, not from their resting place (NV-3)
        var (top, bottom) = Window();
        for (var i = 0; i < vm.Lines.Count; i++)
        {
            if (RowAt(i) is not { } row || Ghost.RectOn(row, DocumentContent) is not { } place) continue;
            var visible = place.Bottom > top && place.Y < bottom;
            _lines[vm.Lines[i]] = new Seen(place.Y + Shift(LinesList.ContainerFromIndex(i)), place.Height, visible && vm.LeavingLine == vm.Lines[i] ? Ghost.Picture(row) : null,
                visible ? Cells.ToDictionary(n => n, n => TextOf(Cell(row, n))) : []);
        }
        _entryY = DrawnY(LineEntry);
        _footerY = DrawnY(PageFooter);
        _productBox = Ghost.RectOn(ProductBox, DocumentContent);
        _total = GrandTotal.Text ?? "";
        _remembered = true;
    }

    private void Forget()
    {
        foreach (var seen in _lines.Values) seen.Picture?.Dispose();
        _lines.Clear();
        _remembered = false;
    }

    private static double Shift(Control? control) => control is null ? 0 : Motion.ShiftOf(control, "flip");

    /// <summary>Where a part of the page is drawn now, also in the middle of a movement.</summary>
    private double DrawnY(Control control) => Ghost.RectOn(control, DocumentContent) is { } r ? r.Y + Shift(control) : double.NaN;

    private static void GlideFrom(Control? control, double was, double now)
    {
        if (control is null || double.IsNaN(was)) return;
        if (Math.Abs(was - now) < 0.5) { Motion.Stop(control, "flip"); return; }
        Motion.SlideFrom(control, 0, was - now, Spring.Follow, key: "flip");
    }

    // ------------------------------------------------------------------ AN-6, QA-1, QA-8: lines come, go and move

    private void LinesMoved(bool flyIn)
    {
        if (!_remembered || Vm is not { } vm || !Lively) return;
        LinesList.UpdateLayout();
        DocumentContent.UpdateLayout();
        var (top, bottom) = Window();
        var fresh = new List<(Border Row, Rect Place)>();
        for (var i = 0; i < vm.Lines.Count; i++)
        {
            var line = vm.Lines[i];
            if (RowAt(i) is not { } row || Ghost.RectOn(row, DocumentContent) is not { } place) continue;
            if (place.Bottom < top || place.Y > bottom) continue;
            if (!_lines.TryGetValue(line, out var was)) fresh.Add((row, place));
            else if (line != _dragLine) GlideFrom(LinesList.ContainerFromIndex(i), was.Y, place.Y);
        }
        foreach (var (line, was) in _lines)
        {
            if (vm.Lines.Contains(line) || was.Picture is not { } picture) continue;
            // The removed line folds away in its place; the others close up over it.
            var width = LinesList.Bounds.Width;
            var x = Ghost.RectOn(LinesList, DocumentContent)?.X ?? 0;
            _lines[line] = was with { Picture = null };
            Ghost.Play(DocumentContent, Motion.FreeKey(DocumentContent, "fold"), 0.3, (d, _, t) =>
            {
                var left = 1 - Ease.Out(t / 0.3);
                using (d.PushOpacity(Ease.Clamp(left * 1.4)))
                    d.DrawImage(picture, new Rect(x, was.Y, width, Math.Max(0.5, was.Height * left)));
            }, end: picture.Dispose);
        }
        GlideFrom(LineEntry, _entryY, Ghost.RectOn(LineEntry, DocumentContent)?.Y ?? _entryY);
        GlideFrom(PageFooter, _footerY, Ghost.RectOn(PageFooter, DocumentContent)?.Y ?? _footerY);
        if (flyIn && fresh.Count == 1 && _productBox is { } box) FlyIn(fresh[0].Row, fresh[0].Place, box);
        else
        {
            var step = fresh.Count > 1 ? Math.Min(0.11, 0.4 / (fresh.Count - 1)) : 0;
            var spring = new Spring(17, 0.75);
            for (var i = 0; i < fresh.Count; i++)
                Motion.Animate(fresh[i].Row, "arrive", 0.5, t => new Pose(0, -30 * (1 - spring.At(t)), Opacity: Ease.Clamp(t / 0.14)), 0.08 + i * step);
        }
        Forget();
    }

    /// <summary>QA-1: the item grows out of the Product box and goes up to its row, lifted with a shadow.</summary>
    private void FlyIn(Border row, Rect place, Rect from)
    {
        if (Ghost.Picture(row) is not { } picture) return;
        var page = this.TryFindResource("CardBrush", ActualThemeVariant, out var c) ? c as IBrush : null;
        var spring = new Spring(12, 0.85);
        var square = ThemeService.Shown == Quotation.Contracts.AppTheme.Tally;
        Motion.Animate(row, "arrive", 0.46, _ => new Pose(Opacity: 0));
        Ghost.Play(DocumentContent, Motion.FreeKey(DocumentContent, "fly"), 0.46, (d, _, t) =>
        {
            var e = spring.At(t);
            var lift = Math.Sin(Math.PI * Ease.Clamp(t / 0.42));
            var r = new Rect(Ease.Mix(from.X, place.X, e), Ease.Mix(from.Y, place.Y, e) - 10 * lift,
                Math.Max(1, Ease.Mix(from.Width, place.Width, e)), Math.Max(1, Ease.Mix(from.Height, place.Height, e)));
            var shape = new RoundedRect(r, square ? 0 : 12 * (1 - Ease.Clamp(t / 0.46)));
            d.DrawRectangle(page, null, shape, new BoxShadows(new BoxShadow { OffsetY = 12, Blur = 30, Color = Color.FromArgb((byte)(80 * lift), 20, 50, 110) }));
            using (d.PushClip(shape)) d.DrawImage(picture, new Rect(r.X, r.Y + (r.Height - place.Height) / 2, place.Width, place.Height));
        }, end: picture.Dispose);
    }

    // ------------------------------------------------------------------ AN-6: a line in the hand

    private double _grabbedAt;

    private void LiftLine(double y)
    {
        if (!Motion.On || _dragLine is null || RowOf(_dragLine) is not { } row || Ghost.RectOn(row, LinesList) is not { } place) return;
        _grabbedAt = y - place.Y;
        CarryLine(y);
    }

    private IDisposable? _carriedZ, _carriedShadow;
    private Control? _carried;

    /// <summary>The dragged line follows the pointer over the others, which glide to make room.</summary>
    private void CarryLine(double y)
    {
        if (!Motion.On || _dragLine is null || RowOf(_dragLine) is not { } row || Ghost.RectOn(row, LinesList) is not { } place) return;
        if (LinesList.ContainerFromIndex(Vm!.Lines.IndexOf(_dragLine)) is not { } container) return;
        if (_carried != container)
        {
            LetGo();
            _carried = container;
            _carriedZ = container.SetValue(ZIndexProperty, 5, BindingPriority.Animation);
            _carriedShadow = row.SetValue(Border.BoxShadowProperty, BoxShadows.Parse("0 10 26 0 #50143C6E"), BindingPriority.Animation);
        }
        var off = Math.Clamp(y - _grabbedAt - place.Y, -place.Y - 8, Math.Max(0, LinesList.Bounds.Height - place.Bottom) + 8);
        Motion.Hold(container, "carry", new Pose(0, off, 1.008, 1.008));
        _carriedOff = off;
    }

    private double _carriedOff;

    private void LetGo()
    {
        _carriedZ?.Dispose();
        _carriedShadow?.Dispose();
        _carriedZ = _carriedShadow = null;
        if (_carried is not null) Motion.Release(_carried, "carry");
        _carried = null;
    }

    private void PutLineDown(QuotationLineViewModel line)
    {
        if (_carried is not { } container) return;
        var off = _carriedOff;
        LetGo();
        Motion.SlideFrom(container, 0, off, Spring.Closing, key: "carry");
    }

    // ------------------------------------------------------------------ QA-3, XA-1: many values at once

    /// <summary>The new values run down the list; -1: up from below (gear), 1: they drop in from above (Excel column).</summary>
    private void ValuesChanged(int way)
    {
        if (!_remembered || Vm is not { } vm || !Lively) return;
        DocumentContent.UpdateLayout();
        var (top, bottom) = Window();
        var rows = new List<(Border Row, Dictionary<string, string> Old)>();
        for (var i = 0; i < vm.Lines.Count; i++)
        {
            if (RowAt(i) is not { } row || !_lines.TryGetValue(vm.Lines[i], out var was) || Ghost.RectOn(row, DocumentContent) is not { } place) continue;
            GlideFrom(LinesList.ContainerFromIndex(i), was.Y, place.Y);
            if (was.Texts.Count == 0 || place.Bottom < top || place.Y > bottom || vm.Lines[i].IsInline) continue;
            if (Cells.Any(n => TextOf(Cell(row, n)) != was.Texts[n])) rows.Add((row, was.Texts));
        }
        GlideFrom(LineEntry, _entryY, Ghost.RectOn(LineEntry, DocumentContent)?.Y ?? _entryY);
        GlideFrom(PageFooter, _footerY, Ghost.RectOn(PageFooter, DocumentContent)?.Y ?? _footerY);
        var step = rows.Count > 1 ? Math.Min(way < 0 ? 0.1 : 0.08, 0.6 / (rows.Count - 1)) : 0;
        for (var i = 0; i < rows.Count; i++)
            foreach (var name in Cells)
                if (Cell(rows[i].Row, name) is { } cell && rows[i].Old[name] != TextOf(cell))
                    ChangeCell(rows[i].Row, cell, name, rows[i].Old[name], way, 0.04 + i * step + (name == "AmountCell" ? 0.03 : 0));
        if (rows.Count > 0 && _total.Length > 0 && _total != GrandTotal.Text && GrandTotal.IsEffectivelyVisible)
            GrandTotal.RollFrom(_total, 0.04 + rows.Count * step);
        Forget();
    }

    private static void ChangeCell(Border row, Control cell, string name, string old, int way, double delay)
    {
        const double seconds = 0.26;
        var now = Ghost.RectOn(cell, row);
        var height = Math.Max(12, Math.Min(cell.Bounds.Height, 22));
        if (now is not null)
            Motion.Animate(cell, "value", seconds, t =>
            {
                var e = Ease.Out(t / seconds);
                return new Pose(0, -way * height * 0.8 * (1 - e), Opacity: t <= 0 ? 0 : e);
            }, delay);
        if (old.Length == 0) return;
        // The old text stays until its turn, then makes room.
        var source = cell as TextBlock ?? (cell as Border)?.Child as TextBlock;
        if (source is null) return;
        var text = new FormattedText(old, CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
            new Typeface(source.FontFamily, source.FontStyle, source.FontWeight), source.FontSize, source.Foreground ?? Brushes.Gray);
        var parent = cell.GetVisualParent() as Visual;
        var cellRight = now?.Right ?? 0;
        var place = now ?? (parent is null ? null : Ghost.RectOn(parent, row));
        if (place is not { } p) return;
        if (name == "DescCell") text.MaxTextWidth = Math.Max(40, p.Width);
        var x = name is "DescCell" or "DueOnChip" ? p.X : cellRight - text.Width;
        if (now is null && name is not ("DescCell" or "DueOnChip")) x = p.Right - text.Width;
        Ghost.Play(row, "old-" + name, seconds, (d, _, t) =>
        {
            var e = Ease.Out(t / seconds);
            using (d.PushOpacity(1 - e)) d.DrawText(text, new Point(x, p.Y + way * height * 0.8 * e));
        }, delay: delay);
    }

    // ------------------------------------------------------------------ QA-6, QA-7: folding, and the line being edited

    private Rect? _customerBox, _editingRow;
    private Border? _editing;
    private bool _folding;
    private RenderTargetBitmap? _cards;
    private Rect _cardsAt;

    private void OnPageChanging(object? sender, PropertyChangingEventArgs e)
    {
        if (!Lively || Vm is not { } vm) return;
        if (e.PropertyName == nameof(QuotationEditorViewModel.HeaderCollapsed))
        {
            _folding = true;
            _cards?.Dispose();
            _cards = vm.HeaderCollapsed ? null : Ghost.Picture(HeaderCards);
            _cardsAt = Ghost.RectOn(HeaderCards, DocumentContent) ?? default;
            _customerBox = Ghost.RectOn(CustomerBox, DocumentContent);
            _itemsY = DrawnY(ItemsCard);
            _footerY = DrawnY(PageFooter);
        }
        if (e.PropertyName == nameof(QuotationEditorViewModel.EditingLine))
        {
            _editing = vm.EditingLine is { } line ? RowOf(line) : null;
            _editingRow = _editing is null ? null : Ghost.RectOn(_editing, LinesList);
            if (vm.InListEditing && !_remembered) Remember(); // the rows change their height
        }
    }

    private double _itemsY;

    private void OnPageChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (Vm is not { } vm) return;
        if (e.PropertyName == nameof(QuotationEditorViewModel.HeaderCollapsed) && _folding)
        {
            _folding = false;
            Soon(HeaderFolded);
        }
        if (e.PropertyName == nameof(QuotationEditorViewModel.EditingLine) && Lively)
        {
            var (from, place) = (_editing, _editingRow);
            if (from is not null) _lastEditing = (from, place, Motion.Now);
            // The gear goes from line to line: "nothing is edited" is only a moment in between.
            if (vm.EditingLine is not null)
                Soon(() =>
                {
                    if (vm.InListEditing) LinesMoved(flyIn: false);
                    if (_lastEditing is not { } last || Motion.Now - last.At > 0.3 || vm.EditingLine is not { } line || RowOf(line) is not { } to || to == last.Row) return;
                    _lastEditing = null;
                    PillSlide.Glide(LinesList, last.Row, to, startAt: last.Place);
                });
            else if (vm.InListEditing) Soon(() => LinesMoved(flyIn: false));
        }
    }

    private (Border Row, Rect? Place, double At)? _lastEditing;

    /// <summary>QA-6: the name goes up into the one-line view and the items come up under it (and back).</summary>
    private void HeaderFolded()
    {
        var cards = _cards;
        _cards = null;
        if (!Lively || Vm is not { } vm) { cards?.Dispose(); return; }
        DocumentContent.UpdateLayout();
        const double seconds = 0.36;
        void Come(Control c, double was)
        {
            if (double.IsNaN(was) || Ghost.RectOn(c, DocumentContent) is not { } now) return;
            if (Math.Abs(now.Y - was) < 1) { Motion.Stop(c, "flip"); return; }
            var from = was - now.Y;
            Motion.Animate(c, "flip", seconds, t =>
            {
                var v = Ease.Clamp(t / seconds);
                return new Pose(0, from * (1 - v * v * (3 - 2 * v)));
            });
        }
        Come(ItemsCard, _itemsY);
        Come(PageFooter, _footerY);
        if (cards is not null && vm.HeaderCollapsed && Ghost.RectOn(ItemsCard, DocumentContent) is { } items)
        {
            // the cards fade while the items come up over them
            var (at, was) = (_cardsAt, _itemsY);
            Ghost.Play(DocumentContent, "cards", 0.2, (d, size, t) =>
            {
                var v = Ease.Clamp(t / seconds);
                var p = v * v * (3 - 2 * v);
                using (d.PushClip(new Rect(0, 0, size.Width, Math.Max(0, Ease.Mix(was, items.Y, p)))))
                using (d.PushOpacity(1 - Ease.Clamp(t / 0.2)))
                    d.DrawImage(cards, at.Translate(new Vector(0, -40 * p)));
            }, end: cards.Dispose);
        }
        else cards?.Dispose();
        if (!vm.HeaderCollapsed || _customerBox is not { } box || Ghost.RectOn(FoldedCustomerName, DocumentContent) is not { } place) return;
        var name = new FormattedText(vm.BuyerName, CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
            new Typeface(FoldedCustomerName.FontFamily, FontStyle.Normal, FontWeight.Bold), FoldedCustomerName.FontSize, FoldedCustomerName.Foreground)
        { MaxTextWidth = Math.Max(60, place.Width), MaxLineCount = 2 };
        var white = this.TryFindResource("PopupBrush", ActualThemeVariant, out var b) ? b as IBrush : null;
        var corner = ThemeService.Shown == Quotation.Contracts.AppTheme.Tally ? 0 : 12;
        var spring = new Spring(15, 0.85);
        Motion.Animate(FoldedCustomerName, "arrive", seconds, t => new Pose(Opacity: Ease.Clamp((t - 0.28) / 0.08)));
        Ghost.Play(DocumentContent, "name", seconds, (d, _, t) =>
        {
            var p = spring.At(t);
            var (x, y) = (Ease.Mix(box.X + 12, place.X, p), Ease.Mix(box.Y + 5, place.Y, p));
            using (d.PushOpacity(1 - Ease.Clamp(t / 0.3)))
                d.DrawRectangle(white, null, new RoundedRect(new Rect(x - 12, y - 4, Ease.Mix(box.Width, name.Width + 24, p), name.Height + 8), corner),
                    BoxShadows.Parse("0 6 18 0 #2A1B3C7A"));
            using (d.PushOpacity(1 - Ease.Clamp((t - 0.28) / 0.08))) d.DrawText(name, new Point(x, y));
        });
    }

    // ------------------------------------------------------------------ AN-3, QA-5: saved, and the final number

    private Rect? _saveAt;
    private IBrush? _green;
    private bool _wasProvisional, _wasFinal;
    private RenderTargetBitmap? _provisional;
    private Rect _provisionalAt;
    private double _savedAt = double.NegativeInfinity;

    private void SaveStarted()
    {
        if (Vm is not { } vm) return;
        _saveAt = SaveAsPdfButton.IsEffectivelyVisible ? Ghost.RectOn(SaveAsPdfButton, LeftPill) : null;
        _wasProvisional = vm.ShowProvisionalTag;
        _wasFinal = vm.IsFinal;
        _provisional?.Dispose();
        _provisional = _wasProvisional ? Ghost.Picture(ProvisionalTag) : null;
        if (_provisional is not null) _provisionalAt = Ghost.RectOn(ProvisionalTag, NumberTicket) ?? default;
        // as it is now: while it is being saved the button is grey
        if (SaveAsPdfButton.IsEffectivelyEnabled) _green = SaveAsPdfButton.Presenter?.Background ?? SaveAsPdfButton.Background;
        if (_saveAt is not null) Marks.Light(SaveAsPdfButton);
    }

    /// <summary>Really saved: the green button shows a white tick, then the bar is as always; the number drops into its box.</summary>
    private void Saved()
    {
        _savedAt = Motion.Now;
        Soon(() =>
        {
            if (Vm is not { } vm) return;
            UpdateLayout();
            if (_saveAt is { } at)
            {
                if (SaveAsPdfButton.IsEffectivelyVisible) Marks.Tick(SaveAsPdfButton, size: 20, hold: 0.4);
                else if (LeftPill.IsEffectivelyVisible)
                {
                    // The approved icons are already there; the green button is drawn over them until the tick has been seen.
                    var green = _green ?? Brushes.Green;
                    var corner = SaveAsPdfButton.CornerRadius;
                    Ghost.Play(LeftPill, "saved", 0.85, (d, _, t) =>
                    {
                        using (d.PushOpacity(1 - Ease.Clamp((t - 0.65) / 0.2)))
                        {
                            d.DrawRectangle(green, null, new RoundedRect(at, corner));
                            Marks.DrawTick(d, at.Center, 20, Ease.Out((t - 0.05) / 0.26), Brushes.White);
                        }
                    });
                }
            }
            if (_wasProvisional && vm.Number is not null)
            {
                var brush = HeadingText.Foreground ?? Brushes.SteelBlue;
                var drop = new Spring(20, 0.62);
                Motion.Animate(HeadingText, "final", 0.55, t => Pose.Scaled(1 + 0.75 * (1 - drop.At(t)), Ease.Clamp(t / 0.1)), 0.1);
                Marks.Ring(NumberTicket, brush, 0.5, 0.23, 14);
                if (_provisional is { } tag)
                {
                    _provisional = null;
                    Ghost.Play(NumberTicket, "provisional", 0.14, (d, _, t) =>
                    {
                        using (d.PushOpacity(1 - t / 0.14)) d.DrawImage(tag, _provisionalAt);
                    }, end: tag.Dispose);
                }
            }
            if (!_wasFinal && vm.IsFinal && StatusChip.IsEffectivelyVisible) Motion.Pop(StatusChip, 0.7, 0.3);
        });
    }

    // ------------------------------------------------------------------ QA-4: the missing box shows itself

    private void ShowMissingBox()
    {
        if (Vm is not { MissingBox: { } box } vm || this.GetVisualRoot() is null) return;
        if (box == "Customer" && vm.HeaderCollapsed) vm.ToggleHeaderCommand.Execute(null);
        Soon(() =>
        {
            UpdateLayout();
            Control? target = box switch
            {
                "Customer" => CustomerBox,
                "Product" => ProductBox,
                "Quantity" => QtyBox,
                _ => vm.MissingLine is { } line ? RowOf(line) : null,
            };
            if (target is not { IsEffectivelyVisible: true }) return;
            Control input = target switch { SearchPicker p => p.InputBox, _ => target };
            var red = this.TryFindResource("BadBrush", ActualThemeVariant, out var r) && r is IBrush b ? b : Brushes.Red;
            Attention.Show(PageScroller, target, input, red, box == "Line" ? null : () => input.Focus(Avalonia.Input.NavigationMethod.Tab));
        });
    }
}
