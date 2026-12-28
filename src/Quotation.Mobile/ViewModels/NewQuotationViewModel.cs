using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Quotation.Contracts;
using Quotation.Core.Calculation;
using Quotation.Core.Domain;
using Quotation.Core.Formater;
using Quotation.Core.Gst;
using Quotation.Desktop.Services;
using Quotation.Mobile.Services;

namespace Quotation.Mobile.ViewModels;

/// <summary>
/// PQ-1 (Round 56): a quotation made on the phone: customer, items, total, Save draft or Approve; or filled from an enquiry
/// (Photo, Speak, Paste). Also changes a saved draft: what the phone does not show (ship-to, remarks, discount on the
/// subtotal, currency …) is sent back as it was, with the revision, so a change made on the PC is never overwritten.
/// </summary>
public sealed partial class NewQuotationViewModel : PageViewModel
{
    private readonly MainViewModel _main;
    private readonly EnquiryReader _reader;
    private readonly QuotationDetailViewModel? _from;
    /// <summary>A new quotation sent again after a lost answer is not made twice.</summary>
    private readonly Guid _key = Guid.NewGuid();
    private QuotationDto? _saved;
    private PartyDto _buyer = new();
    private int? _customerId;
    private bool _withoutGst;
    private DateOnly? _date;
    private DateOnly? _referenceDate;
    private bool _dirty;

    public NewQuotationViewModel(MainViewModel main, QuotationDto? draft = null, QuotationDetailViewModel? from = null)
    {
        (_main, _from) = (main, from);
        _reader = new EnquiryReader(main.Session);
        if (draft is null)
        {
            var company = main.Session.Company?.Company ?? new CompanySettings();
            _paymentTerms = company.DefaultPaymentTerms;
            _termsOfDelivery = company.DefaultTermsOfDelivery;
        }
        else TakeOver(draft);
        Recalculate();
    }

    private void TakeOver(QuotationDto q)
    {
        _saved = q;
        (_buyer, _customerId, _withoutGst) = (q.Buyer, q.CustomerId, q.WithoutGst || q.IsUsd);
        (Reference, PaymentTerms, OtherReferences, TermsOfDelivery) = (q.BuyersReference, q.PaymentTerms, q.OtherReferences, q.TermsOfDelivery);
        Lines.Clear();
        foreach (var l in q.Lines.OrderBy(l => l.LineNo)) Lines.Add(new NewLine(Copy(l), q.IsUsd));
        _dirty = false;
        CustomerChanged();
    }

    private static QuotationLineDto Copy(QuotationLineDto l) => new()
    {
        LineNo = l.LineNo, ProductId = l.ProductId, ItemName = l.ItemName, PartNumber = l.PartNumber, Description = l.Description, Hsn = l.Hsn,
        GstRate = l.GstRate, DueOn = l.DueOn, Quantity = l.Quantity, Unit = l.Unit, Rate = l.Rate, TallyRate = l.TallyRate,
        DiscountPercent = l.DiscountPercent, Amount = l.Amount, Link = l.Link,
    };

    public override string Title => _saved is null ? "New quotation" : "Edit " + (_saved.Number ?? "draft");
    public string Subtitle => _saved is null ? "Not saved yet" : $"{_saved.Date:dd-MMM-yyyy} · by {_saved.CreatedBy}";
    public override bool HasBack => true;
    public override bool HasUnsavedWork => _dirty;

    // ------------------------------------------------------------------ customer

