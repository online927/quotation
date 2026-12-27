using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Quotation.Core.Domain;
using Quotation.Desktop.Controls;
using Quotation.Desktop.Services;
using Quotation.Desktop.ViewModels;

namespace Quotation.Desktop.Views;

public partial class QuotationListView : UserControl
{
    public QuotationListView()
    {
        InitializeComponent();
        FirstRows.Watch(this, List); // AN-10 (Round 56)
        DataContextChanged += (_, _) =>
        {
            // AN-4: the stamp button
            if (DataContext is QuotationListViewModel vm)
                vm.Moment += m => { if (m is Moments.SealOn or Moments.SealOff) Marks.Stamp(ListSealButton, m == Moments.SealOn); };
        };
        // SM-2 (Round 50): Alt+S (either Alt) turns the list's Seal on / off
        AddHandler(KeyDownEvent, (_, e) =>
        {
            if (e.Key == Key.S && AltKey.IsAlt(e.KeyModifiers) && DataContext is QuotationListViewModel { CanSeal: true } sealing)
            {
                sealing.ToggleSealCommand.Execute(null);
                e.Handled = true;
            }
        }, RoutingStrategies.Tunnel);
        // QH-1 (Round 48): reaching the end of Quotation History loads the next 300 by itself
        List.AddHandler(ScrollViewer.ScrollChangedEvent, (_, _) =>
        {
            if (DataContext is not QuotationListViewModel { HasMore: true, LoadingMore: false } vm) return;
            if (List.FindDescendantOfType<ScrollViewer>() is not { } scroller) return;
            if (scroller.Offset.Y + scroller.Viewport.Height >= scroller.Extent.Height - 60) vm.LoadMoreCommand.Execute(null);
        });
        SearchBox.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Down && List.ItemCount > 0)
            {
                List.SelectedIndex = Math.Max(0, List.SelectedIndex);
                List.Focus();
                e.Handled = true;
            }
        };
        List.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter && DataContext is QuotationListViewModel vm)
            {
                vm.OpenCommand.Execute(null);
                e.Handled = true;
            }
        };
        List.DoubleTapped += (_, _) => (DataContext as QuotationListViewModel)?.OpenCommand.Execute(null);
        List.AddHandler(PointerPressedEvent, OnRowRightClick, RoutingStrategies.Tunnel); // RM-2 (D)
        AddHandler(KeyDownEvent, (_, e) =>
        {
            if (e.Key == Key.Escape && DataContext is QuotationListViewModel { HistoryPanel.IsOpen: true } vm)
            {
                vm.HistoryPanel.IsOpen = false;
                e.Handled = true;
            }
        }, RoutingStrategies.Tunnel);
        // Round 39 (K4): F2 opens the date filter's calendar (Quotation History); ← → move the day, Enter shows it, Esc closes.
        AddHandler(KeyDownEvent, (_, e) =>
        {
            if (e.Key != Key.F2 || e.KeyModifiers != KeyModifiers.None || !DateFilterBox.IsEffectivelyVisible) return;
            OpenDateFilter();
            e.Handled = true;
        }, RoutingStrategies.Tunnel);
    }

    /// <summary>F2: the date filter gets the keyboard and its calendar opens on the chosen day (today when none).</summary>
    public void OpenDateFilter()
    {
        DateFilterBox.DisplayDate = DateFilterBox.SelectedDate ?? DateTime.Today;
        DateFilterBox.Focus(NavigationMethod.Tab);
        DateFilterBox.IsDropDownOpen = true;
    }

    private void OnClearDate(object? sender, RoutedEventArgs e)
    {
        if (DataContext is QuotationListViewModel vm) vm.DateFilter = null;
    }

    protected override void OnLoaded(RoutedEventArgs e)
    {
        base.OnLoaded(e);
        SearchBox.Focus();
    }

    /// <summary>RM-2 (D): a right-click on a row chooses it and opens its menu.</summary>
    private void OnRowRightClick(object? sender, PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(this).Properties.IsRightButtonPressed || DataContext is not QuotationListViewModel vm || e.Source is not Control source) return;
        if (source.GetSelfAndVisualAncestors().OfType<ListBoxItem>().FirstOrDefault() is not { DataContext: QuotationRow row }) return;
        vm.Selected = row;
        BuildRowMenu(vm, row).ShowAt(source, showAtPointer: true);
        e.Handled = true;
    }

    /// <summary>RM-2 (D): the row's menu (tests use it too).</summary>
    public static MenuFlyout BuildRowMenu(QuotationListViewModel vm, QuotationRow row)
    {
        var menu = new MenuFlyout();
        menu.Items.Add(MenuKit.Item("Open", MenuKit.Icons.Open, () => vm.OpenCommand.Execute(row), "Enter"));
        menu.Items.Add(MenuKit.Item("Print", MenuKit.Icons.Print, () => { vm.Selected = row; vm.PrintSelectedCommand.Execute(null); }, "Ctrl+P"));
        menu.Items.Add(MenuKit.Item("Copy PDF", MenuKit.Icons.Copy, () => _ = vm.CopyPdfAsync(row), enabled: row.IsFinal));
        menu.Items.Add(MenuKit.Item("WhatsApp", MenuKit.Icons.Chat, () => _ = vm.WhatsAppAsync(row), enabled: row.IsFinal));
        if (!vm.IsViewOnly)
        {
            menu.Items.Add(new Separator());
            menu.Items.Add(MenuKit.Item("Duplicate", MenuKit.Icons.Copy, () => vm.DuplicateCommand.Execute(row), enabled: row.CanDuplicate));
            if (vm.ProformaOn && !row.IsProforma) menu.Items.Add(MenuKit.Item("Make proforma", MenuKit.Icons.FileDoc, () => _ = vm.MakeProformaAsync(row), enabled: row.IsFinal));
            if (vm.TrackOutcomes && row.IsFinal && !row.IsProforma)
            {
                var outcome = MenuKit.Item("Mark Won / Lost", MenuKit.Icons.Trophy, null);
                outcome.Items.Add(MenuKit.Item("Won", MenuKit.Icons.Check, () => _ = vm.SetOutcomeAsync(row, QuotationOutcome.Won)));
                outcome.Items.Add(MenuKit.Item("Lost", MenuKit.Icons.Ban, () => _ = vm.SetOutcomeAsync(row, QuotationOutcome.Lost)));
                outcome.Items.Add(MenuKit.Item("Open (not decided)", MenuKit.Icons.History, () => _ = vm.SetOutcomeAsync(row, QuotationOutcome.Open)));
                menu.Items.Add(outcome);
            }
        }
        menu.Items.Add(new Separator());
        menu.Items.Add(MenuKit.Item("Customer history", MenuKit.Icons.History, () => _ = vm.ShowCustomerHistoryAsync(row)));
        return menu;
    }
}
