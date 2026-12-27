using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Quotation.Contracts;
using Quotation.Desktop.Controls;
using Quotation.Desktop.ViewModels;

using Quotation.Desktop.Services;

namespace Quotation.Desktop.Views;

/// <summary>
/// Tally-style keyboard flow: customer → Other references → Enter → items. Enter moves to the next field; in the line entry
/// Product → Quantity → Rate → Disc % → Description → Enter adds the line and returns to Product
/// (Shift+Enter starts a new line inside the description).
/// In the customer and product boxes the first match is highlighted, ↑/↓ choose and Enter accepts.
/// </summary>
public partial class QuotationEditorView : UserControl
{
    public QuotationEditorView()
    {
        InitializeComponent();
        WireMotion();
        AddHandler(KeyDownEvent, OnPreviewKeyDown, RoutingStrategies.Tunnel);
        AddHandler(PointerPressedEvent, OnMiddleClick, RoutingStrategies.Tunnel);
        ProductBox.ItemPicked += (_, e) =>
        {
            if (e.Item is not ProductSearchHitDto hit || Vm is not { } vm) return;
            vm.SelectProduct(hit.Product);
            FocusLater(QtyBox);
        };
        // Edit on a line: the cursor goes to its Quantity box (never stays on the line's buttons).
        DataContextChanged += (_, _) =>
        {
            if (Vm is not { } vm) return;
            vm.PropertyChanged += (_, e) =>
            {
                // PR-1: after Approve the keyboard comes back to the page (it was on nothing, so Ctrl+P and the other
                // page shortcuts did nothing until a click).
                if (e.PropertyName == nameof(QuotationEditorViewModel.IsFinal) && vm.IsFinal)
                {
                    Dispatcher.UIThread.Post(() =>
                    {
                        if (TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement() is not Control { IsEffectivelyVisible: true })
                            Focus();
                    }, DispatcherPriority.Loaded);
                    return;
                }
                if (e.PropertyName == nameof(QuotationEditorViewModel.EditingLine)) WatchChangingItem(vm);
                if (e.PropertyName == nameof(QuotationEditorViewModel.EditingLine) && vm.InListEditing)
                {
                    // Round 39 (IE-1): in the list itself: the cursor in the line's Qty (or the gear's first column).
                    if (vm.StepColumns.FirstOrDefault() == "Name" && vm.EditingLine is { } naming) naming.IsChangingItem = true; // GS-3
                    FocusInline(InlineName(vm.StepColumns.FirstOrDefault()) ?? "InlineQtyBox");
                    return;
                }
                if (e.PropertyName != nameof(QuotationEditorViewModel.EditingLine) || vm.EditingLine is null) return;
                // With the gear on columns, the cursor goes straight to the first chosen column's box.
                if (vm.StepColumns.FirstOrDefault() is { } column) OnFocusEntry(column);
                else FocusLater(QtyBox);
            };
            // After a line is saved: a new line (Product), or with the gear on the next line in the chosen box.
            vm.FocusEntry += OnFocusEntry;
        };
        // A list pasted into the Product box opens the pasted-list box; a single line is typed in as usual.
        ProductBox.InputBox.AddHandler(TextBox.PastingFromClipboardEvent, OnProductPasting, RoutingStrategies.Bubble);
        RateBox.AddHandler(TextBox.PastingFromClipboardEvent, OnRatePasting, RoutingStrategies.Bubble);
        QtyBox.AddHandler(TextBox.PastingFromClipboardEvent, OnQtyPasting, RoutingStrategies.Bubble);
        DiscountBox.AddHandler(TextBox.PastingFromClipboardEvent, OnDiscountPasting, RoutingStrategies.Bubble);
        DescriptionBox.AddHandler(TextBox.PastingFromClipboardEvent, OnDescriptionPasting, RoutingStrategies.Bubble);
        DeliveryBox.AddHandler(TextBox.PastingFromClipboardEvent, OnDeliveryPasting, RoutingStrategies.Bubble);
        DeliveryBox.AddHandler(PointerWheelChangedEvent, OnDeliveryWheel, RoutingStrategies.Tunnel); // DW-1
        PackingBox.AddHandler(PointerWheelChangedEvent, OnPackingWheel, RoutingStrategies.Tunnel); // PW-1
        LinesList.PointerMoved += OnLinesPointerMoved;
        LinesList.AddHandler(PointerPressedEvent, OnLineRightClick, RoutingStrategies.Tunnel); // RM-1 (2)
        FoldedCustomerName.AddHandler(PointerPressedEvent, OnCustomerRightClick, RoutingStrategies.Tunnel); // RM-2 (C)
        CustomerLabel.AddHandler(PointerPressedEvent, OnCustomerRightClick, RoutingStrategies.Tunnel);
        // Round 39 (IE-1): the item search inside a row (changing a line in the list) picks another Tally item.
        LinesList.ContainerPrepared += (_, e) =>
        {
            if (e.Container.GetVisualDescendants().OfType<SearchPicker>().FirstOrDefault(p => p.Name == "InlineProductBox") is { } inline)
            {
                Wire(inline);
                WireInlineBoxes(e.Container);
            }
            else e.Container.Loaded += (_, _) =>
            {
                if (e.Container.GetVisualDescendants().OfType<SearchPicker>().FirstOrDefault(p => p.Name == "InlineProductBox") is { } later) Wire(later);
                WireInlineBoxes(e.Container);
            };
        };
        LinesList.PointerReleased += (_, _) => EndDrag();
        LinesList.PointerCaptureLost += (_, _) => EndDrag();
        CustomerBox.ItemPicked += async (_, e) =>
        {
            if (e.Item is not CustomerSearchHitDto hit || Vm is not { } vm) return;
            // After the party comes the reference (Other references), then the items.
            if (await vm.PickCustomerAsync(hit.Customer.Id)) FocusLater(OtherRefBox);
        };
    }

    private QuotationEditorViewModel? Vm => DataContext as QuotationEditorViewModel;

    private readonly HashSet<SearchPicker> _wired = [];

    /// <summary>Round 39 (IE-1): a picked item replaces the line's item; the typed values stay.</summary>
    private void Wire(SearchPicker picker)
    {
        if (!_wired.Add(picker)) return;
        picker.ItemPicked += (_, e) =>
        {
            if (e.Item is not ProductSearchHitDto hit || Vm is not { } vm) return;
            vm.ChangeEditingItem(hit.Product);
            // GS-3 (Round 53): with the gear's "Item name" on, the next chosen box (or, as the last one, the next line).
            if (vm.StepColumns.Contains("Name")) StepAfterInline(vm, "Name");
            else FocusInline("InlineQtyBox");
        };
    }

