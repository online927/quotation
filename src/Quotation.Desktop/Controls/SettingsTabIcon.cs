using System.Globalization;
using Avalonia.Data.Converters;

namespace Quotation.Desktop.Controls;

/// <summary>Round 39 (RD-5): the symbol beside each Settings section name in the left menu.</summary>
public sealed class SettingsTabIcon : IValueConverter
{
    public static readonly SettingsTabIcon Instance = new();

    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => (value as string) switch
    {
        "Company" => "db",
        "Quotation" => "fileplus",
        "PDF" => "open",
        "Features" => "sparkle",
        "Backup & updates" => "restore",
        "Party Details" => "userplus",
        "Tally" => "sync",
        "Claude AI" => "sparkle",
        "Gmail" => "mailcheck",
        "Users" => "key",
        _ => "check",
    };

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}

/// <summary>Round 40 (RD-5b): each Settings section's own icon colour (the same in every theme).</summary>
public sealed class SettingsTabColor : IValueConverter
{
    public static readonly SettingsTabColor Instance = new();

    private static Avalonia.Media.IBrush Brush(string hex) => new Avalonia.Media.SolidColorBrush(Avalonia.Media.Color.Parse(hex));

    private static readonly Dictionary<string, Avalonia.Media.IBrush> Colours = new()
    {
        ["Company"] = Brush("#2F6FE4"),
        ["Quotation"] = Brush("#0E9F9A"),
        ["PDF"] = Brush("#E0453A"),
        ["Features"] = Brush("#E39B0B"),
        ["Backup & updates"] = Brush("#2E9E4F"),
        ["Party Details"] = Brush("#8B4FD8"),
        ["Tally"] = Brush("#EA7A1A"),
        ["Claude AI"] = Brush("#9B59E6"),
        ["Gmail"] = Brush("#D93A3A"),
        ["Users"] = Brush("#4F55D9"),
    };

    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is string name && Colours.TryGetValue(name, out var brush) ? brush : Avalonia.AvaloniaProperty.UnsetValue;

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}

/// <summary>
/// UX-1 (Round 48): the Settings sections' thin line icons, the same style as the side menu (grey; the chosen one in the
/// accent colour). Replaces the multi-colour icons.
/// </summary>
public sealed class SettingsTabPath : IValueConverter
{
    public static readonly SettingsTabPath Instance = new();

    private static readonly Dictionary<string, string> Paths = new()
    {
        ["Company"] = "M4,21 V5 L12,2 L20,5 V21 M9,21 V16 H15 V21 M8,9 H10 M14,9 H16 M8,13 H10 M14,13 H16",
        ["Quotation"] = "M6,3 H15 L19,7 V21 H6 Z M14,3 V8 H19 M9,13 H16 M9,17 H14",
        ["PDF"] = "M6,3 H15 L19,7 V21 H6 Z M14,3 V8 H19 M9,17 V12 H10.5 A1.5,1.5 0 0 1 10.5,15 H9",
        ["Features"] = "M12,3 L14.5,8.5 L20,9 L16,13 L17,19 L12,16 L7,19 L8,13 L4,9 L9.5,8.5 Z",
        ["Backup & updates"] = "M4,12 A8,8 0 1 1 6.3,17.7 M4,20 V15 H9",
        ["Party Details"] = "M9,4.5 A3.5,3.5 0 1 1 8.99,4.5 Z M3,20 A6,6 0 0 1 15,20 M17,8 V14 M14,11 H20",
        ["Tally"] = "M10,14 A4,4 0 0 0 16,14 L19,11 A4,4 0 0 0 13,5 L12,6 M14,10 A4,4 0 0 0 8,10 L5,13 A4,4 0 0 0 11,19 L12,18",
        ["Claude AI"] = "M12,3 L13.8,8.2 L19,10 L13.8,11.8 L12,17 L10.2,11.8 L5,10 L10.2,8.2 Z",
        ["Gmail"] = "M3,5 H21 V19 H3 Z M3,7 L12,13 L21,7",
        ["Users"] = "M9,4.5 A3.5,3.5 0 1 1 8.99,4.5 Z M3,20 A6,6 0 0 1 15,20 M16,4.5 A3.5,3.5 0 0 1 16,11.5 M18,14 A6,6 0 0 1 21,20",
    };

    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        Avalonia.Media.Geometry.Parse(value is string name && Paths.TryGetValue(name, out var path) ? path : "M5,12 L10,17 L20,7");

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}