    public bool HasCustomer => _buyer.Name.Trim().Length > 0;
    public bool NoCustomer => !HasCustomer;
    public string CustomerName => HasCustomer ? _buyer.Name : "Choose the customer";
    public string CustomerLine => string.Join(" · ", new[]
    {
        _buyer.Address.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).LastOrDefault() ?? "",
        _buyer.Gstin, _customerId is null && HasCustomer ? "not in Tally" : "",
    }.Where(s => s.Length > 0));
    public bool HasCustomerLine => CustomerLine.Length > 0;
    [ObservableProperty] private string? _customerMissing;
    [ObservableProperty] private string? _itemsMissing;

    /// <summary>QA-6: where on the screen the chosen name was tapped (the name goes from there into its card).</summary>
    public Avalonia.Rect? ChosenFrom { get; set; }

    [RelayCommand]
    private Task ChooseCustomerAsync() => _main.PushAsync(new PickCustomerViewModel(_main, this));

    public void SetCustomer(CustomerSummaryDto c) => SetBuyer(EnquiryReader.Buyer(c), c.Id);
    public void SetTypedCustomer(string name) => SetBuyer(new PartyDto { Name = name.Trim() }, null);

    private void SetBuyer(PartyDto buyer, int? id)
    {
        (_buyer, _customerId, CustomerMissing) = (buyer, id, null);
        CustomerChanged();
        Changed();
    }

    private void CustomerChanged()
    {
        foreach (var n in new[] { nameof(HasCustomer), nameof(NoCustomer), nameof(CustomerName), nameof(CustomerLine), nameof(HasCustomerLine), nameof(Title), nameof(Subtitle), nameof(AllowsTyped) })
            OnPropertyChanged(n);
    }

    /// <summary>Names that are not in Tally: on a new quotation, or one that already allows them (as on the PC's Formater).</summary>
    public bool AllowsTyped => _saved is null || _saved.Source == QuotationSource.Formater;

    // ------------------------------------------------------------------ items

    public ObservableCollection<NewLine> Lines { get; } = [];
    public ObservableCollection<TotalRow> Totals { get; } = [];
    [ObservableProperty] private string _grandTotal = "";
    public string ItemsTitle => Lines.Count == 0 ? "ITEMS" : $"ITEMS ({Lines.Count})";
    public bool HasLines => Lines.Count > 0;
    public bool NoLines => Lines.Count == 0;
    /// <summary>"or fill it from an enquiry": while the page is still empty.</summary>
    public bool ShowsFill => _saved is null && Lines.Count == 0;
    /// <summary>Lines from a photo, speech or a pasted enquiry the screen has not shown yet: they drop in one after another (QA-8).</summary>
    public HashSet<NewLine> Arrived { get; } = [];

    [RelayCommand]
    private Task AddItemsAsync() => _main.PushAsync(new PickItemsViewModel(_main, this));

    /// <summary>The last line of this Tally item (the − qty + of Add items).</summary>
    public NewLine? LineOf(int productId) => Lines.LastOrDefault(l => l.Dto.ProductId == productId);

    public NewLine AddProduct(ProductSummaryDto p) => Add(new QuotationLineDto
    {
        ProductId = p.Id, ItemName = p.Name, PartNumber = p.PartNumber, Description = p.Description, Hsn = p.Hsn, GstRate = _withoutGst ? 0 : p.GstRate,
        Quantity = 1, Unit = p.Unit, Rate = p.Rate ?? 0, TallyRate = p.Rate,
    });

    public NewLine AddTyped(string name) => Add(new QuotationLineDto { ItemName = name.Trim(), GstRate = _withoutGst ? 0 : 18, Quantity = 1, Unit = "NOS" });

    private NewLine Add(QuotationLineDto dto)
    {
        var line = new NewLine(dto, _saved?.IsUsd == true);
        Lines.Add(line);
        ItemsMissing = null;
        Changed();
        return line;
    }

    public void Remove(NewLine line)
    {
        Tell("removing");
        Lines.Remove(line);
        Arrived.Remove(line);
        Changed();
        Tell("removed");
    }

    /// <summary>Tap an item: the panel to change it.</summary>
    [RelayCommand]
    public void OpenItem(NewLine? line)
    {
        if (line is null) return;
        Sheet = new ItemSheet(this, line);
        IsSheetOpen = true;
    }

    internal void Changed()
    {
        _dirty = true;
        Recalculate();
    }

    private void Recalculate()
    {
        for (var i = 0; i < Lines.Count; i++) Lines[i].No = i + 1;
        var usd = _saved?.IsUsd == true;
        var consignee = _saved is { ConsigneeSameAsBuyer: false } ? _saved.Consignee.StateCode : _buyer.StateCode;
        var interState = PlaceOfSupply.IsInterState(_main.Session.Company?.Company.StateCode ?? "",
            PlaceOfSupply.Code(_buyer.StateCode, consignee, _saved?.GstByBuyer ?? false));
        Totals.Clear();
        if (Lines.Count > 0)
        {
            var t = QuotationCalculator.Calculate(new CalcInput(
                Lines.Select(l => new CalcLine(l.Dto.Quantity, l.Dto.Rate, l.Dto.DiscountPercent, l.Dto.GstRate ?? 0, l.Dto.Unit)).ToList(),
                _saved?.PackingForwarding ?? 0, _saved?.PackingForwardingPercent, TaxPresentation.ComputeTax,
                _main.Session.Company?.Quotation.RoundOffTotal ?? true, interState, _withoutGst,
                _saved?.SubtotalDiscount ?? 0, _saved?.SubtotalDiscountPercent));
            Totals.Add(new TotalRow("Subtotal", IndianFormat.Amount(t.Subtotal)));
            var discount = t.Subtotal + t.PackingForwarding - t.TaxableValue;
            if (discount > 0) Totals.Add(new TotalRow("Discount", "−" + IndianFormat.Amount(discount)));
            if (t.PackingForwarding > 0) Totals.Add(new TotalRow("Packing & Forwarding", IndianFormat.Amount(t.PackingForwarding)));
            foreach (var tax in t.Taxes) Totals.Add(new TotalRow($"{tax.Name} {tax.RatePercent:0.##}%", IndianFormat.Amount(tax.Amount)));
            if (t.RoundOff != 0) Totals.Add(new TotalRow("Round off", IndianFormat.Amount(t.RoundOff)));
            GrandTotal = Currencies.Money(t.GrandTotal, usd ? Currencies.Usd : "");
        }
        foreach (var n in new[] { nameof(ItemsTitle), nameof(HasLines), nameof(NoLines), nameof(ShowsFill) }) OnPropertyChanged(n);
    }

    // ------------------------------------------------------------------ reference, payment, delivery

    [ObservableProperty] private bool _showDetails;
    [ObservableProperty] private string _reference = "";
    [ObservableProperty] private string _otherReferences = "";
    [ObservableProperty] private string _paymentTerms = "";
    [ObservableProperty] private string _termsOfDelivery = "";
    partial void OnReferenceChanged(string value) => _dirty = true;
    partial void OnOtherReferencesChanged(string value) => _dirty = true;
    partial void OnPaymentTermsChanged(string value) => _dirty = true;
    partial void OnTermsOfDeliveryChanged(string value) => _dirty = true;

    [RelayCommand]
    private void ToggleDetails() => ShowDetails = !ShowDetails;

    // ------------------------------------------------------------------ from an enquiry

    [ObservableProperty] private bool _isListening;
    [ObservableProperty] private string _heard = "";
    [ObservableProperty] private string _lastAdded = "";
    public bool HasLastAdded => LastAdded.Length > 0;
    partial void OnLastAddedChanged(string value) => OnPropertyChanged(nameof(HasLastAdded));
    public ObservableCollection<string> Notes { get; } = [];

    [RelayCommand]
    private Task PhotoAsync() => ReadPhotoAsync(false);
    [RelayCommand]
    private Task PictureAsync() => ReadPhotoAsync(true);

    private Task ReadPhotoAsync(bool chooseOnPhone) => RunAsync(async () =>
    {
        InfoMessage = null;
        var photo = await _main.Session.Phone.TakePhotoAsync(chooseOnPhone);
        if (photo is not { Length: > 0 }) return;
        InfoMessage = "Claude is reading the photo…";
        try { await FillAsync(await _main.Session.Api.ReadPhotoAsync(photo), "Read from the photo · check it"); }
        catch
        {
            InfoMessage = null;
            throw;
        }
    });

    public Task PasteAsync(string? pasted)
    {
        if (string.IsNullOrWhiteSpace(pasted))
        {
            ErrorMessage = "Nothing is copied. Copy the enquiry first, then tap Paste.";
            return Task.CompletedTask;
        }
        return RunAsync(() => FillAsync(FormaterText.CleanPasted(pasted).Text, "Read from the message · check it"));
    }

    /// <summary>Each item said becomes a line; say the next, or stop.</summary>
    [RelayCommand]
    private async Task SpeakAsync()
    {
        if (IsListening) return;
        (IsListening, Heard, LastAdded, InfoMessage) = (true, "", "", null);
        try
        {
            for (var i = 0; i < 40 && IsListening; i++)
            {
                var said = await _main.Session.Phone.ListenAsync();
                if (string.IsNullOrWhiteSpace(said)) break;
                Heard = said.Trim();
                var line = Quotation.Core.Formater.SpokenItem.ToLine(said) ?? Heard;
                var before = Lines.Count;
                await RunAsync(() => FillItemsAsync(line));
                if (Lines.Count > before) LastAdded = Lines[^1].Name;
            }
        }
        finally
        {
            IsListening = false;
        }
    }

    [RelayCommand]
    private void StopListening() => IsListening = false;

    /// <summary>Items only (spoken): the first line would be read as the customer's name, so it gets one that is not used.</summary>
    private async Task FillItemsAsync(string item)
    {
        var parse = FormaterText.Parse("Customer" + Environment.NewLine + Environment.NewLine + item);
        parse.BuyerName = "";
        if (parse.Items.Count == 0) parse = OneItem(item);
        Take(await _reader.ReadAsync(parse));
    }

    private static FormaterParse OneItem(string name)
    {
        var parse = FormaterText.Parse("Customer" + Environment.NewLine + Environment.NewLine + name.Replace(",", " ") + ", 1, 0");
        parse.BuyerName = "";
        return parse;
    }

    private async Task FillAsync(string text, string done)
    {
        var parse = FormaterText.Parse(text);
        var read = await _reader.ReadAsync(parse);
        if (parse.GstMode == FormaterGst.None) _withoutGst = true;
        if (NoCustomer && parse.BuyerName.Length > 0)
        {
            (_buyer, _customerId) = read.Customer is { } c ? (EnquiryReader.Buyer(c), (int?)c.Id) : (EnquiryReader.Buyer(parse), null);
            CustomerMissing = null;
            CustomerChanged();
        }
        if (Reference.Length == 0) (Reference, _referenceDate) = (parse.OrderNo, parse.OrderDate);
        if (OtherReferences.Length == 0) OtherReferences = parse.OtherRef;
        if (parse.PaymentTerms.Length > 0) PaymentTerms = parse.PaymentTerms;
        _date ??= parse.Date;
        Take(read);
        if (parse.Errors.Count > 0) ErrorMessage = string.Join(Environment.NewLine, parse.Errors.Select(e => e.ToString()));
        else if (parse.Items.Count == 0) ErrorMessage = "No items found. Write each item as: name, quantity, rate (and discount %).";
        InfoMessage = read.Lines.Count > 0 ? done : null;
    }

    private void Take(EnquiryResult read)
    {
        foreach (var l in read.Lines)
            Arrived.Add(Add(new QuotationLineDto
            {
                ProductId = l.Product?.Id, ItemName = l.Name, PartNumber = l.Product?.PartNumber ?? "", Hsn = l.Product?.Hsn ?? "",
                Description = string.Join(Environment.NewLine, l.Item.Desc), GstRate = _withoutGst ? 0 : l.GstRate, Quantity = l.Item.Qty, Unit = l.Unit,
                Rate = l.Rate, TallyRate = l.Product?.Rate, DiscountPercent = l.Item.DiscountPercent,
            }));
        Notes.Clear();
        foreach (var n in read.Notes) Notes.Add(n);
        if (read.Lines.Count > 0) Tell("arrived");
    }

    // ------------------------------------------------------------------ save, approve

    /// <summary>QA-4: the box that is missing: "Customer", "Items" or a line.</summary>
    public object? Missing { get; private set; }

    private bool Check(bool approve)
    {
        Missing = null;
        (CustomerMissing, ItemsMissing) = (null, null);
        if (NoCustomer) (Missing, CustomerMissing) = ("Customer", "Choose the customer");
        else if (approve && Lines.Count == 0) (Missing, ItemsMissing) = ("Items", "Add at least one item");
        else if (approve && Lines.FirstOrDefault(l => l.Dto.Quantity <= 0 || l.Dto.Rate <= 0) is { } line)
            (Missing, ItemsMissing) = (line, $"Item {line.No}: " + (line.Dto.Quantity <= 0 ? "enter the quantity" : "enter the rate"));
        if (Missing is null) return true;
        Tell("missing");
        return false;
    }

    public SaveQuotationRequest ToRequest()
    {
        var lines = Lines.Select(l => Copy(l.Dto)).ToList();
        if (_saved is { } q)
            return new SaveQuotationRequest
            {
                Revision = q.Revision, DocType = q.DocType, Date = q.Date, CustomerId = _customerId, Buyer = _buyer, Consignee = q.Consignee,
                ConsigneeSameAsBuyer = q.ConsigneeSameAsBuyer, BuyersReference = Reference.Trim(), BuyersReferenceDate = q.BuyersReferenceDate,
                DispatchedThrough = q.DispatchedThrough, PaymentTerms = PaymentTerms.Trim(), OtherReferences = OtherReferences.Trim(),
                Destination = q.Destination, TermsOfDelivery = TermsOfDelivery.Trim(), DeliveryNote = q.DeliveryNote, DispatchDocNo = q.DispatchDocNo,
                DeliveryNoteDate = q.DeliveryNoteDate, Remarks = q.Remarks, TermsAndConditions = q.TermsAndConditions,
                PackingForwarding = q.PackingForwarding, PackingForwardingPercent = q.PackingForwardingPercent,
                SubtotalDiscount = q.SubtotalDiscountPercent is null ? q.SubtotalDiscount : 0, SubtotalDiscountPercent = q.SubtotalDiscountPercent,
                PreparedBy = q.PreparedBy, VerifiedBy = q.VerifiedBy, WithoutGst = q.WithoutGst, GstByBuyer = q.GstByBuyer,
                Currency = q.IsUsd ? Currencies.Usd : null, ExchangeRate = q.IsUsd ? q.ExchangeRate : null, PdfLayout = q.PdfLayout,
                FromFormater = q.Source == QuotationSource.Formater, ShowProductLinks = q.ShowProductLinks, Lines = lines,
            };
        var company = _main.Session.Company?.Company ?? new CompanySettings();
        var me = _main.Session.User;
        var typed = _customerId is null || lines.Any(l => l.ProductId is null);
        return new SaveQuotationRequest
        {
            DocType = DocumentType.Quotation, Date = _date ?? DateOnly.FromDateTime(DateTime.Today), CustomerId = _customerId, Buyer = _buyer,
            Consignee = new PartyDto(), ConsigneeSameAsBuyer = true, BuyersReference = Reference.Trim(), BuyersReferenceDate = _referenceDate,
            OtherReferences = OtherReferences.Trim(), PaymentTerms = PaymentTerms.Trim(), TermsOfDelivery = TermsOfDelivery.Trim(),
            TermsAndConditions = string.Join(Environment.NewLine, company.TermsAndConditions),
            PreparedBy = company.DefaultPreparedBy.Length > 0 ? company.DefaultPreparedBy : me?.DisplayName ?? "",
            VerifiedBy = company.DefaultVerifiedBy, WithoutGst = _withoutGst, ShowProductLinks = me?.ProductLinksOnPdf != false,
            // names typed by hand are allowed as on the PC's Formater; the PDF keeps the user's own layout
            FromFormater = typed, PdfLayout = typed ? me?.PdfLayout : null, ClientKey = _key, Lines = lines,
        };
    }

    private async Task<QuotationDto> SendAsync()
    {
        var api = _main.Session.Api;
        var saved = _saved is null ? await api.CreateQuotationAsync(ToRequest()) : _dirty ? await api.UpdateQuotationAsync(_saved.Id, ToRequest()) : _saved;
        TakeOver(saved); // from here on it is that draft (an Approve that fails does not make a second one)
        Recalculate();
        return saved;
    }

    [RelayCommand(AllowConcurrentExecutions = true)]
    private Task SaveDraftAsync() => IsBusy || !Check(approve: false) ? Task.CompletedTask : RunAsync(async () =>
    {
        InfoMessage = null;
        Tell("saving");
        var saved = await SendAsync();
        await DoneAsync(saved, "Saved as a draft.", approved: false);
    });

    [RelayCommand(AllowConcurrentExecutions = true)]
    private Task ApproveAsync() => IsBusy || !Check(approve: true) ? Task.CompletedTask : RunAsync(async () =>
    {
        InfoMessage = null;
        if (ThemeService.Current == AppTheme.Tally && !await _main.AskAsync("Approve ?", "Yes or No")) return; // like Tally's "Accept?"
        Tell("saving");
        var saved = await SendAsync();
        var approved = await _main.Session.Api.ApproveQuotationAsync(saved.Id, revision: saved.Revision);
        await DoneAsync(approved, $"Approved as {approved.Number}.", approved: true);
    });

    private async Task DoneAsync(QuotationDto q, string message, bool approved)
    {
        await SavedAsync();
        if (_from is not null) (_from.InfoMessage, _from.JustApproved) = (message, approved);
        await _main.ReplaceAsync(_from is not null ? null : new QuotationDetailViewModel(_main, q.Id) { InfoMessage = message, JustApproved = approved });
    }
}

