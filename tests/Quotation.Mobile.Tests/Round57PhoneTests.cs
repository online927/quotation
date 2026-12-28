using System.ComponentModel;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Quotation.Desktop.Services;
using Quotation.Mobile.Views;

namespace Quotation.Mobile.Tests;

public class Round57PhoneTests
{
    private sealed class Row : INotifyPropertyChanged
    {
        public event PropertyChangedEventHandler? PropertyChanged;
        public int Listeners => PropertyChanged?.GetInvocationList().Count(d => d.Target?.GetType().FullName?.Contains("StarMotion") == true) ?? 0;
        public void Saved() => PropertyChanged?.Invoke(this, new("IsStarred"));
    }

    /// <summary>NV-5: a star that could not be saved leaves nothing behind that plays twice later.</summary>
    [AvaloniaFact]
    public void A_star_that_was_not_saved_does_not_play_twice()
    {
        var before = Motion.Enabled;
        Motion.Enabled = true;
        try
        {
            var row = new Row();
            var star = new Button { Classes = { "star" }, DataContext = row };
            var page = new Panel { Children = { star } };
            StarMotion.Watch(page);
            new Window { Content = page }.Show();
            Dispatcher.UIThread.RunJobs();
            star.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); // not saved
            star.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert.Equal(1, row.Listeners);
            row.Saved();
            Assert.Equal(0, row.Listeners);
        }
        finally { Motion.StopAll(); Motion.Enabled = before; }
    }
}
