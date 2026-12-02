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
        MenuItem Item(string text, string? keys, Action run, bool enabled = true)
        {
            var item = new MenuItem { Header = text, IsEnabled = enabled, Command = new TypingMenu.Relay(run) };
            if (keys is not null) item.InputGesture = KeyGesture.Parse(MacSupport.IsMac ? keys.Replace("Ctrl", "Cmd") : keys);
            return item;
        }
        menu.Items.Add(Item("Open", "Enter", () => vm.OpenCommand.Execute(row)));
        menu.Items.Add(Item("Print", "Ctrl+P", () => { vm.Selected = row; vm.PrintSelectedCommand.Execute(null); }));
        menu.Items.Add(Item("Copy PDF", null, () => _ = vm.CopyPdfAsync(row), row.IsFinal));
        menu.Items.Add(Item("WhatsApp", null, () => _ = vm.WhatsAppAsync(row), row.IsFinal));
        if (!vm.IsViewOnly)
        {
            menu.Items.Add(new Separator());
            menu.Items.Add(Item("Duplicate", null, () => vm.DuplicateCommand.Execute(row), row.CanDuplicate));
            if (vm.ProformaOn && !row.IsProforma) menu.Items.Add(Item("Make proforma", null, () => _ = vm.MakeProformaAsync(row), row.IsFinal));
            if (vm.TrackOutcomes && row.IsFinal && !row.IsProforma)
            {
                var outcome = new MenuItem { Header = "Mark Won / Lost" };
                outcome.Items.Add(Item("Won", null, () => _ = vm.SetOutcomeAsync(row, QuotationOutcome.Won)));
                outcome.Items.Add(Item("Lost", null, () => _ = vm.SetOutcomeAsync(row, QuotationOutcome.Lost)));
                outcome.Items.Add(Item("Open (not decided)", null, () => _ = vm.SetOutcomeAsync(row, QuotationOutcome.Open)));
                menu.Items.Add(outcome);
            }
        }
        menu.Items.Add(new Separator());
        menu.Items.Add(Item("Customer history", null, () => _ = vm.ShowCustomerHistoryAsync(row)));
        return menu;
    }
}