/// <summary>An item on the New quotation page.</summary>
public sealed partial class NewLine(QuotationLineDto dto, bool usd) : ObservableObject
{
    public QuotationLineDto Dto { get; } = dto;
    public string Sign { get; } = usd ? "$" : "₹";
    [ObservableProperty] private int _no;
    public string Name => Dto.ItemName;
    public string Detail => $"{Dto.Quantity:0.###} {Dto.Unit} × {Sign}{IndianFormat.Amount(Dto.Rate)}".Replace("  ", " ")
                            + (Dto.DiscountPercent > 0 ? $" · {Dto.DiscountPercent:0.##} %" : "") + (Dto.ProductId is null ? " · not in Tally" : "");
    public decimal Amount => QuotationCalculator.LineAmount(Dto.Quantity, Dto.Rate, Dto.DiscountPercent);
    public string AmountText => IndianFormat.Amount(Amount);

    public void Refresh()
    {
        Dto.Amount = Amount;
        foreach (var n in new[] { nameof(Detail), nameof(Amount), nameof(AmountText) }) OnPropertyChanged(n);
    }
}

/// <summary>The panel from below: quantity, rate, discount and description of one item. Everything counts at once.</summary>
public sealed partial class ItemSheet : ObservableObject
{
    private readonly NewQuotationViewModel _page;
    public NewLine Line { get; }

