using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Threading;
using Quotation.Desktop.Services;
using Quotation.Mobile.ViewModels;

namespace Quotation.Mobile.Views;

public partial class QuotationDetailView : UserControl
{
    private QuotationDetailViewModel? _vm;

    // MP-1 (Round 56): as AN-3 (Approve), AN-5 (Preview, Share) and QA-5 (the final number)
    public QuotationDetailView()
    {
        InitializeComponent();
        Marks.Watch(ApproveButton);
        PreviewButton.Click += (_, _) => Marks.Hop(PreviewButton);
        ShareButton.Click += (_, _) => Marks.Hop(ShareButton);
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        Follow(DataContext as QuotationDetailViewModel);
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        Follow(null);
    }

    private void Follow(QuotationDetailViewModel? vm)
    {
        if (_vm is not null)
        {
            _vm.Moment -= OnMoment;
            _vm.PropertyChanged -= OnChanged;
            _vm.ShowSaved = null;
        }
        _vm = vm;
        if (vm is null) return;
        vm.Moment += OnMoment;
        vm.PropertyChanged += OnChanged;
        vm.ShowSaved = async () =>
        {
            if (!Motion.On) return;
            Marks.Tick(ApproveButton, size: 20, hold: 0.6);
            await Task.Delay(TimeSpan.FromSeconds(0.34));
        };
    }

    private void OnChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(QuotationDetailViewModel.Title)) NumberBecomesFinal();
    }

    private void OnMoment(string moment)
    {
        if (moment == "previewed") Marks.Worked(PreviewButton);
        if (moment == "shared") Marks.Worked(ShareButton);
        if (moment == "saving") Marks.Light(ApproveButton);
        if (moment == "final") NumberBecomesFinal();
    }

    /// <summary>The number drops in with one soft ring, and the status pops.</summary>
    private void NumberBecomesFinal()
    {
        if (_vm is not { JustApproved: true, Quotation.Number: not null } vm) return;
        vm.JustApproved = false;
        if (!Motion.On) return;
        Dispatcher.UIThread.Post(() =>
        {
            UpdateLayout();
            var drop = new Spring(20, 0.62);
            Motion.Animate(NumberText, "final", 0.55, t => Pose.Scaled(1 + 0.75 * (1 - drop.At(t)), Ease.Clamp(t / 0.1)), 0.1);
            Marks.Ring(NumberText, NumberText.Foreground ?? Brushes.SteelBlue, 0.5, 0.23, 14);
            Motion.Pop(StatusChip, 0.7, 0.3);
        }, DispatcherPriority.Normal);
    }
}
