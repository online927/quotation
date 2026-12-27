using Avalonia;
using Avalonia.Headless;
using Quotation.Mobile;

[assembly: AvaloniaTestApplication(typeof(Quotation.Mobile.Tests.TestAppBuilder))]
[assembly: CollectionBehavior(DisableTestParallelization = true)]

namespace Quotation.Mobile.Tests;

public static class TestAppBuilder
{
    // The tests look at the end states; a run with TSQ_MOTION=1 has the animations (Round 56) on.
    static TestAppBuilder() => Quotation.Desktop.Services.Motion.Enabled = Environment.GetEnvironmentVariable("TSQ_MOTION") == "1";

    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>().UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false }).UseSkia().WithInterFont();
}