    public ItemSheet(NewQuotationViewModel page, NewLine line)
    {
        (_page, Line) = (page, line);
        var d = line.Dto;
        _quantity = d.Quantity.ToString("0.###", CultureInfo.InvariantCulture);
        _rate = d.Rate > 0 ? IndianFormat.Amount(d.Rate) : "";
        _discount = d.DiscountPercent > 0 ? d.DiscountPercent.ToString("0.##", CultureInfo.InvariantCulture) : "";
        _description = d.Description;
    }

    public string Name => Line.Name;
    public string Info => string.Join(" · ", new[]
    {
        Line.Dto.TallyRate is { } r ? $"Tally rate ₹ {IndianFormat.Amount(r)}" : Line.Dto.ProductId is null ? "Not in Tally" : "",
        Line.Dto.GstRate is { } g ? $"GST {g:0.##}%" : "",
    }.Where(s => s.Length > 0));
    public string QuantityLabel => Line.Dto.Unit.Length > 0 ? $"Quantity ({Line.Dto.Unit})" : "Quantity";
    public string RateLabel => "Rate " + Line.Sign;
    public string AmountText => Line.AmountText;

    [ObservableProperty] private string _quantity;
    [ObservableProperty] private string _rate;
    [ObservableProperty] private string _discount;
    [ObservableProperty] private string _description;

