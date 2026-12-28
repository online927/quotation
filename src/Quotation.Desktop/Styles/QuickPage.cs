using Avalonia;
using Avalonia.Animation;
using Quotation.Desktop.Services;

namespace Quotation.Desktop.Styles;

/// <summary>
/// NV-1 (Round 57): the new page is there at once and complete, with one very short fade; the page before is gone at the
/// same moment (never two pages over each other).
/// </summary>
public sealed class QuickPage : IPageTransition
{
    private const double Seconds = 0.12, From = 0.35;

    public Task Start(Visual? from, Visual? to, bool forward, CancellationToken cancellationToken)
    {
        if (from is not null) from.IsVisible = false;
        if (to is null) return Task.CompletedTask;
        to.IsVisible = true;
        Motion.Animate(to, "page", Seconds, t => new Pose(Opacity: Ease.Mix(From, 1, Ease.Out(t / Seconds))));
        return Task.CompletedTask;
    }
}
