using Avalonia;
using Avalonia.Controls;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Quotation.Desktop.Services;
using Quotation.Mobile.ViewModels;

namespace Quotation.Mobile.Views;

/// <summary>PQ-1 and MP-1 (Round 56): the New quotation page and its animations (as QA-4, QA-6, QA-8, AN-3, AN-6, AN-7).</summary>
public partial class NewQuotationView : UserControl
{
    private NewQuotationViewModel? _vm;
    private Button? _pressed;

    public NewQuotationView()
    {
        InitializeComponent();
        foreach (var button in new[] { SaveDraftButton, ApproveButton })
        {
            Marks.Watch(button);
            button.Click += (_, _) => _pressed = button;
        }
    }

    private async void OnPaste(object? sender, RoutedEventArgs e)
    {
        if (_vm is null || TopLevel.GetTopLevel(this)?.Clipboard is not { } clipboard) return;
        string? text = null;
        try { text = await clipboard.TryGetTextAsync(); }
        catch (Exception ex) when (ex is InvalidOperationException or NotSupportedException) { }
        await _vm.PasteAsync(text);
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        Follow(DataContext as NewQuotationViewModel);
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        Follow(null);
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (this.GetVisualRoot() is not null) Follow(DataContext as NewQuotationViewModel);
    }

    private void Follow(NewQuotationViewModel? vm)
    {
        if (_vm == vm) return;
        if (_vm is not null)
        {
            _vm.Moment -= OnMoment;
            _vm.ShowSaved = null;
        }
        _vm = vm;
        if (vm is null) return;
        vm.Moment += OnMoment;
        vm.ShowSaved = async () =>
        {
            if (!Motion.On || _pressed is not { } button) return;
            Marks.Tick(button, size: 20, hold: 0.6);
            await Task.Delay(TimeSpan.FromSeconds(0.34));
        };
    }

    protected override void OnLoaded(RoutedEventArgs e)
    {
        base.OnLoaded(e);
        LinesArrive();
        CustomerArrives();
    }

    private void OnMoment(string moment)
    {
        switch (moment)
        {
            case "arrived": Dispatcher.UIThread.Post(LinesArrive, DispatcherPriority.Normal); break;
            case "removing": BeforeRemove(); break;
            case "removed": Dispatcher.UIThread.Post(AfterRemove, DispatcherPriority.Normal); break;
            case "saving": if (_pressed is not null) Marks.Light(_pressed); break;
            case "missing": Dispatcher.UIThread.Post(ShowMissing, DispatcherPriority.Normal); break;
        }
    }

    /// <summary>Items read from an enquiry drop in one after another.</summary>
    private void LinesArrive()
    {
        if (_vm is not { Arrived.Count: > 0 } vm) return;
        var fresh = vm.Lines.Where(vm.Arrived.Contains).Select(l => LineList.ContainerFromItem(l)).OfType<Control>().ToList();
        vm.Arrived.Clear();
        if (!Motion.On) return;
        UpdateLayout();
        var step = fresh.Count > 1 ? Math.Min(0.11, 0.4 / (fresh.Count - 1)) : 0;
        var spring = new Spring(17, 0.75);
        for (var i = 0; i < fresh.Count; i++)
            Motion.Animate(fresh[i], "arrive", 0.5, t => new Pose(0, -30 * (1 - spring.At(t)), Opacity: Ease.Clamp(t / 0.14)), 0.08 + i * step);
    }

    /// <summary>The chosen name goes from its row up into the customer card.</summary>
    private void CustomerArrives()
    {
        if (_vm?.ChosenFrom is not { } from) return;
        _vm.ChosenFrom = null;
        if (!Motion.On || this.FindAncestorOfType<MainView>() is not { } main) return;
        UpdateLayout();
        if (Ghost.RectOn(CustomerText, main) is not { } to || Ghost.Picture(CustomerText) is not { } name) return;
        var spring = new Spring(15, 0.85);
        Motion.Animate(CustomerText, "arrive", 0.4, _ => new Pose(Opacity: 0));
        Ghost.Play(main, "name", 0.4, (d, _, t) =>
        {
            var p = spring.At(t);
            d.DrawImage(name, new Rect(Ease.Mix(from.X, to.X, p), Ease.Mix(from.Y, to.Y, p), to.Width, to.Height));
        }, end: name.Dispose);
    }

    private Flip? _places;
    private (Rect Place, RenderTargetBitmap Picture)? _gone;
    private int _count;

    private void BeforeRemove()
    {
        if (!Motion.On || _vm?.Sheet is not { } sheet) return;
        var parts = LineList.GetRealizedContainers().Cast<Avalonia.Layout.Layoutable>().Append(AddMorePanel).Concat(PageContent.Children.SkipWhile(c => c != ItemsCard).Skip(1));
        _places = Flip.Remember(PageContent, parts);
        _count = _vm.Lines.Count;
        if (LineList.ContainerFromItem(sheet.Line) is { } row && Ghost.RectOn(row, PageContent) is { } place && Ghost.Picture(row) is { } picture) _gone = (place, picture);
    }

    /// <summary>The removed item folds away, the rest closes up.</summary>
    private void AfterRemove()
    {
        if (_places is not { } places) return;
        _places = null;
        places.Play();
        if (_gone is not { } gone) return;
        _gone = null;
        Ghost.Play(PageContent, Motion.FreeKey(PageContent, "fold"), 0.3, (d, _, t) =>
        {
            var left = 1 - Ease.Out(t / 0.3);
            using (d.PushOpacity(Ease.Clamp(left * 1.4)))
                d.DrawImage(gone.Picture, new Rect(gone.Place.X, gone.Place.Y, gone.Place.Width, Math.Max(0.5, gone.Place.Height * left)));
        }, end: gone.Picture.Dispose);
    }

    private void ShowMissing()
    {
        if (_vm is not { } vm) return;
        UpdateLayout();
        Control? box = vm.Missing switch
        {
            "Customer" => CustomerCard,
            "Items" => AddFirstButton,
            NewLine line => LineList.ContainerFromItem(line),
            _ => null,
        };
        if (box is null) return;
        var red = this.TryFindResource("BadBrush", ActualThemeVariant, out var r) && r is IBrush b ? b : Brushes.Red;
        Attention.Show(PageScroller, box, box, red);
    }
}