    partial void OnQuantityChanged(string value) => Take(value, 0, 9_999_999, v => Line.Dto.Quantity = v);
    partial void OnRateChanged(string value) => Take(value, 0, 9_999_999_999, v => Line.Dto.Rate = v);
    partial void OnDiscountChanged(string value) => Take(value, 0, 99.99m, v => Line.Dto.DiscountPercent = v);
    partial void OnDescriptionChanged(string value)
    {
        Line.Dto.Description = value ?? "";
        _page.Changed();
    }

    /// <summary>An empty box counts as 0; something that is no number leaves the value as it was.</summary>
    private void Take(string? typed, decimal min, decimal max, Action<decimal> set)
    {
        var text = (typed ?? "").Replace(",", "").Trim();
        if (text is "" or ".") text = "0";
        if (!decimal.TryParse(text, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var v) || v < min || v > max) return;
        set(v);
        Line.Refresh();
        OnPropertyChanged(nameof(AmountText));
        _page.Changed();
    }

    [RelayCommand]
    private void More() => Quantity = (Line.Dto.Quantity + 1).ToString("0.###", CultureInfo.InvariantCulture);
    [RelayCommand]
    private void Less() => Quantity = Math.Max(1, Line.Dto.Quantity - 1).ToString("0.###", CultureInfo.InvariantCulture);

