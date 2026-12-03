using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.Media;
using Quotation.Desktop.Services;

namespace Quotation.Desktop.Controls;

/// <summary>
/// RM-3 (Round 48): the pieces of the modern right-click menus: an item with a line icon and its shortcut as small key caps,
/// a small grey heading. The look is in App.axaml (MenuFlyoutPresenter / MenuItem styles).
/// </summary>
public static class MenuKit
{
    /// <summary>Line icons (24 × 24 grid).</summary>
    public static class Icons
    {
        public const string Pen = "M4,20 L8,20 L19,9 L15,5 L4,16 Z";
        public const string Copy = "M8,8 H20 V20 H8 Z M16,8 V4 H4 V16 H8";
        public const string Up = "M12,19 V5 M6,11 L12,5 L18,11";
        public const string Down = "M12,5 V19 M6,13 L12,19 L18,13";
        public const string Percent = "M5,19 L19,5 M7,4.5 A2.5,2.5 0 1 1 6.99,4.5 Z M17,14.5 A2.5,2.5 0 1 1 16.99,14.5 Z";
        public const string Truck = "M3,7 H14 V16 H3 Z M14,10 H18 L21,13 V16 H14 M7,16.2 A1.8,1.8 0 1 1 6.99,16.2 Z M17,16.2 A1.8,1.8 0 1 1 16.99,16.2 Z";
        public const string Bin = "M4,7 H20 M9,7 V4 H15 V7 M6,7 L7,20 H17 L18,7";
        public const string Link = "M10,14 A4,4 0 0 0 16,14 L19,11 A4,4 0 0 0 13,5 L12,6 M14,10 A4,4 0 0 0 8,10 L5,13 A4,4 0 0 0 11,19 L12,18";
        public const string Check = "M5,12 L10,17 L20,7";
        public const string Plus = "M12,5 V19 M5,12 H19";
        public const string Ban = "M12,4 A8,8 0 1 1 11.99,4 Z M6.5,6.5 L17.5,17.5";
        public const string Case = "M4,18 L9,6 L14,18 M6,14 H12 M16,12 H21 M18.5,9.5 V14.5";
        public const string Bookmark = "M6,4 H18 V20 L12,16 L6,20 Z";
        public const string Calendar = "M4,6 H20 V20 H4 Z M4,10 H20 M9,3 V7 M15,3 V7";
        public const string Wand = "M5,19 L15,9 M14,4 V6 M19,9 H17 M17.5,5.5 L16,7 M11,5 L12,6";
        public const string History = "M4,12 A8,8 0 1 0 6.3,6.3 M4,4 V9 H9 M12,8 V12 L15,14";
        public const string Chat = "M4,18 L5.5,14 A8,8 0 1 1 9,19 Z";
        public const string Phone = "M5,4 H9 L11,9 L8.5,10.5 A11,11 0 0 0 13.5,15.5 L15,13 L20,15 V19 A2,2 0 0 1 18,21 A16,16 0 0 1 3,6 A2,2 0 0 1 5,4 Z";
        public const string Mail = "M3,6 H21 V18 H3 Z M3,7 L12,13 L21,7";
        public const string Id = "M3,6 H21 V18 H3 Z M7,10 H11 M7,14 H15";
        public const string Pin = "M12,21 C12,21 5,14 5,9.5 A7,7 0 0 1 19,9.5 C19,14 12,21 12,21 Z M12,7.5 A2,2 0 1 1 11.99,7.5 Z";
        public const string People = "M9,4.5 A3.5,3.5 0 1 1 8.99,4.5 Z M3,20 A6,6 0 0 1 15,20 M16,4.5 A3.5,3.5 0 0 1 16,11.5 M18,14 A6,6 0 0 1 21,20";
        public const string Open = "M14,4 H20 V10 M20,4 L11,13 M18,14 V20 H4 V6 H10";
        public const string Print = "M7,9 V4 H17 V9 M7,17 H4 V10 H20 V17 H17 M7,14 H17 V20 H7 Z";
        public const string FileDoc = "M6,3 H15 L19,7 V21 H6 Z M14,3 V8 H19";
        public const string Trophy = "M8,4 H16 V9 A4,4 0 0 1 8,9 Z M8,6 H5 A3,3 0 0 0 8,10 M16,6 H19 A3,3 0 0 1 16,10 M12,13 V17 M8,20 H16";
        public const string Window = "M3,5 H21 V19 H3 Z M3,9 H21";
        public const string PinTop = "M9,4 H15 L14,10 L17,13 H7 L10,10 Z M12,13 V20";
    }

    public static MenuItem Item(string text, string? icon, Action? run, string? keys = null, bool enabled = true,
        bool red = false, bool bold = false)
    {
        var item = new MenuItem { Header = text, IsEnabled = enabled };
        if (run is not null) item.Command = new TypingMenu.Relay(run);
        if (icon is not null)
            item.Icon = new Avalonia.Controls.Shapes.Path { Data = Geometry.Parse(icon), Classes = { "menuicon" }, Width = 16, Height = 16, Stretch = Stretch.Uniform };
        if (red) item.Classes.Add("danger");
        if (bold) item.Classes.Add("suggest");
        if (keys is not null)
        {
            var caps = Keys(keys);
            item.HeaderTemplate = new FuncDataTemplate<object>((header, _) => WithKeys(header?.ToString() ?? "", caps));
        }
        return item;
    }

    /// <summary>A small grey heading in capitals (SPELLING, SYMBOLS); not clickable.</summary>
    public static MenuItem Heading(string text) =>
        new() { Header = text.ToUpperInvariant(), Classes = { "menuhead" }, Focusable = false, IsHitTestVisible = false };

    /// <summary>"Ctrl+Up" → the key caps "Ctrl", "↑" (Cmd "⌘" on a Mac; "Return" → "Enter").</summary>
    public static IReadOnlyList<string> Keys(string gesture) =>
        gesture.Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(k => k switch
        {
            "Ctrl" => MacSupport.IsMac ? "⌘" : "Ctrl",
            "Cmd" => "⌘",
            "Up" => "↑",
            "Down" => "↓",
            "Left" => "←",
            "Right" => "→",
            "Return" => "Enter",
            _ => k,
        }).ToList();

    private static Control WithKeys(string text, IReadOnlyList<string> caps)
    {
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        grid.Children.Add(new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center });
        var keys = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 3, Margin = new Thickness(18, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        foreach (var k in caps) keys.Children.Add(new Border { Classes = { "menukey" }, Child = new TextBlock { Text = k } });
        Grid.SetColumn(keys, 1);
        grid.Children.Add(keys);
        return grid;
    }
}
