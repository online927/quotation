using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.VisualTree;
using Quotation.Desktop.Services;

namespace Quotation.Desktop.Controls;

/// <summary>
/// RM-1 (1) + SC-2: the right-click menu of every typing box (the box's own Cut / Copy / Paste menu is gone; Ctrl+X / C / V
/// still work): on a red-underlined word its suggestions, Add to dictionary, Ignore (and Fix all); then Symbols, Change
/// case, Insert a saved phrase and Insert today's date.
/// </summary>
public static class TypingMenu
{
    private static bool _installed;

    /// <summary>This PC's settings (the saved phrases); set by <see cref="AppSession"/>.</summary>
    public static ClientConfig? Config { get; set; }

    public static readonly string[] Symbols = ["°", "±", "×", "Ø", "µm", "₹", "≤", "≥"];

    public static void Install()
    {
        if (_installed) return;
        _installed = true;
        InputElement.PointerPressedEvent.AddClassHandler<TextBox>(OnPressed, RoutingStrategies.Tunnel);
    }

    private static void OnPressed(TextBox box, PointerPressedEventArgs e)
    {
        if (e.Handled || !e.GetCurrentPoint(box).Properties.IsRightButtonPressed || box.IsReadOnly || !box.IsEffectivelyEnabled) return;
        if (e.Source is Visual v && v.FindAncestorOfType<TextBox>(includeSelf: true) != box) return; // a box inside a box
        var presenter = box.GetVisualDescendants().OfType<TextPresenter>().FirstOrDefault();
        var index = presenter is null ? box.CaretIndex : presenter.TextLayout.HitTestPoint(e.GetPosition(presenter)).TextPosition;
        // The cursor goes where the click was (a click inside the selection keeps it, for Change case).
        var (from, to) = (Math.Min(box.SelectionStart, box.SelectionEnd), Math.Max(box.SelectionStart, box.SelectionEnd));
        if (!(from != to && index >= from && index <= to))
        {
            box.Focus(NavigationMethod.Pointer);
            box.SelectionStart = box.SelectionEnd = index;
            box.CaretIndex = index;
        }
        var menu = Build(box, index);
        menu.ShowAt(box, showAtPointer: true);
        e.Handled = true;
    }

    /// <summary>The menu for a click at <paramref name="index"/> in the box (tests use it too).</summary>
    public static MenuFlyout Build(TextBox box, int index)
    {
        var menu = new MenuFlyout();
        if (SpellCheck.GetIsEnabled(box))
        {
            var mistakes = SpellChecker.Shared.Mistakes(box.Text);
            var mistake = mistakes.FirstOrDefault(m => index >= m.Start && index <= m.Start + m.Length);
            if (mistake.Word is not null)
            {
                var suggestions = SpellChecker.Shared.Suggest(mistake.Word);
                foreach (var s in suggestions)
                    menu.Items.Add(Item(s, () => SpellCheck.Replace(box, mistake.Start, mistake.Length, s), bold: true));
                if (suggestions.Count == 0) menu.Items.Add(new MenuItem { Header = "(no suggestions)", IsEnabled = false });
                menu.Items.Add(new Separator());
                menu.Items.Add(Item("Add to dictionary", () => { SpellChecker.Shared.AddToDictionary(mistake.Word); SpellCheck.Refresh(box); }));
                menu.Items.Add(Item("Ignore in this quotation", () => { SpellChecker.Shared.Ignore(mistake.Word); SpellCheck.Refresh(box); }));
                if (mistakes.Count > 1) menu.Items.Add(Item("Fix all mistakes in this box", () => SpellCheck.FixAll(box)));
                menu.Items.Add(new Separator());
            }
        }

        // Symbols: a small panel; a click inserts at the cursor.
        var symbols = new MenuItem { Header = "Symbols   ° ± × Ø µm ₹" };
        var grid = new WrapPanel { Width = 200 };
        foreach (var s in Symbols)
        {
            var b = new Button { Content = s, Width = 44, Height = 34, Margin = new Thickness(2), Classes = { "symbol" }, Focusable = false,
                HorizontalContentAlignment = HorizontalAlignment.Center, VerticalContentAlignment = VerticalAlignment.Center };
            b.Click += (_, _) => { Insert(box, s); menu.Hide(); };
            grid.Children.Add(b);
        }
        symbols.Items.Add(new MenuItem { Header = new StackPanel { Spacing = 4, Children = { new TextBlock { Text = "Click to insert", FontSize = 11, Opacity = 0.7 }, grid } } });
        menu.Items.Add(symbols);

        var selected = box.SelectionStart != box.SelectionEnd;
        var caseItem = new MenuItem { Header = "Change case", IsEnabled = selected };
        caseItem.Items.Add(Item("UPPER CASE", () => ChangeCase(box, t => t.ToUpper(CultureInfo.CurrentCulture))));
        caseItem.Items.Add(Item("Title Case", () => ChangeCase(box, TitleCase)));
        caseItem.Items.Add(Item("lower case", () => ChangeCase(box, t => t.ToLower(CultureInfo.CurrentCulture))));
        menu.Items.Add(caseItem);

        var phrases = new MenuItem { Header = "Insert a saved phrase" };
        foreach (var p in Config?.SavedPhrases ?? [])
            if (p.Trim().Length > 0) phrases.Items.Add(Item(p, () => Insert(box, p)));
        if (phrases.Items.Count > 0) phrases.Items.Add(new Separator());
        phrases.Items.Add(Item("Edit my phrases…", () => _ = EditPhrasesAsync(box)));
        menu.Items.Add(phrases);

        var today = DateTime.Today.ToString("dd-MMM-yyyy", CultureInfo.InvariantCulture);
        menu.Items.Add(Item($"Insert today's date   ({today})", () => Insert(box, today)));
        return menu;
    }

