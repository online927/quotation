using Avalonia.Input;
using Avalonia.Interactivity;

namespace Quotation.Desktop.Services;

/// <summary>
/// Alt shortcuts (Alt+P, Alt+C, Alt+I, Alt+← / →) with either Alt key: the right Alt key is "AltGr" on many keyboard
/// layouts (English (India), US-International …), and Windows reports it as Ctrl+Alt.
/// </summary>
public static class AltKey
{
    public static bool IsAlt(KeyModifiers modifiers) => modifiers is KeyModifiers.Alt or (KeyModifiers.Alt | KeyModifiers.Control);

    /// <summary>
    /// After an AltGr shortcut the layout may still type a letter (AltGr+P is "ö" on US-International): the letter that
    /// belongs to this key press is dropped, so it does not land in the box the shortcut moved to. It comes before the key
    /// is let go or another one is pressed; no clock, so a slow PC makes no difference.
    /// </summary>
    public static void SwallowTypedLetter(Interactive within, KeyModifiers modifiers)
    {
        if (modifiers != (KeyModifiers.Alt | KeyModifiers.Control)) return;
        void Stop()
        {
            within.RemoveHandler(InputElement.TextInputEvent, (EventHandler<TextInputEventArgs>)Drop);
            within.RemoveHandler(InputElement.KeyDownEvent, (EventHandler<KeyEventArgs>)Over);
            within.RemoveHandler(InputElement.KeyUpEvent, (EventHandler<KeyEventArgs>)Over);
        }
        void Drop(object? sender, TextInputEventArgs e)
        {
            Stop();
            e.Handled = true;
        }
        void Over(object? sender, KeyEventArgs e) => Stop();
        within.AddHandler(InputElement.TextInputEvent, (EventHandler<TextInputEventArgs>)Drop, RoutingStrategies.Tunnel);
        within.AddHandler(InputElement.KeyDownEvent, (EventHandler<KeyEventArgs>)Over, RoutingStrategies.Tunnel, handledEventsToo: true);
        within.AddHandler(InputElement.KeyUpEvent, (EventHandler<KeyEventArgs>)Over, RoutingStrategies.Tunnel, handledEventsToo: true);
    }
}
