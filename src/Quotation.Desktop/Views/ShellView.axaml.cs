using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Quotation.Desktop.Services;
using Quotation.Desktop.ViewModels;

namespace Quotation.Desktop.Views;

/// <summary>
/// Back like a web browser: the ‹ › buttons, Alt+← / Alt+→, the mouse's back/forward side buttons, and Esc
/// (when the page itself has nothing to close). Leaving unsaved work asks Save / Don't Save / Cancel first.
/// </summary>
public partial class ShellView : UserControl
{
    private ShellViewModel? _subscribed;

    /// <summary>The chosen page in the side menu is always in view (on a small screen it hid under "Hide menu").</summary>
    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_subscribed is not null) _subscribed.PropertyChanged -= OnShellChanged;
        _subscribed = DataContext as ShellViewModel;
        if (_subscribed is not null) _subscribed.PropertyChanged += OnShellChanged;
    }

    private void OnShellChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(ShellViewModel.CurrentPage)) return;
        Dispatcher.UIThread.Post(GlideMenu, DispatcherPriority.Normal);
        Dispatcher.UIThread.Post(ShowChosenPage, DispatcherPriority.Loaded);
    }

    public void ShowChosenPage()
    {
        var chosen = NavScroller.GetVisualDescendants().OfType<Button>().FirstOrDefault(b => b.Classes.Contains("nav") && b.Classes.Contains("selected"));
        chosen?.BringIntoView();
    }

    /// <summary>AN-9: the highlight of the side menu glides to the page chosen (names or icons only, any way a page opens).</summary>
    private void GlideMenu()
    {
        var chosen = NavList.GetVisualDescendants().OfType<Button>().FirstOrDefault(b => b.Classes.Contains("nav") && b.Classes.Contains("selected"));
        var before = _chosenNav;
        _chosenNav = chosen;
        if (before is null || chosen is null || before == chosen || before.GetVisualRoot() is null) return;
        if (PillSlide.PartOf(before) is { } from && PillSlide.PartOf(chosen) is { } to) PillSlide.Glide(NavList, from, to, Spring.Menu);
    }

    private Button? _chosenNav;

    protected override void OnLoaded(RoutedEventArgs e)
    {
        base.OnLoaded(e);
        GlideMenu(); // remembers the first page
        if (_opened) return;
        _opened = true;
        SignInMotion.AppOpens(this, Sidebar, TopBar, PageHost); // LA-6
    }

    private bool _opened;

    public ShellView()
    {
        InitializeComponent();
        if (MacSupport.IsMac)
        {
            // The shortcuts card shows the Mac keys.
            foreach (var t in ShortcutsPanel.GetLogicalDescendants().OfType<TextBlock>())
                t.Text = t.Text switch { "Ctrl" => "⌘", "Alt" => "⌥", _ => t.Text };
        }
        KeyBindings.Add(new KeyBinding
        {
            Gesture = KeyGesture.Parse("Ctrl+F"),
            Command = new CommunityToolkit.Mvvm.Input.RelayCommand(FocusSearch),
        });
        KeyBindings.Add(new KeyBinding
        {
            Gesture = KeyGesture.Parse("F1"),
            Command = new CommunityToolkit.Mvvm.Input.RelayCommand(() => Vm?.ToggleShortcutsCommand.Execute(null)),
        });
        AddHandler(PointerPressedEvent, OnPreviewPointerPressed, RoutingStrategies.Tunnel);
        // Top search: a typed number shows its quotation(s) below the box; ↑ / ↓ pick one, Enter opens it, Esc closes the list.
        GlobalSearchBox.GotFocus += (_, _) => { if (Vm is { } vm) vm.IsSearchFocused = true; };
        GlobalSearchBox.LostFocus += (_, _) =>
            DispatcherTimer.RunOnce(() => { if (Vm is { } vm && !GlobalSearchBox.IsFocused) vm.IsSearchFocused = false; }, TimeSpan.FromMilliseconds(200));
        GlobalSearchBox.AddHandler(KeyDownEvent, OnSearchKeyDown, RoutingStrategies.Tunnel);
        NavList.AddHandler(PointerPressedEvent, OnNavRightClick, RoutingStrategies.Tunnel); // RM-2 (F)
        GlobalSearchBox.PropertyChanged += (_, e) =>
        {
            // Typing again after Esc shows the list again.
            if (e.Property == TextBox.TextProperty && GlobalSearchBox.IsFocused && Vm is { } vm) vm.IsSearchFocused = true;
        };
        DialogPanel.PropertyChanged += (_, e) =>
        {
            if (e.Property != IsVisibleProperty) return;
            if (DialogPanel.IsVisible)
            {
                _focusBeforeDialog = TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement() as Control;
                Dispatcher.UIThread.Post(() =>
                {
                    if (Vm?.PendingDialog is { HasInput: true }) DialogInput.Focus();
                    else DialogPrimary.Focus();
                }, DispatcherPriority.Input);
                BringToFront(DialogPanel, () => Vm?.PendingDialog is { HasInput: true } ? DialogInput : DialogPrimary);
            }
            else if (_focusBeforeDialog is { } previous)
            {
                _focusBeforeDialog = null;
                Dispatcher.UIThread.Post(() => { if (previous.IsAttachedToVisualTree() && previous.IsEffectivelyVisible) previous.Focus(); },
                    DispatcherPriority.Input);
            }
        };
        PromptPanel.PropertyChanged += (_, e) =>
        {
            if (e.Property != IsVisibleProperty) return;
            if (PromptPanel.IsVisible)
            {
                _focusBeforePrompt = TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement() as Control;
                Dispatcher.UIThread.Post(() => PromptSave.Focus(), DispatcherPriority.Input);
                BringToFront(PromptPanel, () => PromptSave);
            }
            else if (_focusBeforePrompt is { } previous)
            {
                // Cancelled: back to the field the user was in.
                _focusBeforePrompt = null;
                Dispatcher.UIThread.Post(() => { if (previous.IsAttachedToVisualTree() && previous.IsEffectivelyVisible) previous.Focus(); },
                    DispatcherPriority.Input);
            }
        };
    }

    private Control? _focusBeforePrompt;
    private Control? _focusBeforeDialog;
    private TopLevel? _topLevel;

    // Keys are watched on the window, so Back works even when no field has the keyboard focus.
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        GuardPreview();
        _topLevel = TopLevel.GetTopLevel(this);
        _topLevel?.AddHandler(KeyDownEvent, OnPreviewKeyDown, RoutingStrategies.Tunnel);
        _topLevel?.AddHandler(KeyDownEvent, OnKeyDownUnhandled, RoutingStrategies.Bubble);
        ThemeService.ColoursChanged += OnThemeColoursChanged;
        OnThemeColoursChanged();
    }

    /// <summary>The Tally theme changes more than colours (Styles/TallyStyles.axaml): its styles look for the "tally" class here.</summary>
    private void OnThemeColoursChanged() => Classes.Set("tally", IsTallyTheme);

    private static bool IsTallyTheme => ThemeService.Shown == Quotation.Contracts.AppTheme.Tally; // the look on screen (not on festival days)

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        _topLevel?.RemoveHandler(KeyDownEvent, OnPreviewKeyDown);
        _topLevel?.RemoveHandler(KeyDownEvent, OnKeyDownUnhandled);
        _topLevel = null;
        ThemeService.ColoursChanged -= OnThemeColoursChanged;
    }

    // ===== Tally theme: the key bar and the menu's letters =====

    private void OnKeyBarClick(object? sender, RoutedEventArgs e)
    {
        if ((sender as Control)?.DataContext is KeyBarItem key) PressKey(key.Key, key.Modifiers);
    }

    private void OnEscKeyClick(object? sender, RoutedEventArgs e) => PressKey(Key.Escape, KeyModifiers.None);

    /// <summary>
    /// A key of the key bar works as if it was pressed: on the box that has the keyboard focus (the key bar never takes it),
    /// or else on the page. A shortcut of the page or the window runs its command; other keys go to the page as usual.
    /// </summary>
    public void PressKey(Key key, KeyModifiers modifiers)
    {
        var focused = TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement() as Control;
        var target = focused is not null && this.IsVisualAncestorOf(focused) && !KeyBarPanel.IsVisualAncestorOf(focused)
            ? focused
            : PageHost.GetVisualDescendants().OfType<UserControl>().FirstOrDefault() as Control ?? this;
        var args = new KeyEventArgs { RoutedEvent = KeyDownEvent, Key = key, KeyModifiers = modifiers, Source = target };
        foreach (var element in target.GetSelfAndVisualAncestors().OfType<InputElement>())
        {
            foreach (var binding in element.KeyBindings.ToList())
            {
                if (binding.Gesture?.Matches(args) != true || binding.Command is not { } command || !command.CanExecute(binding.CommandParameter)) continue;
                command.Execute(binding.CommandParameter);
                return;
            }
        }
        target.RaiseEvent(args);
        if (!args.Handled && key == Key.Escape) Vm?.GoBack();
    }

    /// <summary>Tally theme: on the Dashboard (or in the menu) a letter opens the page whose letter it is (red in the menu).</summary>
    private bool OpenByLetter(KeyEventArgs e)
    {
        if (!IsTallyTheme || e.KeyModifiers != KeyModifiers.None || e.Key < Key.A || e.Key > Key.Z || Vm is not { } vm) return false;
        if (vm.PendingDialog is not null || vm.PendingPrompt is not null || vm.ShowShortcuts) return false;
        var focused = TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement() as Visual;
        if (focused is TextBox || focused?.FindAncestorOfType<TextBox>() is not null) return false;
        var inMenu = focused is not null && Sidebar.IsVisualAncestorOf(focused);
        if (vm.CurrentPage is not DashboardViewModel && !inMenu) return false;
        var letter = (char)('A' + (e.Key - Key.A));
        var item = vm.NavItems.FirstOrDefault(n => n.HotKey == letter);
        if (item is null) return false;
        vm.NavigateCommand.Execute(item.Key);
        return true;
    }

    private ShellViewModel? Vm => DataContext as ShellViewModel;

    /// <summary>
    /// Round 38 (EN-1): moves the keyboard to the next (Tab, →) or previous (Shift+Tab, ←) control of a question box; from
    /// anywhere outside the box it goes to <paramref name="main"/>.
    /// </summary>
    private static void CycleFocus(KeyEventArgs e, Control[] order, Control main)
    {
        var list = order.Where(c => c.IsEffectivelyVisible && c.IsEffectivelyEnabled).ToList();
        if (list.Count == 0) return;
        var current = list.FindIndex(c => e.Source is Visual v && (ReferenceEquals(c, v) || c.IsVisualAncestorOf(v)));
        var back = e.Key == Key.Left || (e.Key == Key.Tab && e.KeyModifiers.HasFlag(KeyModifiers.Shift));
        var next = current < 0 ? Math.Max(0, list.IndexOf(main)) : (current + (back ? -1 : 1) + list.Count) % list.Count;
        list[next].Focus(NavigationMethod.Tab);
    }

    /// <summary>
    /// Round 38 (EN-1): a question box brings the window to the front, and once the window has the keyboard again the
    /// main button gets it, so Enter answers even when the app was not the active window (e.g. opened by itself).
    /// </summary>
    private void BringToFront(Control panel, Func<Control> main)
    {
        if (TopLevel.GetTopLevel(this) is not Window window || window.IsActive) return;
        void OnActivated(object? sender, EventArgs args)
        {
            window.Activated -= OnActivated;
            if (!panel.IsVisible) return;
            var focused = window.FocusManager?.GetFocusedElement() as Visual;
            if (focused is null || !panel.IsVisualAncestorOf(focused)) main().Focus();
        }
        window.Activated += OnActivated;
        if (window.WindowState == WindowState.Minimized) window.WindowState = WindowState.Normal;
        window.Activate();
    }

    private void OnPreviewKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.X && e.KeyModifiers == (KeyModifiers.Control | KeyModifiers.Alt | KeyModifiers.Shift) && Vm is { } game)
        {
            game.OpenXoCommand.Execute(null);
            e.Handled = true;
            return;
        }
        if (Vm is { ShowShortcuts: true } help)
        {
            // The shortcuts card: Esc or F1 closes it.
            if (e.Key is Key.Escape or Key.F1)
            {
                help.ShowShortcuts = false;
                e.Handled = true;
            }
            return;
        }
        if (e.Key == Key.Escape && Vm is { ShowPageTips: true } tips)
        {
            tips.ShowPageTips = false; // GD-1 C: Esc closes the page tips
            e.Handled = true;
            return;
        }
        if (e.Key == Key.Escape && Vm?.CurrentPage is MySettingsViewModel { HelpOpen: true } mine)
        {
            mine.CloseHelp(); // GD-1 A: Esc goes from Help back to My Settings
            e.Handled = true;
            return;
        }
        if (Vm is { XoGame: not null } playing)
        {
            // While the game is open, Esc closes it; other keys do not reach the page behind.
            if (e.Key == Key.Escape) playing.CloseXoCommand.Execute(null);
            if (e.Key is not (Key.Tab or Key.Space or Key.Enter)) e.Handled = true;
            return;
        }
        if (Vm is { PendingDialog: { } dialog })
        {
            // Enter = the main answer (unless a button has the focus), Esc = cancel; nothing reaches the page behind.
            var onButton = e.Source is Button b && DialogPanel.IsVisualAncestorOf(b);
            if (e.Key == Key.Escape) dialog.Choose(false);
            else if (e.Key == Key.Enter && !onButton) dialog.Choose(true);
            // A Yes / No question (Tally theme: "Approve? Yes or No"): Y and N answer it.
            else if (!dialog.HasInput && e.KeyModifiers == KeyModifiers.None && e.Key == Key.Y && dialog.PrimaryText == "Yes") dialog.Choose(true);
            else if (!dialog.HasInput && e.KeyModifiers == KeyModifiers.None && e.Key == Key.N && dialog.SecondaryText == "No") dialog.Choose(false);
            // Round 38 (EN-1): Tab / Shift+Tab (and ← / → on the buttons) go round inside the box only, never to the page behind.
            else if (e.Key == Key.Tab || (e.Key is Key.Left or Key.Right && e.Source is not TextBox))
                CycleFocus(e, dialog.HasInput ? [DialogInput, DialogSecondary, DialogPrimary] : [DialogSecondary, DialogPrimary], DialogPrimary);
            else if (e.Source is Visual inDialog && DialogPanel.IsVisualAncestorOf(inDialog)) return; // typing in the box, Space on a button
            e.Handled = true;
            return;
        }
        // N7: Ctrl+K (⌘K) anywhere: the find box; inside it ↑ ↓ Enter / Alt+Enter / Esc.
        if (Vm is { PendingPrompt: null } finder)
        {
            if (e.Key == Key.K && e.KeyModifiers == MacSupport.Command)
            {
                finder.OpenFind();
                Dispatcher.UIThread.Post(() => this.FindControl<TextBox>("FindBox")?.Focus(), DispatcherPriority.Loaded);
                e.Handled = true;
                return;
            }
            if (finder.IsFindOpen)
            {
                switch (e.Key)
                {
                    case Key.Escape: finder.CloseFind(); e.Handled = true; return;
                    case Key.Down: finder.MoveFind(1); e.Handled = true; return;
                    case Key.Up: finder.MoveFind(-1); e.Handled = true; return;
                    case Key.Enter: finder.ChooseFind(alternate: AltKey.IsAlt(e.KeyModifiers)); e.Handled = true; return;
                }
            }
        }
        // Round 38 (F9-1): F9 anywhere = "Sync changes" with Tally (the Tally page's own F9 button does it there).
        if (Vm is { PendingPrompt: null } syncing && e.Key == Key.F9 && e.KeyModifiers == KeyModifiers.None && syncing.CurrentPage is not TallyViewModel && !syncing.IsViewOnly)
        {
            _ = syncing.SyncTallyChangesAsync();
            e.Handled = true;
            return;
        }
        // Alt+← / Alt+→ are never typing keys: Back / Forward before any box sees them.
        if (Vm is { PendingPrompt: null } shell && AltKey.IsAlt(e.KeyModifiers) && e.Key is Key.Left or Key.Right)
        {
            if (e.Key == Key.Left) shell.GoBack();
            else shell.GoForward();
            e.Handled = true;
            return;
        }
        // Ctrl+N (⌘N on a Mac) on an approved quotation: Clear, a new empty one, wherever the keyboard is
        if (Vm is { PendingPrompt: null, CurrentPage: QuotationEditorViewModel { ShowClear: true } approved }
            && e.Key == Key.N && e.KeyModifiers == MacSupport.Command)
        {
            approved.ClearCommand.Execute(null);
            e.Handled = true;
            return;
        }
        if (Vm is { PendingPrompt: null, CurrentPage: QuotationEditorViewModel quotation } && e.KeyModifiers == KeyModifiers.None)
        {
            // Insert: the cursor in the Customer box
            if (e.Key == Key.Insert && this.FindDescendantOfType<QuotationEditorView>() is { } editorView)
            {
                editorView.FocusCustomerBox();
                e.Handled = true;
                return;
            }
            // Page Down / Page Up: the next / previous quotation of the list it was opened from (not inside a
            // multi-line box or an open list, where the keys scroll)
            if (e.Key is Key.PageDown or Key.PageUp && quotation.ListIds is { Count: > 1 }
                && e.Source is not TextBox { AcceptsReturn: true }
                && !(e.Source is Visual src && (src.FindAncestorOfType<Quotation.Desktop.Controls.SearchPicker>(includeSelf: true) is { IsDropDownOpen: true }
                                              || src.FindAncestorOfType<ComboBox>(includeSelf: true) is { IsDropDownOpen: true })))
            {
                _ = Vm.StepQuotationAsync(e.Key == Key.PageDown ? 1 : -1);
                e.Handled = true;
                return;
            }
            // Delete on an approved quotation, when not typing in a box: Clear, like Ctrl+N (drafts are never touched)
            if (e.Key == Key.Delete && quotation.ShowClear && e.Source is not TextBox { IsReadOnly: false })
            {
                quotation.ClearCommand.Execute(null);
                e.Handled = true;
                return;
            }
        }
        if (Vm is not { PendingPrompt: { } prompt }) return;
        // While the question is shown, keys answer it and never reach the page behind.
        var onPromptButton = e.Source is Visual v && PromptPanel.IsVisualAncestorOf(v);
        switch (e.Key)
        {
            case Key.Escape: prompt.Choose(LeaveChoice.Cancel); break;
            case Key.N or Key.D: prompt.Choose(LeaveChoice.DontSave); break;
            case Key.Y or Key.S: prompt.Choose(LeaveChoice.Save); break;
            case Key.Enter or Key.Space when onPromptButton: return; // the focused button answers
            case Key.Enter: prompt.Choose(LeaveChoice.Save); break;
            case Key.Tab or Key.Left or Key.Right:
                // Round 38 (EN-1): round the three buttons only, never to the page behind.
                CycleFocus(e, [PromptDontSave, PromptCancel, PromptSave], PromptSave);
                break;
        }
        e.Handled = true;
    }

    private void OnKeyDownUnhandled(object? sender, KeyEventArgs e)
    {
        if (e.Handled || Vm is not { } vm) return;
        if (OpenByLetter(e))
        {
            e.Handled = true;
            return;
        }
        // PR-1: Ctrl+P (⌘P) with the keyboard on nothing (just after Approve, after a click on the background, a page just
        // opened): the quotation prints; on a list the chosen quotation prints.
        if (e.Key == Key.P && e.KeyModifiers == MacSupport.Command && PendingQuestionOpen() is false)
        {
            switch (vm.CurrentPage)
            {
                case QuotationEditorViewModel editor:
                    editor.PrintShortcutCommand.Execute(null);
                    e.Handled = true;
                    return;
                case QuotationListViewModel list:
                    list.PrintSelectedCommand.Execute(null);
                    e.Handled = true;
                    return;
            }
        }
        switch (e.Key, e.KeyModifiers)
        {
            // Esc that no field, list or popup used: go back.
            case (Key.Escape, KeyModifiers.None):
                vm.GoBack();
                break;
            // HK-1: Home with the keyboard on nothing (after a click on the background, the top bar …) on the quotation
            // page: the Product box.
            case (Key.Home, KeyModifiers.None) when vm.CurrentPage is QuotationEditorViewModel
                                                   && (e.Source as Control)?.FindAncestorOfType<TextBox>(includeSelf: true) is null
                                                   && this.FindDescendantOfType<QuotationEditorView>() is { } editorView:
                editorView.HomeToProduct();
                break;
            default:
                return;
        }
        e.Handled = true;
    }

    /// <summary>RM-2 (F): a right-click on a page in the side menu: Open / Open in a new window / Pin to top.</summary>
    private void OnNavRightClick(object? sender, PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(this).Properties.IsRightButtonPressed || Vm is not { } vm || e.Source is not Control source) return;
        if (source.GetSelfAndVisualAncestors().OfType<Control>().Select(c => c.DataContext).OfType<NavItem>().FirstOrDefault() is not { } item) return;
        BuildNavMenu(vm, item).ShowAt(source, showAtPointer: true);
        e.Handled = true;
    }

    /// <summary>RM-2 (F): the side-menu page's menu (tests use it too).</summary>
    public static MenuFlyout BuildNavMenu(ShellViewModel vm, NavItem item)
    {
        var menu = new MenuFlyout();
        menu.Items.Add(Controls.MenuKit.Item("Open", Controls.MenuKit.Icons.Open, () => vm.Navigate(item.Key)));
        menu.Items.Add(Controls.MenuKit.Item("Open in a new window", Controls.MenuKit.Icons.Window, () => vm.OpenInNewWindow(item.Key)));
        menu.Items.Add(Controls.MenuKit.Item(vm.IsPinned(item.Key) ? "Unpin" : "Pin to top of the menu", Controls.MenuKit.Icons.PinTop, () => vm.TogglePin(item.Key)));
        return menu;
    }

    /// <summary>A question (Yes / No …) is open over the window.</summary>
    private bool PendingQuestionOpen() => Vm?.PendingDialog is not null;

    private void OnSearchKeyDown(object? sender, KeyEventArgs e)
    {
        if (Vm is not { ShowNumberMatches: true } vm) return;
        switch (e.Key)
        {
            case Key.Down:
                vm.MoveNumberHighlight(+1);
                e.Handled = true;
                break;
            case Key.Up:
                vm.MoveNumberHighlight(-1);
                e.Handled = true;
                break;
            case Key.Escape:
                vm.IsSearchFocused = false; // the list closes; the text stays
                e.Handled = true;
                break;
        }
    }

    private void OnPreviewPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (Vm is not { } vm) return;
        switch (e.GetCurrentPoint(this).Properties.PointerUpdateKind)
        {
            case PointerUpdateKind.XButton1Pressed:
                vm.GoBack();
                e.Handled = true;
                break;
            case PointerUpdateKind.XButton2Pressed:
                vm.GoForward();
                e.Handled = true;
                break;
        }
    }

    /// <summary>Ctrl+F: the top-bar search, or (Round 39, RD-9) the page's own search box where the top one is hidden.</summary>
    private void FocusSearch()
    {
        if (GlobalSearchBox.IsVisible)
        {
            GlobalSearchBox.Focus();
            return;
        }
        var own = this.GetVisualDescendants().OfType<TextBox>().FirstOrDefault(t => t.Name == "SearchBox" && t.IsEffectivelyVisible);
        own?.Focus();
        own?.SelectAll();
    }

    /// <summary>N7: a click outside the find box closes it.</summary>
    private void OnFindBackdrop(object? sender, PointerPressedEventArgs e)
    {
        if (e.Source == sender && Vm is { } shell) shell.CloseFind();
    }

    // ---------------------------------------------------------------- PM-1: preview mode — look around only

    private bool _previewGuard;

    /// <summary>
    /// In the preview, clicks reach only the side menu, Back / Forward, the lists (choose and open a document), tabs and
    /// scroll bars; typing and every other button, box and switch do nothing (the sample API also refuses any change).
    /// </summary>
    private void GuardPreview()
    {
        if (_previewGuard || Vm is not { IsPreview: true }) return;
        _previewGuard = true;
        AddHandler(PointerPressedEvent, (_, e) =>
        {
            if (Vm is { IsPreview: true } && e.Source is Visual v && !PreviewAllows(v)) e.Handled = true;
        }, RoutingStrategies.Tunnel);
        AddHandler(TextInputEvent, (_, e) =>
        {
            if (Vm is { IsPreview: true }) e.Handled = true;
        }, RoutingStrategies.Tunnel);
        AddHandler(KeyDownEvent, (_, e) =>
        {
            if (Vm is not { IsPreview: true }) return;
            var moving = e.Key is Key.Up or Key.Down or Key.Left or Key.Right or Key.Tab or Key.PageUp or Key.PageDown or Key.Home or Key.End
                or Key.Escape or Key.F1 or Key.Enter;
            if (!moving || (e.KeyModifiers & (KeyModifiers.Control | KeyModifiers.Meta)) != 0) e.Handled = true;
        }, RoutingStrategies.Tunnel);
    }

    private static bool PreviewAllows(Visual source)
    {
        foreach (var v in source.GetSelfAndVisualAncestors())
        {
            switch (v)
            {
                case Avalonia.Controls.Primitives.ScrollBar:
                case TabItem:
                case ListBoxItem:
                    return true;
                case TextBox:
                case ToggleSwitch:
                case CheckBox:
                case ComboBox:
                case NumericUpDown:
                case CalendarDatePicker:
                    return false;
                case Button b:
                    return b.Classes.Contains("nav") || b.Classes.Contains("open") || b.Classes.Contains("seg") || b.Classes.Contains("previewexit")
                           || b.Classes.Contains("back") || b.Classes.Contains("forward") || b.Name is "BackButton" or "ForwardButton" or "SidebarToggle";
            }
        }
        return true;
    }
}
