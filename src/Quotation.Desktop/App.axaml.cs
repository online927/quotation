using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Quotation.ApiClient;
using Quotation.Desktop.Services;
using Quotation.Desktop.ViewModels;
using Quotation.Desktop.Views;

namespace Quotation.Desktop;

public partial class App : Application
{
    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        Controls.CaretOverlay.Install(); // CR-1: the app's own typing line in every text box
        Controls.TypingMenu.Install();   // RM-1 / SC-2: the right-click menu of the typing boxes
        Controls.ClickSelect.Install();  // TC-1: 3 clicks = the line, 4 clicks = everything
        Controls.DatePickerKit.Install(); // UX-1: the calendar in a rounded card with Today / Clear
        Services.ThemeService.MotionFactory = () => new Styles.MotionStyles();
        Services.ThemeService.Initialise();
        SharpTextLook.Hook(); // before the first window opens
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var session = new AppSession(ClientConfig.Load(), url => QuotationApiClient.Create(url));
            // N12: this PC's own spelling dictionary ("Add to dictionary"), next to the app's settings.
            SpellChecker.Shared = new SpellChecker(Path.Combine(Path.GetDirectoryName(ClientConfig.DefaultPath)!, "dictionary.txt"));
            ThemeService.Apply(Quotation.Contracts.AppTheme.Normalize(session.Config.Theme));
            TextSelectionLook.Apply(session.Config.TextSelection);
            SharpTextLook.Apply(true); // Round 39 (SX-1): sharp text always on
            ClickSound.Silent = false; // Round 39 (SX-1): click sounds always on
            // Always opens maximised (fills the screen; taskbar and title bar stay visible).
            desktop.MainWindow = new MainWindow { DataContext = new MainWindowViewModel(session), WindowState = Avalonia.Controls.WindowState.Maximized };
        }
        base.OnFrameworkInitializationCompleted();
    }
}