    /// <summary>Round 39 (IE-1): a box of the line being changed in the list ("InlineQtyBox" …), focused with its text selected.</summary>
    /// <summary>
    /// NC-1 (Round 55): a click on the number ticket copies the number; right-click offers "Copy number". A provisional
    /// number (not saved yet) is not final, so nothing is copied.
    /// </summary>
    private void OnNumberTicketReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (Vm is not { } vm || sender is not Control ticket) return;
        if (e.InitialPressMouseButton == MouseButton.Right)
        {
            var menu = new ContextMenu();
            menu.Items.Add(MenuKit.Item("Copy number", MenuKit.Icons.Copy, () => _ = CopyNumberAsync(vm), enabled: vm.Number is not null));
            menu.Open(ticket);
            e.Handled = true;
            return;
        }
        if (e.InitialPressMouseButton != MouseButton.Left) return;
        _ = CopyNumberAsync(vm);
        e.Handled = true;
    }

    private async Task CopyNumberAsync(QuotationEditorViewModel vm)
    {
        if (vm.Number is not { Length: > 0 } number)
        {
            vm.ShowNotice("The number is given when you save");
            return;
        }
        if (TopLevel.GetTopLevel(this)?.Clipboard is not { } clipboard) return;
        await clipboard.SetTextAsync(number);
        vm.ShowNotice("Copied: " + number);
    }

    /// <summary>CI-2 (Round 50): "Copy" beside the GSTIN in the customer details card.</summary>
    private async void OnCopyDetail(object? sender, RoutedEventArgs e)
    {
        if (sender is not Control { DataContext: CustomerDetailRow row } || Vm is not { } vm) return;
        if (TopLevel.GetTopLevel(this)?.Clipboard is not { } clipboard || row.Value.Length == 0) return;
        await clipboard.SetTextAsync(row.Value);
        vm.ShowNotice($"{row.Label} copied.");
    }

    /// <summary>GS-3: after a chosen gear column of a line changed in the list: the next chosen box, or the next line.</summary>
    private void StepAfterInline(QuotationEditorViewModel vm, string column)
    {
        if (vm.NextStepColumn(column) is { } next)
        {
            if (next == "Name" && vm.EditingLine is { } line) line.IsChangingItem = true;
            FocusInline(InlineName(next) ?? "InlineQtyBox");
        }
        else vm.SaveLineCommand.Execute(null);
    }

    private QuotationLineViewModel? _watchedLine;

    /// <summary>
    /// IN-1 (Round 55): a click on the item's name (or Shift+Tab from Qty) of a line changed in the list opens the item
    /// search with the name in it, selected, and the cursor there (it opened empty, so the name seemed gone).
    /// </summary>
    private void WatchChangingItem(QuotationEditorViewModel vm)
    {
        if (_watchedLine is not null) _watchedLine.PropertyChanged -= OnWatchedLineChanged;
        _watchedLine = vm.InListEditing ? vm.EditingLine : null;
        if (_watchedLine is not null) _watchedLine.PropertyChanged += OnWatchedLineChanged;
    }

    private void OnWatchedLineChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(QuotationLineViewModel.IsChangingItem) && sender is QuotationLineViewModel { IsChangingItem: true })
            FocusInline("InlineProductBox");
    }

    /// <summary>IL-1: the order Enter walks through the boxes of a line changed in the list.</summary>
    // LE-1 (Round 55): Enter stops at Description (it updates the line), like the boxes below; Delivery is reached with Tab or the mouse.
    private static readonly string[] InlineOrder = ["InlineQtyBox", "InlineRateBox", "InlineDiscountBox", "InlineDescriptionBox"];

    private bool FocusInline(string name)
    {
        if (Vm is not { InListEditing: true, EditingLine: { } line } vm) return false;
        var at = vm.Lines.IndexOf(line);
        Dispatcher.UIThread.Post(() =>
        {
            if (LinesList.ContainerFromIndex(at) is not { } row) return;
            var target = row.GetVisualDescendants().OfType<Control>().FirstOrDefault(c => c.Name == name);
            if (target is null) return;
            target.BringIntoView();
            if (target is SearchPicker picker)
            {
                // IN-1 (Round 55): the item's name stays in the box (all selected: typing replaces it and searches).
                if (!string.IsNullOrEmpty(vm.ProductSearchText)) picker.Text = vm.ProductSearchText;
                picker.InputBox.Focus(NavigationMethod.Tab);
                picker.InputBox.SelectAll();
                return;
            }
            var input = target as TextBox ?? target.GetVisualDescendants().OfType<TextBox>().FirstOrDefault();
            if (input is null) { target.Focus(); return; }
            input.Focus(NavigationMethod.Tab);
            SelectForTyping(input);
        }, DispatcherPriority.Background);
        return true;
    }

    /// <summary>
    /// DS-1 (Round 48): a box reached by the gear steps or Enter: numbers and names are selected (typing replaces them); a
    /// Description box gets the cursor at the END of its text with nothing selected (descriptions are added to).
    /// </summary>
    internal static void SelectForTyping(TextBox input)
    {
        if (input.Name is "DescriptionBox" or "InlineDescriptionBox" || input.AcceptsReturn)
        {
            var end = input.Text?.Length ?? 0;
            input.SelectionStart = input.SelectionEnd = end;
            input.CaretIndex = end;
            return;
        }
        input.SelectAll();
    }

    private bool _rowsLookApplied;

    protected override void OnLoaded(RoutedEventArgs e)
    {
        base.OnLoaded(e);
        if (!_rowsLookApplied && Vm is { } page)
        {
            _rowsLookApplied = true;
            ItemRowsLook.Apply(this, LinesList, page.BiggerItemRows);
        }
        if (Vm?.CustomerId is null) CustomerBox.Focus();
        else ProductBox.Focus();
    }

    /// <summary>Insert or Alt+C: the cursor in the Customer box (the buyer box opens first when it is folded).</summary>
    /// <summary>A delivery time picked from the list: close it and go back to typing (Round 35).</summary>
    /// <summary>
    /// A delivery time picked in the list. The list lives in a pop-up outside this page, so the page's command cannot be
    /// reached from it by binding: the choice is handed to the page here.
    /// </summary>
    private void OnDeliveryPicked(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (sender is Button { Content: string choice } && Vm is { } vm) vm.PickDeliveryCommand.Execute(choice);
        DeliveryPickButton.Flyout?.Hide();
        DeliveryBox.Focus();
        DeliveryBox.CaretIndex = DeliveryBox.Text?.Length ?? 0;
    }

    /// <summary>Round 39 (Z8): Enter adds the note, Shift+Enter starts a new line in it, Esc leaves the box.</summary>
    private void OnNewNoteKeyDown(object? sender, KeyEventArgs e)
    {
        if (sender is not TextBox box || Vm is not { } vm) return;
        if (e.Key == Key.Enter && e.KeyModifiers.HasFlag(KeyModifiers.Shift))
        {
            var at = box.CaretIndex;
            box.Text = (box.Text ?? "").Insert(at, "\n");
            box.CaretIndex = at + 1;
            e.Handled = true;
        }
        else if (e.Key == Key.Enter)
        {
            vm.AddNoteCommand.Execute(null);
            e.Handled = true;
        }
        else if (e.Key == Key.Escape)
        {
            Focus();
            e.Handled = true;
        }
    }

    /// <summary>The ✕ at the top of the gear menu closes it (Round 35).</summary>
    private void OnStepMenuClose(object? sender, Avalonia.Interactivity.RoutedEventArgs e) => StepGearButton.Flyout?.Hide();

    public void FocusCustomerBox()
    {
        if (Vm is { HeaderCollapsed: true } folded)
        {
            folded.HeaderCollapsed = false;
            Dispatcher.UIThread.Post(() => FocusPicker(CustomerBox), DispatcherPriority.Loaded);
            return;
        }
        FocusPicker(CustomerBox);
    }

    private static void FocusPicker(SearchPicker box)
    {
        if (!box.IsEffectivelyEnabled || !box.IsEffectivelyVisible) return; // e.g. an approved quotation
        box.BringIntoView();
        box.InputBox.Focus(NavigationMethod.Tab);
        box.InputBox.SelectAll();
    }

    /// <summary>
    /// MC-1: a middle click (wheel press) anywhere on the quotation page approves, like Ctrl+Enter — not inside a typing
    /// box, and only when the user has "Middle click approves" on (My Settings) and Approve is possible.
    /// </summary>
    private void OnMiddleClick(object? sender, PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(this).Properties.IsMiddleButtonPressed) return;
        if (e.Source is Control c && (c is TextBox || c.FindAncestorOfType<TextBox>() is not null)) return;
        // AB-3 (Round 50): the middle click does what the green Save does (approve + PDF), only when there is something to approve.
        if (Vm is not { } vm || !vm.MiddleClickApproves || !(vm.CanApprove || (vm.IsFinal && vm.IsDirty)) || !vm.CanAct || !vm.CanSaveAsPdf) return;
        e.Handled = true;
        vm.SaveAsPdfCommand.Execute(null);
    }

    private void OnPreviewKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Source is not Control source) return;
        // CT-2: Ctrl+C on selected text of an added line copies it, with a corner message.
        if (e.Key == Key.C && e.KeyModifiers == MacSupport.Command && source is SelectableTextBlock { SelectedText.Length: > 0 } selectable
            && Vm is { } copying && TopLevel.GetTopLevel(this)?.Clipboard is { } clipboard)
        {
            var picked = selectable.SelectedText;
            _ = clipboard.SetTextAsync(picked);
            copying.ShowNotice("Copied: " + (picked.Length > 60 ? picked[..57] + "…" : picked).Replace('\n', ' '));
            e.Handled = true;
            return;
        }
        if (e.Key == Key.Escape && Vm is { IsDetailsOpen: true } details)
        {
            details.IsDetailsOpen = false;
            e.Handled = true;
            return;
        }
        if (e.Key == Key.Escape && Vm is { IsHistoryOpen: true } history)
        {
            history.IsHistoryOpen = false;
            e.Handled = true;
            return;
        }
        if (e.Key == Key.P && AltKey.IsAlt(e.KeyModifiers))
        {
            // Alt+P (either Alt key): straight to Packing & Forwarding, its amount selected to type over.
            FocusPacking();
            AltKey.SwallowTypedLetter(this, e.KeyModifiers);
            e.Handled = true;
            return;
        }
        // SK-1: Alt+S (either Alt key, ⌥S on a Mac) turns the seal on / off when you may seal this quotation.
        if (e.Key == Key.S && AltKey.IsAlt(e.KeyModifiers) && Vm is { } sealing)
        {
            AltKey.SwallowTypedLetter(this, e.KeyModifiers);
            if (sealing.CanSeal) sealing.SealPdf = !sealing.SealPdf;
            e.Handled = true;
            return;
        }
        // Round 39 (Z8): Alt+N opens the notes and puts the cursor in "Write a note…".
        if (e.Key == Key.N && AltKey.IsAlt(e.KeyModifiers) && Vm is { NotesOn: true } noting)
        {
            AltKey.SwallowTypedLetter(this, e.KeyModifiers);
            noting.OpenNotesCommand.Execute(null);
            e.Handled = true;
            return;
        }
        // Round 39 (K5): Alt+D removes the highlighted line (with Undo).
        if (e.Key == Key.D && AltKey.IsAlt(e.KeyModifiers) && Vm is { } deleting)
        {
            AltKey.SwallowTypedLetter(this, e.KeyModifiers);
            if (deleting.RemovePickedLine()) ScrollToHighlight();
            e.Handled = true;
            return;
        }
        // Alt+C: the Customer box (also Insert, anywhere in the window); Alt+I: the Product box to add an item (either Alt key).
        if (AltKey.IsAlt(e.KeyModifiers) && e.Key is Key.C or Key.I)
        {
            AltKey.SwallowTypedLetter(this, e.KeyModifiers);
            if (e.Key == Key.C) FocusCustomerBox();
            else FocusPicker(ProductBox);
            e.Handled = true;
            return;
        }
        // EK-1: Ctrl+End (⌘End on a Mac) in any box of the line being typed = the Add line / Update button.
        if (e.Key == Key.End && e.KeyModifiers == MacSupport.Command && Vm is { CanEditContent: true } ending && InLineEntry(source)
            && source.FindAncestorOfType<SearchPicker>(includeSelf: true) is not { IsDropDownOpen: true })
        {
            if (source.FindAncestorOfType<NumericUpDown>(includeSelf: true) is { Text: { } typed } number && decimal.TryParse(typed, out var typedValue))
                number.Value = typedValue;
            ending.SaveLineCommand.Execute(null);
            e.Handled = true;
            return;
        }
        // Round 40 (ED-1) + HK-1: Home goes to the Product box to add an item — from outside a typing box, from a number box
        // at once, from a text box when the cursor is already at the start (the first Home goes to the start as usual).
        if (e.Key == Key.Home && e.KeyModifiers == KeyModifiers.None && HomeGoesToProduct(source))
        {
            HomeToProduct();
            e.Handled = true;
            return;
        }
        // Round 38 (Q5): Ctrl+D copies the picked line just below; Ctrl+↑ / Ctrl+↓ move it (⌘ on a Mac).
        if (e.KeyModifiers == MacSupport.Command && e.Key is Key.D or Key.Up or Key.Down && Vm is { } lines
            && source.FindAncestorOfType<SearchPicker>(includeSelf: true) is not { IsDropDownOpen: true })
        {
            if (e.Key == Key.D) lines.DuplicateLineCommand.Execute(null);
            else lines.MoveLineStep(e.Key == Key.Up ? -1 : 1);
            e.Handled = true;
            return;
        }
        var picker = source.FindAncestorOfType<SearchPicker>(includeSelf: true);

        // Round 39 (IE-1): inside a line changed in the list: Enter updates it (Shift+Enter is a new line in its description),
        // Shift+Tab from Qty opens the item search.
        if (source.FindAncestorOfType<Grid>(includeSelf: true) is { } host && host.FindAncestorOfType<Grid>(includeSelf: true) is not null
            && source.GetSelfAndVisualAncestors().OfType<Grid>().Any(g => g.Classes.Contains("inlineedit")) && Vm is { InListEditing: true } inlineVm)
        {
            var inPicker = source.FindAncestorOfType<SearchPicker>(includeSelf: true);
            // GS-3 (Round 53): the gear's chosen columns: Enter in a chosen box goes to the next chosen box of the line, after
            // the last one it updates the line (the next line opens in the first chosen box), as in the boxes below.
            if (e.Key == Key.Enter && e.KeyModifiers == KeyModifiers.None && inlineVm.StepColumns.Count > 0)
            {
                var names = source.GetSelfAndVisualAncestors().OfType<Control>().Select(c => c.Name).Where(n => n is not null).ToHashSet();
                if (inlineVm.StepColumns.FirstOrDefault(k => InlineName(k) is { } n && names.Contains(n)) is { } gearColumn
                    && (inPicker is null || (!inPicker.IsDropDownOpen && gearColumn == "Name")))
                {
                    if (gearColumn == "Name" && inlineVm.EditingLine is { } kept) kept.IsChangingItem = false; // Enter keeps the item
                    StepAfterInline(inlineVm, gearColumn);
                    e.Handled = true;
                    return;
                }
            }
            // IN-1 (Round 55): Enter in the item search with the list closed and the name unchanged keeps the item.
            if (e.Key == Key.Enter && e.KeyModifiers == KeyModifiers.None && inPicker is { HandlesEnter: false } && inlineVm.EditingLine is { IsChangingItem: true } same
                && string.Equals(inPicker.Text?.Trim(), inlineVm.ProductSearchText?.Trim(), StringComparison.OrdinalIgnoreCase))
            {
                same.IsChangingItem = false;
                FocusInline("InlineQtyBox");
                e.Handled = true;
                return;
            }
            if (e.Key == Key.Enter && e.KeyModifiers == KeyModifiers.None && inPicker is null)
            {
                // IL-1 (Round 50) / LE-1 (Round 55): Enter goes to the next box like the boxes below (Qty → Rate → Disc. % →
                // Description); Enter in Description (the last one) updates the line (Ctrl+End or Update do it from any box).
                var at = source.GetSelfAndVisualAncestors().OfType<Control>().Select(c => Array.IndexOf(InlineOrder, c.Name)).FirstOrDefault(i => i >= 0, -1);
                if (at >= 0 && at < InlineOrder.Length - 1 && FocusInline(InlineOrder[at + 1]))
                {
                    e.Handled = true;
                    return;
                }
                inlineVm.SaveLineCommand.Execute(null);
                e.Handled = true;
                return;
            }
            if (e.Key == Key.Tab && e.KeyModifiers == KeyModifiers.Shift
                && source.FindAncestorOfType<NumericUpDown>(includeSelf: true) is { Name: "InlineQtyBox" } && inlineVm.EditingLine is { } swap)
            {
                swap.IsChangingItem = true;
                FocusInline("InlineProductBox");
                e.Handled = true;
                return;
            }
            if (e.Key == Key.Escape && inPicker is { IsDropDownOpen: false } && inlineVm.EditingLine is { IsChangingItem: true } keep)
            {
                keep.IsChangingItem = false; // the old item stays
                FocusInline("InlineQtyBox");
                e.Handled = true;
                return;
            }
        }

        // Round 39 (KL-1): outside the typing boxes ↓ / ↑ walk the item lines, Enter edits the highlighted one and Esc
        // first removes the highlight (only then does Esc go Back).
        var typing = source is TextBox || source.FindAncestorOfType<TextBox>() is not null || picker is not null;
        if (Vm is { IsPasteOpen: false, IsInvoiceOpen: false } walker && !typing && e.KeyModifiers == KeyModifiers.None
            && source.FindAncestorOfType<Button>(includeSelf: true) is null)
        {
            if (e.Key is Key.Down or Key.Up && walker.Lines.Count > 0)
            {
                walker.MoveHighlight(e.Key == Key.Down ? 1 : -1);
                ScrollToHighlight();
                e.Handled = true;
                return;
            }
            if (e.Key == Key.Enter && walker.SelectedLine is { } chosen && walker.EditingLine is null && walker.CanEditContent)
            {
                walker.EditLineCommand.Execute(chosen);
                e.Handled = true;
                return;
            }
            if (e.Key == Key.Escape && walker.EditingLine is null && walker.SelectedLine is not null)
            {
                walker.SelectedLine = null;
                e.Handled = true;
                return;
            }
        }

        if (e.Key == Key.Escape && Vm is { IsInvoiceOpen: true } invoices)
        {
            invoices.CloseInvoicesCommand.Execute(null);
            e.Handled = true;
            return;
        }
        if (e.Key == Key.Escape && Vm is { IsPasteOpen: true } pasting)
        {
            if (picker is { IsDropDownOpen: true }) return;
            pasting.ClosePasteListCommand.Execute(null);
            ProductBox.Focus();
            e.Handled = true;
            return;
        }
        if (Vm is { IsPasteOpen: true } && e.Key == Key.Enter && PasteOverlay.IsVisualAncestorOf(source))
        {
            // Inside the pasted-list box Enter belongs to its own controls (a search box, a list, the Add button).
            return;
        }
        if (e.Key == Key.Escape)
        {
            // An open list closes first; the next Esc cancels editing of a line.
            if (picker is { IsDropDownOpen: true }) return;
            if (Vm?.EditingLine is { } edited)
            {
                Vm.CancelEntryCommand.Execute(null);
                Vm.SelectedLine = edited; // Round 39 (KL-1): the line stays highlighted; ↓ / ↑ go on from it
                Focus();
                e.Handled = true;
                return;
            }
            // Round 39 (KL-1): Esc in an empty entry box leaves it, so ↓ / ↑ can walk the lines; the next Esc goes Back.
            if (Vm is { Lines.Count: > 0, EntryProduct: null } && typing && string.IsNullOrEmpty(Vm.ProductSearchText)
                && (picker == ProductBox || EntryBoxes().Contains(source.FindAncestorOfType<TextBox>(includeSelf: true))))
            {
                Focus();
                e.Handled = true;
            }
            return;
        }
        if (e.Key != Key.Enter || e.KeyModifiers != KeyModifiers.None) return;

        Control owner;
        if (picker is not null)
        {
            // The box accepts the highlighted match itself.
            if (picker.HandlesEnter) return;
            if (picker == ProductBox && Vm is { EntryProduct: null, EditingLine: null } done && string.IsNullOrWhiteSpace(done.ProductSearchText)
                && done.Lines.Count > 0 && !picker.IsDropDownOpen)
            {
                // Round 39 (K2): Enter on an empty Product box = done with the items: P&F → Remarks → Approve.
                if (!FocusPackingStep()) FocusApprove();
                e.Handled = true;
                return;
            }
            if (picker == ProductBox && Vm is { EntryProduct: null } vm && !string.IsNullOrWhiteSpace(vm.ProductSearchText))
            {
                // Text typed but no product chosen: show the matches again instead of moving on.
                picker.SearchNow();
                e.Handled = true;
                return;
            }
            owner = picker.InputBox;
        }
        else
        {
            if (source == DescriptionBox)
            {
                // Last field of the line: Enter adds the line (Shift+Enter is a new line in the description); with the gear
                // on, a changed line opens the next one.
                Vm?.SaveLineCommand.Execute(null);
                e.Handled = true;
                return;
            }
            // Round 39 (K2): Enter in Remarks goes on to Approve (Shift+Enter is a new line in it).
            if (source == RemarksBox && FocusApprove())
            {
                e.Handled = true;
                return;
            }
            // Let other multi-line boxes (remarks, terms …) handle Enter themselves.
            if (source is TextBox { AcceptsReturn: true }) return;
            // A button with the cursor on it (Approve after Enter in P&F, Save as PDF …): Enter presses it.
            if (source.FindAncestorOfType<Button>(includeSelf: true) is not null) return;
            owner = source.FindAncestorOfType<NumericUpDown>(includeSelf: true) as Control ?? source;
        }

        if (owner == OtherRefBox)
        {
            // The other reference boxes are reached with Tab or the mouse; Enter folds the header and goes on to the items.
            Vm?.FoldHeader();
            ProductBox.Focus();
            e.Handled = true;
            return;
        }
        if (owner is NumericUpDown n && n.Text is { } text && decimal.TryParse(text, out var value)) n.Value = value;
        // Gear on columns: Enter in a chosen box goes to the next chosen box of the line; after the last one it saves the
        // line and opens the next line in the first chosen box.
        if (Vm is { EditingLine: not null } stepping &&
            stepping.StepColumns.FirstOrDefault(k => StepBox(k) == owner ||
                (k == "Name" && owner == ProductBox.InputBox && stepping.EntryProduct is not null)) is { } column)
        {
            if (stepping.NextStepColumn(column) is { } nextColumn) OnFocusEntry(nextColumn);
            else stepping.SaveLineCommand.Execute(null);
            e.Handled = true;
            return;
        }
        if (owner == DiscountBox)
        {
            DescriptionBox.Focus();
            DescriptionBox.CaretIndex = DescriptionBox.Text?.Length ?? 0;
            e.Handled = true;
            return;
        }
        if (owner == PackingBox && (FocusRemarks() || FocusApprove()))
        {
            e.Handled = true;
            return;
        }

        var next = KeyboardNavigationHandler.GetNext(owner, NavigationDirection.Next);
        if (next is Control c)
        {
            c.Focus();
            e.Handled = true;
        }
    }

    /// <summary>The box of a gear column ("Rate" → the Rate box); null for Off and the whole line.</summary>
    private Control? StepBox(string mode) => mode switch
    {
        "Name" => ProductBox,
        "Description" => DescriptionBox,
        "Quantity" => QtyBox,
        "Rate" => RateBox,
        "Discount" => DiscountBox,
        _ => null,
    };

    /// <summary>After a line is saved: the cursor in the box the gear asks for (the whole line: Quantity), or a new line.</summary>
    private static string? InlineName(string? column) => column switch
    {
        "Name" => "InlineProductBox",
        "Description" => "InlineDescriptionBox",
        "Quantity" => "InlineQtyBox",
        "Rate" => "InlineRateBox",
        "Discount" => "InlineDiscountBox",
        _ => null,
    };

    private void OnFocusEntry(string box)
    {
        if (box == "Line")
        {
            // Round 40 (ED-1): back on the line that was changed; the page does not move to the Product box.
            Dispatcher.UIThread.Post(() =>
            {
                Focus();
                ScrollToHighlight();
            }, DispatcherPriority.Background);
            return;
        }
        if (Vm is { InListEditing: true } listed && box != "Product")
        {
            if (box == "Name" && listed.EditingLine is { } changing) changing.IsChangingItem = true;
            FocusInline(InlineName(box) ?? "InlineQtyBox");
            return;
        }
        Control target = box == "Product" ? ProductBox : StepBox(box) ?? QtyBox;
        Avalonia.Threading.Dispatcher.UIThread.Post(() =>
        {
            if (target == ProductBox)
            {
                ProductBox.InputBox.Focus();
                return;
            }
            target.BringIntoView();
            var input = target as TextBox ?? target.GetVisualDescendants().OfType<TextBox>().FirstOrDefault();
            if (input is null)
            {
                target.Focus();
                return;
            }
            input.Focus(NavigationMethod.Tab);
            SelectForTyping(input);
        }, Avalonia.Threading.DispatcherPriority.Background);
    }

    /// <summary>The line entry boxes (Quantity, Rate, Disc. %, Description), for Esc (Round 39).</summary>
    /// <summary>EK-1: a box of the line being typed (below the list, or a line changed in the list itself).</summary>
    private bool InLineEntry(Control source)
    {
        if (source.GetSelfAndVisualAncestors().OfType<Grid>().Any(g => g.Classes.Contains("inlineedit"))) return true;
        var box = source.FindAncestorOfType<TextBox>(includeSelf: true);
        return box is not null && (box == ProductBox.InputBox || box == DeliveryBox || EntryBoxes().Contains(box));
    }

    /// <summary>HK-1: whether Home from here goes to the Product box (instead of the start of the text).</summary>
    private bool HomeGoesToProduct(Control source)
    {
        if (Vm is not { IsPasteOpen: false, IsInvoiceOpen: false, CanEditContent: true }) return false;
        if (source.FindAncestorOfType<SearchPicker>(includeSelf: true) is { } picker && (picker == ProductBox || picker.IsDropDownOpen)) return false;
        if (source.FindAncestorOfType<NumericUpDown>(includeSelf: true) is not null) return true; // Quantity, Rate, Disc. %, P&F
        if (source.FindAncestorOfType<TextBox>(includeSelf: true) is not { } box) return true;   // the lines, a button, the page
        return box.SelectionStart == box.SelectionEnd && box.CaretIndex == 0;                     // a second Home at the start
    }

    /// <summary>
    /// HK-1: Home → the Product box. A line open for change closes when nothing was changed in it; with a change it stays
    /// open and a corner message says how to keep or leave it. Also used by the window when the keyboard is on nothing.
    /// </summary>
    public void HomeToProduct()
    {
        if (Vm is not { } vm || !vm.CanEditContent) return;
        if (vm.EditingLine is not null && !vm.LeaveUnchangedLine())
        {
            vm.ShowNotice("Update the line first (Enter or Ctrl+End), or Esc to leave it.");
            return;
        }
        FocusPicker(ProductBox);
    }

    private IEnumerable<TextBox?> EntryBoxes() =>
        new Control[] { QtyBox, RateBox, DiscountBox, DescriptionBox }.Select(c => c as TextBox ?? c.GetVisualDescendants().OfType<TextBox>().FirstOrDefault());

    /// <summary>The highlighted line is scrolled into view (Round 39, KL-1).</summary>
    private void ScrollToHighlight()
    {
        if (Vm?.SelectedLine is not { } line) return;
        var at = Vm.Lines.IndexOf(line);
        Dispatcher.UIThread.Post(() => LinesList.ContainerFromIndex(at)?.BringIntoView(), DispatcherPriority.Loaded);
    }

    /// <summary>Round 39 (K2): P&amp;F when it can be typed in; false otherwise.</summary>
    private bool FocusPackingStep()
    {
        if (!PackingBox.IsEffectivelyEnabled || !PackingBox.IsEffectivelyVisible) return false;
        FocusPacking();
        return true;
    }

    /// <summary>Round 39 (K2): after P&amp;F the cursor goes to Remarks (when the remarks are shown and can be changed).</summary>
    private bool FocusRemarks()
    {
        if (!RemarksBox.IsEffectivelyEnabled || !RemarksBox.IsEffectivelyVisible || RemarksBox.IsReadOnly) return false;
        RemarksBox.BringIntoView();
        RemarksBox.Focus(NavigationMethod.Tab);
        RemarksBox.CaretIndex = RemarksBox.Text?.Length ?? 0;
        return true;
    }

    /// <summary>Alt+P: the cursor in the Packing &amp; Forwarding box with its amount selected (when it can be changed).</summary>
    public void FocusPacking()
    {
        if (!PackingBox.IsEffectivelyEnabled || !PackingBox.IsEffectivelyVisible) return;
        PackingBox.BringIntoView();
        PackingBox.Focus(NavigationMethod.Tab);
        if (PackingBox.GetVisualDescendants().OfType<TextBox>().FirstOrDefault() is { } box)
        {
            box.Focus(NavigationMethod.Tab);
            box.SelectAll();
        }
    }

    /// <summary>
    /// Enter in Packing &amp; Forwarding: the cursor goes to Approve (or Save as PDF when Approve is not available) without
    /// pressing it; Enter again approves. False when neither can be used.
    /// </summary>
    public bool FocusApprove()
    {
        var target = new[] { SaveAsPdfButton, DownloadPdfButton }
            .FirstOrDefault(b => b is { IsEffectivelyVisible: true, IsEffectivelyEnabled: true });
        if (target is null) return false;
        target.Focus(NavigationMethod.Tab); // keyboard focus: the button shows its focus ring
        return true;
    }

    private async void OnProductPasting(object? sender, RoutedEventArgs e)
    {
        if (Vm is not { CanEditContent: true } vm || TopLevel.GetTopLevel(this)?.Clipboard is not { } clipboard) return;
        e.Handled = true; // the text is put in below (one line) or goes to the pasted-list box (two or more)
        var box = ProductBox.InputBox;
        string? text;
        try { text = await clipboard.GetTextAsync(); }
        catch (Exception) { return; }
        if (string.IsNullOrEmpty(text)) return;
        await PasteIntoProductAsync(vm, box, text);
    }

    /// <summary>RM-1 (2): a right-click on an item line (not in one of its boxes) opens the line's menu.</summary>
    private void OnLineRightClick(object? sender, PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(this).Properties.IsRightButtonPressed || Vm is not { } vm || e.Source is not Control source) return;
        if (source.FindAncestorOfType<TextBox>(includeSelf: true) is not null) return; // the typing menu
        if (source.GetSelfAndVisualAncestors().OfType<Control>().Select(c => c.DataContext).OfType<QuotationLineViewModel>().FirstOrDefault() is not { } line
            || line.IsInline) return;
        if (vm.EditingLine is null) vm.SelectedLine = line;
        var menu = BuildLineMenu(vm, line);
        if (menu.Items.Count == 0) return;
        menu.ShowAt(source, showAtPointer: true);
        e.Handled = true;
    }

    /// <summary>RM-1 (2): the item line's menu (tests use it too).</summary>
    public MenuFlyout BuildLineMenu(QuotationEditorViewModel vm, QuotationLineViewModel line)
    {
        var menu = new MenuFlyout();
        void Pick() { if (vm.EditingLine is null) vm.SelectedLine = line; }
        if (vm.CanEditContent)
        {
            menu.Items.Add(MenuKit.Item("Change line", MenuKit.Icons.Pen, () => vm.EditLineCommand.Execute(line), "Enter"));
            menu.Items.Add(MenuKit.Item("Copy line below", MenuKit.Icons.Copy, () => { Pick(); vm.DuplicateLineCommand.Execute(null); }, "Ctrl+D"));
            menu.Items.Add(MenuKit.Item("Move up", MenuKit.Icons.Up, () => { Pick(); vm.MoveLineStep(-1); }, "Ctrl+Up"));
            menu.Items.Add(MenuKit.Item("Move down", MenuKit.Icons.Down, () => { Pick(); vm.MoveLineStep(1); }, "Ctrl+Down"));
            menu.Items.Add(new Separator());
            menu.Items.Add(MenuKit.Item("Discount for this line…", MenuKit.Icons.Percent, () => OpenLineAt(vm, line, "Discount")));
            menu.Items.Add(MenuKit.Item("Delivery for this line…", MenuKit.Icons.Truck, () => OpenLineAt(vm, line, "Delivery")));
        }
        if (line.HasLink)
        {
            if (menu.Items.Count > 0) menu.Items.Add(new Separator());
            menu.Items.Add(MenuKit.Item("Open product web page", MenuKit.Icons.Link, () => vm.OpenProductLink(line)));
        }
        if (vm.CanEditContent)
        {
            menu.Items.Add(new Separator());
            menu.Items.Add(MenuKit.Item("Remove line", MenuKit.Icons.Bin, () => { Pick(); if (vm.RemovePickedLine()) ScrollToHighlight(); }, "Alt+D", red: true));
        }
        return menu;
    }

    /// <summary>RM-2 (C): a right-click on the customer's name opens the customer menu.</summary>
    private void OnCustomerRightClick(object? sender, PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(this).Properties.IsRightButtonPressed || Vm is not { ShowHistoryIcon: true } vm || sender is not Control target) return;
        BuildCustomerMenu(vm).ShowAt(target, showAtPointer: true);
        e.Handled = true;
    }

    /// <summary>RM-2 (C): the customer menu (tests use it too).</summary>
    public MenuFlyout BuildCustomerMenu(QuotationEditorViewModel vm)
    {
        var menu = new MenuFlyout();
        async void Copy(string text, string what)
        {
            if (TopLevel.GetTopLevel(this)?.Clipboard is { } clipboard && text.Length > 0)
            {
                await clipboard.SetTextAsync(text);
                vm.ShowNotice($"{what} copied.");
            }
        }
        menu.Items.Add(MenuKit.Item("Customer history", MenuKit.Icons.History, () => vm.OpenHistoryCommand.Execute(null)));
        menu.Items.Add(new Separator());
        menu.Items.Add(MenuKit.Item("WhatsApp chat", MenuKit.Icons.Chat, vm.CustomerWhatsApp, enabled: vm.HasCustomerPhone));
        menu.Items.Add(MenuKit.Item(vm.HasCustomerPhone ? $"Call  {vm.CustomerPhone}" : "Call", MenuKit.Icons.Phone, vm.CustomerCall, enabled: vm.HasCustomerPhone));
        menu.Items.Add(MenuKit.Item("E-mail", MenuKit.Icons.Mail, vm.CustomerEmail, enabled: vm.HasCustomerEmail));
        menu.Items.Add(new Separator());
        menu.Items.Add(MenuKit.Item("Copy GSTIN", MenuKit.Icons.Id, () => Copy(vm.BuyerGstin.Trim(), "GSTIN"), enabled: vm.HasCustomerGstin));
        menu.Items.Add(MenuKit.Item("Copy address", MenuKit.Icons.Pin, () => Copy(string.Join(Environment.NewLine, new[] { vm.BuyerName, vm.BuyerAddress }.Where(t => t.Trim().Length > 0)), "Address")));
        menu.Items.Add(MenuKit.Item("Open in Customers page", MenuKit.Icons.People, vm.OpenCustomerPage));
        return menu;
    }

    /// <summary>The line opens for change with the cursor in its Disc. % or Delivery box.</summary>
    private void OpenLineAt(QuotationEditorViewModel vm, QuotationLineViewModel line, string box)
    {
        vm.EditLineCommand.Execute(line);
        Dispatcher.UIThread.Post(() =>
        {
            if (vm.InListEditing) FocusInline(box == "Delivery" ? "InlineDeliveryBox" : "InlineDiscountBox");
            else if (box == "Delivery") { DeliveryBox.Focus(); DeliveryBox.SelectAll(); }
            else OnFocusEntry("Discount");
        }, DispatcherPriority.Background);
    }

    /// <summary>Round 38 (PL-1): the small 🔗 after an item name.</summary>
    private void OnOpenProductLink(object? sender, RoutedEventArgs e)
    {
        if (sender is Control { DataContext: QuotationLineViewModel line } && Vm is { } vm) vm.OpenProductLink(line);
        e.Handled = true;
    }

    private void OnQtyPasting(object? sender, RoutedEventArgs e) => OnColumnPasting(e, PasteColumnKind.Quantity);
    private void OnDiscountPasting(object? sender, RoutedEventArgs e) => OnColumnPasting(e, PasteColumnKind.Discount);

    /// <summary>
    /// Round 39 (DX-1): Ctrl+V in Description: a description column copied from Excel (the clipboard carries a spreadsheet
    /// format besides the text, and 2+ cells) goes one cell per line; text from WhatsApp, Word or e-mail pastes as usual.
    /// </summary>
    private async void OnDescriptionPasting(object? sender, RoutedEventArgs e)
    {
        if (Vm is not { CanEditContent: true, Lines.Count: > 0 } vm || TopLevel.GetTopLevel(this)?.Clipboard is not { } clipboard) return;
        string[] formats;
        try { formats = await clipboard.GetFormatsAsync(); }
        catch (Exception) { return; }
        if (!IsSpreadsheet(formats)) return; // a normal paste goes ahead
        e.Handled = true;
        string? text;
        try { text = await clipboard.GetTextAsync(); }
        catch (Exception) { return; }
        if (string.IsNullOrEmpty(text)) return;
        if (!PasteDescriptions(vm, text) && e.Source is TextBox box)
        {
            var at = box.CaretIndex;
            box.Text = (box.Text ?? "").Insert(at, text);
            box.CaretIndex = at + text.Length;
        }
    }

    /// <summary>The clipboard came from a spreadsheet (Excel, LibreOffice): it has a sheet or HTML-table format besides text.</summary>
    public static bool IsSpreadsheet(IEnumerable<string> formats) => formats.Any(f =>
        f.Contains("XML Spreadsheet", StringComparison.OrdinalIgnoreCase) || f.StartsWith("Biff", StringComparison.OrdinalIgnoreCase)
        || f.Contains("HTML", StringComparison.OrdinalIgnoreCase) || f.Contains("spreadsheet", StringComparison.OrdinalIgnoreCase)
        || f.Equals("text/html", StringComparison.OrdinalIgnoreCase));

    /// <summary>Spreads the cells of <paramref name="text"/> over the lines (also used by tests); false when it is not a column.</summary>
    public static bool PasteDescriptions(QuotationEditorViewModel vm, string text)
    {
        var cells = Quotation.Core.Import.ExcelColumnText.Cells(text);
        return cells.Count(c => c.Length > 0) >= 2 && vm.PasteDescriptionColumn(cells, text.Trim()) > 0;
    }

    /// <summary>Round 37: Ctrl+V in Qty / Disc %: a column from Excel fills the lines down; anything else pastes as usual.</summary>
    private async void OnColumnPasting(RoutedEventArgs e, PasteColumnKind kind)
    {
        if (Vm is not { CanEditContent: true } vm || TopLevel.GetTopLevel(this)?.Clipboard is not { } clipboard) return;
        if (e.Source is not TextBox box) return;
        e.Handled = true;
        string? text;
        try { text = await clipboard.GetTextAsync(); }
        catch (Exception) { return; }
        if (string.IsNullOrEmpty(text)) return;
        PasteIntoColumn(vm, box, text, kind);
    }

    /// <summary>
    /// Round 41 (PD-2) / XP-1 (Round 51): the boxes of a row being changed in the list paste an Excel column like the
    /// boxes below: Qty, Rate (price column), Disc. %, Description (spread only from Excel) and Delivery, from that line down.
    /// </summary>
    private void WireInlineBoxes(Control row)
    {
        void Hook(string name, EventHandler<RoutedEventArgs> handler)
        {
            if (row.GetVisualDescendants().OfType<Control>().FirstOrDefault(b => b.Name == name) is not { } box || box.Tag is "xp1") return;
            box.Tag = "xp1";
            box.AddHandler(TextBox.PastingFromClipboardEvent, handler, RoutingStrategies.Bubble);
        }
        Hook("InlineQtyBox", OnQtyPasting);
        Hook("InlineRateBox", OnRatePasting);
        Hook("InlineDiscountBox", OnDiscountPasting);
        Hook("InlineDescriptionBox", OnDescriptionPasting);
        Hook("InlineDeliveryBox", OnDeliveryPasting);
        if (row.GetVisualDescendants().OfType<TextBox>().FirstOrDefault(b => b.Name == "InlineDeliveryBox") is { } delivery && !_wheelHooked.Contains(delivery))
        {
            _wheelHooked.Add(delivery);
            delivery.AddHandler(PointerWheelChangedEvent, OnDeliveryWheel, RoutingStrategies.Tunnel); // DW-1
        }
    }

    private readonly HashSet<TextBox> _wheelHooked = [];

    /// <summary>
    /// DW-1 (Round 52): the mouse wheel in a Delivery box (below, or in a line changed in the list) goes through the
    /// delivery times — only while the cursor is in that box; otherwise the wheel scrolls the page as usual.
    /// </summary>
    private void OnDeliveryWheel(object? sender, PointerWheelEventArgs e)
    {
        if (sender is not TextBox { IsKeyboardFocusWithin: true } box || Vm is not { CanEditContent: true } vm || e.Delta.Y == 0) return;
        e.Handled = true;
        vm.StepDelivery(e.Delta.Y < 0 ? 1 : -1);
        box.CaretIndex = box.Text?.Length ?? 0;
    }

    /// <summary>PW-1 (Round 54): the mouse wheel in the P&amp;F box changes it by ₹10 (round tens), only while the cursor is in it.</summary>
    private void OnPackingWheel(object? sender, PointerWheelEventArgs e)
    {
        if (sender is not NumericUpDown { IsKeyboardFocusWithin: true } box || Vm is not { CanEditContent: true } vm || e.Delta.Y == 0) return;
        e.Handled = true;
        vm.StepPacking(e.Delta.Y > 0 ? 1 : -1);
        if (box.GetVisualDescendants().OfType<TextBox>().FirstOrDefault() is { } input)
            Dispatcher.UIThread.Post(() => input.CaretIndex = input.Text?.Length ?? 0, DispatcherPriority.Background);
    }

    /// <summary>XP-1: a delivery time picked from the ▾ list of a line changed in the list; the cursor stays in its box.</summary>
    private void OnInlineDeliveryPicked(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button { Content: string choice } || Vm is not { } vm) return;
        vm.PickDeliveryCommand.Execute(choice);
        if (vm.EditingLine is not { } line) return;
        var at = vm.Lines.IndexOf(line);
        Dispatcher.UIThread.Post(() =>
        {
            if (LinesList.ContainerFromIndex(at)?.GetVisualDescendants().OfType<TextBox>().FirstOrDefault(b => b.Name == "InlineDeliveryBox") is not { } box) return;
            box.FindDescendantOfType<Button>()?.Flyout?.Hide();
            box.Focus();
            box.CaretIndex = box.Text?.Length ?? 0;
        }, DispatcherPriority.Background);
    }

    /// <summary>Round 41 (PD-2): Ctrl+V in Delivery: a column from Excel fills the lines down; anything else pastes as usual.</summary>
    private async void OnDeliveryPasting(object? sender, RoutedEventArgs e)
    {
        if (Vm is not { CanEditContent: true } vm || TopLevel.GetTopLevel(this)?.Clipboard is not { } clipboard) return;
        if (e.Source is not TextBox box) return;
        e.Handled = true;
        string? text;
        try { text = await clipboard.GetTextAsync(); }
        catch (Exception) { return; }
        if (string.IsNullOrEmpty(text)) return;
        PasteDelivery(vm, box, text);
    }

    /// <summary>What Ctrl+V in Delivery does with <paramref name="text"/> (also used by tests).</summary>
    public static void PasteDelivery(QuotationEditorViewModel vm, TextBox box, string text)
    {
        if (vm.PasteDeliveryColumn(text) > 0) return;
        PasteAsUsual(box, text);
    }

    /// <summary>What Ctrl+V in Rate / Qty / Disc % does with <paramref name="text"/> (also used by tests).</summary>
    public static void PasteIntoColumn(QuotationEditorViewModel vm, TextBox box, string text, PasteColumnKind kind)
    {
        if (vm.PasteColumn(text, kind) > 0) return;
        PasteAsUsual(box, text);
    }

    private static void PasteAsUsual(TextBox box, string text)
    {
        var line = text.Replace("\r", "").Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).FirstOrDefault() ?? "";
        var current = box.Text ?? "";
        var start = Math.Clamp(Math.Min(box.SelectionStart, box.SelectionEnd), 0, current.Length);
        var end = Math.Clamp(Math.Max(box.SelectionStart, box.SelectionEnd), 0, current.Length);
        box.Text = current[..start] + line + current[end..];
        box.SelectionStart = box.SelectionEnd = box.CaretIndex = start + line.Length;
    }

    private async void OnRatePasting(object? sender, RoutedEventArgs e)
    {
        if (Vm is not { CanEditContent: true } vm || TopLevel.GetTopLevel(this)?.Clipboard is not { } clipboard) return;
        if (e.Source is not TextBox box) return;
        e.Handled = true; // a column of prices fills the lines; anything else is put in below, as a normal paste would
        string? text;
        try { text = await clipboard.GetTextAsync(); }
        catch (Exception) { return; }
        if (string.IsNullOrEmpty(text)) return;
        PasteIntoRate(vm, box, text);
    }

    /// <summary>What Ctrl+V in Rate does with <paramref name="text"/>: a column of prices fills the lines down (also used by tests).</summary>
    public static void PasteIntoRate(QuotationEditorViewModel vm, TextBox box, string text)
    {
        if (vm.PastePriceColumn(text) > 0) return;
        var line = text.Replace("\r", "").Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).FirstOrDefault() ?? "";
        var current = box.Text ?? "";
        var start = Math.Clamp(Math.Min(box.SelectionStart, box.SelectionEnd), 0, current.Length);
        var end = Math.Clamp(Math.Max(box.SelectionStart, box.SelectionEnd), 0, current.Length);
        box.Text = current[..start] + line + current[end..];
        box.SelectionStart = box.SelectionEnd = box.CaretIndex = start + line.Length;
    }

    /// <summary>What Ctrl+V in the Product box does with <paramref name="text"/> (also used by tests).</summary>
    public async Task PasteIntoProductAsync(QuotationEditorViewModel vm, TextBox box, string text)
    {
        if (Quotation.Core.Search.PastedListParser.LooksLikeAList(text) && await vm.OpenPastedListAsync(text))
        {
            // Enter adds the lines; Esc closes the box.
            FocusLater(PasteAddButton.IsEffectivelyEnabled ? PasteAddButton : PasteCancelButton);
            return;
        }
        // One line: typed into the box at the cursor, as a normal paste would.
        var line = string.Join(' ', text.Replace("\r", "").Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
        var current = box.Text ?? "";
        var start = Math.Clamp(Math.Min(box.SelectionStart, box.SelectionEnd), 0, current.Length);
        var end = Math.Clamp(Math.Max(box.SelectionStart, box.SelectionEnd), 0, current.Length);
        box.Text = current[..start] + line + current[end..];
        box.SelectionStart = box.SelectionEnd = box.CaretIndex = start + line.Length;
    }

    /// <summary>"Search…" on a pasted line that was not found: a search box in its place, already searching the pasted words.</summary>
    private void OnPasteRowSearchClick(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button { DataContext: PasteRowViewModel row } button) return;
        Vm?.SearchPasteRowCommand.Execute(row);
        var picker = button.FindAncestorOfType<Grid>()?.GetVisualDescendants().OfType<SearchPicker>().FirstOrDefault();
        if (picker is null) return;
        Avalonia.Threading.Dispatcher.UIThread.Post(() =>
        {
            picker.InputBox.Focus();
            picker.InputBox.SelectAll();
            picker.SearchNow();
        }, Avalonia.Threading.DispatcherPriority.Input);
    }

    /// <summary>An item picked in the search box of a pasted line that was not found.</summary>
    private void OnPasteRowPicked(object? sender, ItemPickedEventArgs e)
    {
        if (sender is Control { DataContext: PasteRowViewModel row } && e.Item is ProductSearchHitDto hit) row.Pick(hit);
    }

    private void OnLostReasonLostFocus(object? sender, RoutedEventArgs e) => Vm?.SaveLostReasonCommand.Execute(null);

    /// <summary>The small calendar of "Ref. dated": opens below the box; picking a day fills it and closes.</summary>
    private void OnRefDateCalendarClick(object? sender, RoutedEventArgs e)
    {
        RefDatePopup.IsOpen = !RefDatePopup.IsOpen;
        if (RefDatePopup.IsOpen) RefDateCalendar.Focus();
    }

    private QuotationLineViewModel? _dragLine;

    /// <summary>The grip (⋮⋮) at the left of an item line: hold it and drag the line up or down.</summary>
    private void OnGripPressed(object? sender, PointerPressedEventArgs e)
    {
        if (sender is not Control { DataContext: QuotationLineViewModel line } || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        _dragLine = line;
        line.IsDragging = true;
        LiftLine(e.GetPosition(LinesList).Y);
        // The list keeps the pointer while the rows are rebuilt in their new order.
        e.Pointer.Capture(LinesList);
        e.Handled = true;
    }

    private void OnLinesPointerMoved(object? sender, PointerEventArgs e)
    {
        if (_dragLine is null || Vm is not { } vm) return;
        var y = e.GetPosition(LinesList).Y;
        for (var i = 0; i < vm.Lines.Count; i++)
        {
            // the row's own place, not where an animation draws it just now
            if (LinesList.ContainerFromIndex(i) is not Control row || Ghost.RectOn(row, LinesList) is not { } place) continue;
            if (y < place.Y || y >= place.Bottom) continue;
            if (vm.Lines[i] != _dragLine && vm.MoveLine(_dragLine, i)) LinesList.UpdateLayout();
            break;
        }
        CarryLine(y);
    }

    private void EndDrag()
    {
        if (_dragLine is null) return;
        _dragLine.IsDragging = false;
        PutLineDown(_dragLine);
        _dragLine = null;
    }

    private static void FocusLater(Control target) =>
        Avalonia.Threading.Dispatcher.UIThread.Post(() => target.Focus(), Avalonia.Threading.DispatcherPriority.Input);
}
