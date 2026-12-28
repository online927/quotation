using System.ComponentModel;
using System.Runtime.CompilerServices;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Quotation.Desktop.Services;

namespace Quotation.Mobile.Views;

/// <summary>As QA-9: the star on a card jumps when it is really given, and dips when it is taken away.</summary>
internal static class StarMotion
{
    private static readonly ConditionalWeakTable<INotifyPropertyChanged, PropertyChangedEventHandler> Waiting = [];

    public static void Watch(Control page) => page.AddHandler(Button.ClickEvent, (_, e) =>
    {
        if (!Motion.On || e.Source is not Button star || !star.Classes.Contains("star") || star.DataContext is not INotifyPropertyChanged row) return;
        // Only this answer counts: when it could not be saved, a later one must not play twice (NV-5).
        if (Waiting.TryGetValue(row, out var before)) row.PropertyChanged -= before;
        void Changed(object? sender, PropertyChangedEventArgs change)
        {
            if (change.PropertyName != "IsStarred") return;
            row.PropertyChanged -= Changed;
            Waiting.Remove(row);
            if (star.GetVisualDescendants().OfType<Avalonia.Controls.Shapes.Path>().FirstOrDefault() is { } picture) Marks.Star(picture, star.Classes.Contains("on"));
        }
        Waiting.AddOrUpdate(row, Changed);
        row.PropertyChanged += Changed;
    }, RoutingStrategies.Bubble, handledEventsToo: true);
}