    private static MenuItem Item(string text, Action run, bool bold = false) =>
        new() { Header = text, FontWeight = bold ? FontWeight.SemiBold : FontWeight.Normal, Command = new Relay(run) };

    /// <summary>Puts <paramref name="text"/> at the cursor (in place of the selection).</summary>
    public static void Insert(TextBox box, string text)
    {
        var all = box.Text ?? "";
        var (from, to) = (Math.Clamp(Math.Min(box.SelectionStart, box.SelectionEnd), 0, all.Length), Math.Clamp(Math.Max(box.SelectionStart, box.SelectionEnd), 0, all.Length));
        if (from == to) from = to = Math.Clamp(box.CaretIndex, 0, all.Length);
        box.Text = all[..from] + text + all[to..];
        box.SelectionStart = box.SelectionEnd = from + text.Length;
        box.CaretIndex = from + text.Length;
        box.Focus();
    }

    public static void ChangeCase(TextBox box, Func<string, string> change)
    {
        var all = box.Text ?? "";
        var (from, to) = (Math.Min(box.SelectionStart, box.SelectionEnd), Math.Max(box.SelectionStart, box.SelectionEnd));
        if (from == to || to > all.Length) return;
        var changed = change(all[from..to]);
        box.Text = all[..from] + changed + all[to..];
        box.SelectionStart = from;
        box.SelectionEnd = from + changed.Length;
    }

    public static string TitleCase(string text) => CultureInfo.CurrentCulture.TextInfo.ToTitleCase(text.ToLower(CultureInfo.CurrentCulture));

    /// <summary>"Edit my phrases…": one phrase per line, kept on this PC.</summary>
    private static async Task EditPhrasesAsync(TextBox box)
    {
        if (Config is not { } config || TopLevel.GetTopLevel(box) is not Window owner) return;
        var text = new TextBox { AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, Height = 180, Text = string.Join(Environment.NewLine, config.SavedPhrases) };
        var save = new Button { Content = "Save", Classes = { "primary" }, IsDefault = false };
        var cancel = new Button { Content = "Cancel" };
        var window = new Window
        {
            Title = "My phrases", Width = 420, SizeToContent = SizeToContent.Height, CanResize = false, WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Content = new StackPanel
            {
                Margin = new Thickness(18), Spacing = 10,
                Children =
                {
                    new TextBlock { Text = "One phrase per line (right-click in a box → Insert a saved phrase).", TextWrapping = TextWrapping.Wrap },
                    text,
                    new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right, Children = { cancel, save } },
                },
            },
        };
        save.Click += (_, _) =>
        {
            config.SavedPhrases = (text.Text ?? "").Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0).Distinct().Take(40).ToList();
            try { config.Save(); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            window.Close();
        };
        cancel.Click += (_, _) => window.Close();
        await window.ShowDialog(owner);
    }

    /// <summary>A plain command for the menu items.</summary>
    internal sealed class Relay(Action run) : System.Windows.Input.ICommand
    {
        public event EventHandler? CanExecuteChanged { add { } remove { } }
        public bool CanExecute(object? parameter) => true;
        public void Execute(object? parameter) => run();
    }
}
