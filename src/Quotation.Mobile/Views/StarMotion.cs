using System.ComponentModel;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Quotation.Desktop.Services;

namespace Quotation.Mobile.Views;

/// <summary>As QA-9: the star on a card jumps when it is really given, and dips when it is taken away.</summary>
internal static class StarMotion
{
    public static void Watch(Control page) => page.AddHandler(Button.ClickEvent, (_, e) =>
    {
        if (!Motion.On || e.Source is not Button star || !star.Classes.Contains("star") || star.DataContext is not INotifyPropertyChanged row) return;
        void Changed(object? sender, PropertyChangedEventArgs change)
        {
            if (change.PropertyName != "IsStarred") return;
            row.PropertyChanged -= Changed;
            if (star.GetVisualDescendants().OfType<Avalonia.Controls.Shapes.Path>().FirstOrDefault() is { } picture) Marks.Star(picture, star.Classes.Contains("on"));
        }
        row.PropertyChanged += Changed;
    }, RoutingStrategies.Bubble, handledEventsToo: true);
}
