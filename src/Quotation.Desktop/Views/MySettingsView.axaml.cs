using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Quotation.Desktop.ViewModels;

namespace Quotation.Desktop.Views;

public partial class MySettingsView : UserControl
{
    public MySettingsView()
    {
        InitializeComponent();
        SizeChanged += (_, e) => PlaceHelpCard(e.NewSize.Width);
    }

    /// <summary>GD-1 A: the Help card sits right of the settings cards, or above them when the window is narrow.</summary>
    private void PlaceHelpCard(double width)
    {
        var narrow = width < 1000;
        Grid.SetColumn(HelpCard, narrow ? 0 : 1);
        Grid.SetRow(HelpCard, 0);
        Grid.SetRow(SettingsCards, narrow ? 1 : 0);
        HelpCard.Margin = narrow ? new Avalonia.Thickness(0, 0, 0, 16) : new Avalonia.Thickness(22, 0, 0, 0);
        HelpCard.Width = narrow ? Math.Max(300, Math.Min(820, width - 48)) : 450;
        HelpCard.HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Left;
    }

    private void OnBrowse(object? sender, RoutedEventArgs e) => Browse(proforma: false);

    private void OnBrowseProforma(object? sender, RoutedEventArgs e) => Browse(proforma: true);

    private async void Browse(bool proforma)
    {
        if (DataContext is not MySettingsViewModel vm || TopLevel.GetTopLevel(this)?.StorageProvider is not { CanPickFolder: true } storage) return;
        var picked = await storage.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = proforma ? "Folder for proforma invoice PDFs" : "Folder for quotation PDFs", AllowMultiple = false,
        });
        if (picked.Count > 0 && picked[0].TryGetLocalPath() is { } path) vm.SetFolder(path, proforma);
    }
}