    [RelayCommand]
    private void Done() => _page.IsSheetOpen = false;

    [RelayCommand]
    private void Remove()
    {
        _page.IsSheetOpen = false;
        _page.Remove(Line);
    }
}

/// <summary>Choose the customer: the same search as the Customers page; the last row takes the name as typed.</summary>
public sealed partial class PickCustomerViewModel(MainViewModel main, NewQuotationViewModel page) : PageViewModel
{
    private CancellationTokenSource? _typing;
    public override string Title => "Customer";
    public override bool HasBack => true;
    public ObservableCollection<CustomerPick> Items { get; } = [];
    public Avalonia.Rect? TappedAt { get; set; }
    [ObservableProperty] private string _search = "";
    public string TypedText => Search.Trim();
    public bool CanUseTyped => TypedText.Length > 0 && page.AllowsTyped;

    partial void OnSearchChanged(string value)
    {
        OnPropertyChanged(nameof(TypedText));
        OnPropertyChanged(nameof(CanUseTyped));
        Typing.Later(ref _typing, LoadAsync);
    }

    public override Task LoadAsync() => RunAsync(async () =>
    {
        var q = Search.Trim();
        var hits = q.Length == 0 ? [] : await main.Session.Api.SearchCustomersAsync(q, 30, starredFirst: main.Session.Company?.Quotation.Stars != false);
        if (q != Search.Trim()) return; // typed on meanwhile
        Items.Clear();
        foreach (var h in hits) Items.Add(new CustomerPick(h.Customer));
    });

