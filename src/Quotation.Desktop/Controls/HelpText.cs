using System.Text.RegularExpressions;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Media;

namespace Quotation.Desktop.Controls;

/// <summary>
/// GD-1 (Round 54): text of Help and the page tips: **bold** parts and [Ctrl+N] key caps inside the wrapped text.
/// </summary>
public sealed partial class HelpText : TextBlock
{
    public static readonly StyledProperty<string?> MarkupProperty = AvaloniaProperty.Register<HelpText, string?>(nameof(Markup));

    public string? Markup
    {
        get => GetValue(MarkupProperty);
        set => SetValue(MarkupProperty, value);
    }

    protected override Type StyleKeyOverride => typeof(TextBlock);

    public HelpText()
    {
        TextWrapping = TextWrapping.Wrap;
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == MarkupProperty) Build(Markup ?? "");
    }

    [GeneratedRegex(@"\*\*(.+?)\*\*|\[([^\]]+)\]")]
    private static partial Regex Parts();

    private void Build(string markup)
    {
        var inlines = new InlineCollection();
        var at = 0;
        foreach (Match m in Parts().Matches(markup))
        {
            if (m.Index > at) inlines.Add(new Run(markup[at..m.Index]));
            if (m.Groups[1].Success) inlines.Add(new Run(m.Groups[1].Value) { FontWeight = FontWeight.SemiBold });
            else foreach (var key in Keys(m.Groups[2].Value)) inlines.Add(new InlineUIContainer(KeyCap(key)) { BaselineAlignment = BaselineAlignment.Center });
            at = m.Index + m.Length;
        }
        if (at < markup.Length) inlines.Add(new Run(markup[at..]));
        Inlines = inlines;
    }

    /// <summary>"Ctrl+Shift+C" → Ctrl, Shift, C (a lone "+" stays a key).</summary>
    public static IEnumerable<string> Keys(string combo) =>
        combo.Length > 1 ? combo.Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries) : [combo];

    private static Border KeyCap(string key)
    {
        var cap = new Border { Child = new TextBlock { Text = key }, Margin = new Thickness(1, 0, 2, 0), Padding = new Thickness(6, 0) };
        cap.Classes.Add("keycap");
        return cap;
    }
}
