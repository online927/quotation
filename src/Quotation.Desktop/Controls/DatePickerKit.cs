using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;

namespace Quotation.Desktop.Controls;

/// <summary>
/// UX-1 (Round 48): every date picker's calendar in a rounded card with a shadow and "Today" / "Clear" buttons under it
/// (the look is in App.axaml, Border.calcard). The pop-up stays inside the window.
/// </summary>
public static class DatePickerKit
{
    private static bool _installed;

    public static void Install()
    {
        if (_installed) return;
        _installed = true;
        TemplatedControl.TemplateAppliedEvent.AddClassHandler<CalendarDatePicker>((picker, e) => Wrap(picker, e.NameScope));
    }

    private static void Wrap(CalendarDatePicker picker, INameScope scope)
    {
        if (scope.Find<Popup>("PART_Popup") is not { } popup || popup.Child is not Calendar calendar) return;
        popup.Child = null;
        var today = new Button { Content = "Today", Classes = { "calbtn" } };
        var clear = new Button { Content = "Clear", Classes = { "calbtn", "muted" } };
        today.Click += (_, _) => { picker.SelectedDate = DateTime.Today; picker.IsDropDownOpen = false; };
        clear.Click += (_, _) => { picker.SelectedDate = null; picker.IsDropDownOpen = false; };
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, Margin = new Thickness(4, 6, 4, 0), Children = { today } };
        if (!picker.Classes.Contains("noclear")) buttons.Children.Add(clear); // the quotation's own date can't be emptied
        popup.Child = new Border { Classes = { "calcard" }, Child = new StackPanel { Children = { calendar, new Border { Classes = { "calline" } }, buttons } } };
    }
}