    [RelayCommand]
    private void Choose(CustomerPick? c)
    {
        if (c is null) return;
        page.SetCustomer(c.Customer);
        page.ChosenFrom = TappedAt;
        main.GoBack();
    }

    [RelayCommand]
    private void UseTyped()
    {
        if (!CanUseTyped) return;
        page.SetTypedCustomer(TypedText);
        main.GoBack();
    }
}

public sealed class CustomerPick(CustomerSummaryDto c)
{
    public CustomerSummaryDto Customer { get; } = c;
    public string Name => Customer.Name;
    public string StateName => Customer.StateName;
    public string Sub => string.Join(" · ", new[]
    {
        Customer.Address.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).LastOrDefault() ?? "", Customer.Gstin,
    }.Where(s => s.Length > 0));
}

/// <summary>Add items: search, "+" on each item, then − quantity +; the items are on the quotation at once.</summary>
public sealed partial class PickItemsViewModel(MainViewModel main, NewQuotationViewModel page) : PageViewModel
{
    private CancellationTokenSource? _typing;
    public override string Title => "Add items";
    public override bool HasBack => true;
    public override bool HidesMenu => true;
    public ObservableCollection<ProductPick> Items { get; } = [];
    [ObservableProperty] private string _search = "";
    [ObservableProperty] private bool _isEmpty;
    public string TypedText => Search.Trim();
    public bool CanUseTyped => TypedText.Length > 0 && page.AllowsTyped;
    public string DoneText => page.Lines.Count switch { 0 => "Done", 1 => "Done · 1 item", var n => $"Done · {n} items" };

    partial void OnSearchChanged(string value)
    {
        OnPropertyChanged(nameof(TypedText));
        OnPropertyChanged(nameof(CanUseTyped));
        Typing.Later(ref _typing, LoadAsync);
    }

    public override Task LoadAsync() => RunAsync(async () =>
    {
        var q = Search.Trim();
        var hits = q.Length == 0 ? [] : await main.Session.Api.SearchProductsAsync(q, 30, starredFirst: main.Session.Company?.Quotation.Stars != false);
        if (q != Search.Trim()) return; // typed on meanwhile
        Items.Clear();
        foreach (var h in hits.Where(h => !h.Product.Hidden)) Items.Add(new ProductPick(h.Product, page.LineOf(h.Product.Id)?.Dto.Quantity ?? 0));
        IsEmpty = q.Length > 0 && Items.Count == 0;
    });

    [RelayCommand]
    private void More(ProductPick? p)
    {
        if (p is null) return;
        if (page.LineOf(p.Product.Id) is { } line) SetQuantity(line, line.Dto.Quantity + 1);
        else page.AddProduct(p.Product);
        Show(p);
    }

    [RelayCommand]
    private void Less(ProductPick? p)
    {
        if (p is null || page.LineOf(p.Product.Id) is not { } line) return;
        if (line.Dto.Quantity > 1) SetQuantity(line, line.Dto.Quantity - 1);
        else page.Remove(line);
        Show(p);
    }

    private void SetQuantity(NewLine line, decimal quantity)
    {
        line.Dto.Quantity = quantity;
        line.Refresh();
        page.Changed();
    }

    private void Show(ProductPick p)
    {
        p.Quantity = page.LineOf(p.Product.Id)?.Dto.Quantity ?? 0;
        OnPropertyChanged(nameof(DoneText));
    }

    /// <summary>Not in Tally: added as typed, and its panel opens for the rate.</summary>
    [RelayCommand]
    private void UseTyped()
    {
        if (!CanUseTyped) return;
        var line = page.AddTyped(TypedText);
        main.GoBack();
        page.OpenItem(line);
    }

    [RelayCommand]
    private void Done() => main.GoBack();
}

public sealed partial class ProductPick(ProductSummaryDto p, decimal quantity) : ObservableObject
{
    public ProductSummaryDto Product { get; } = p;
    public string Name => Product.Name;
    public string Sub => string.Join(" · ", new[] { Product.Brand, Product.Unit, Product.GstRate is { } g ? $"GST {g:0.##}%" : "" }.Where(s => s.Length > 0));
    public string RateText => Product.Rate is { } r ? "₹ " + IndianFormat.Amount(r) : "No rate in Tally";
    [ObservableProperty] private decimal _quantity = quantity;
    public bool IsAdded => Quantity > 0;
    public bool NotAdded => Quantity <= 0;
    public string QuantityText => Quantity.ToString("0.###", CultureInfo.InvariantCulture);
    partial void OnQuantityChanged(decimal value)
    {
        foreach (var n in new[] { nameof(IsAdded), nameof(NotAdded), nameof(QuantityText) }) OnPropertyChanged(n);
    }
}

/// <summary>A search box: the list follows after a short pause in typing.</summary>
internal static class Typing
{
    public static void Later(ref CancellationTokenSource? typing, Func<Task> load)
    {
        typing?.Cancel();
        var cts = typing = new CancellationTokenSource();
        _ = Task.Delay(QuotationsViewModel.TypingPause, cts.Token).ContinueWith(t =>
        {
            if (!t.IsCanceled) Avalonia.Threading.Dispatcher.UIThread.Post(() => _ = load());
        }, TaskScheduler.Default);
    }
}
