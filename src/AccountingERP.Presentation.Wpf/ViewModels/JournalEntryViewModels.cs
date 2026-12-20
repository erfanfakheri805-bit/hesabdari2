using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Input;
using AccountingERP.Application.Companies;
using AccountingERP.Application.Journals;
using AccountingERP.Domain.Common;
using AccountingERP.Domain.Journals;
using AccountingERP.Presentation.Wpf.Mvvm;
using AccountingERP.Presentation.Wpf.Services;
using AccountingERP.Shared.Persian;
using Microsoft.Extensions.DependencyInjection;

namespace AccountingERP.Presentation.Wpf.ViewModels;

public sealed record AccountOption(Guid Id, string Display);

public sealed record DetailOption(Guid? Id, string Display)
{
    public static readonly DetailOption None = new(null, "— بدون تفصیلی —");
}

/// <summary>One editable row of the journal entry form.</summary>
public sealed class JournalLineRow : ObservableObject
{
    private int _number;
    private AccountOption? _account;
    private DetailOption _detail = DetailOption.None;
    private string _debitText = string.Empty;
    private string _creditText = string.Empty;
    private string _description = string.Empty;

    public int Number
    {
        get => _number;
        set
        {
            if (SetProperty(ref _number, value))
            {
                OnPropertyChanged(nameof(NumberText));
            }
        }
    }

    public string NumberText => UiText.Number(_number);

    public AccountOption? Account
    {
        get => _account;
        set => SetProperty(ref _account, value);
    }

    public DetailOption Detail
    {
        get => _detail;
        set => SetProperty(ref _detail, value ?? DetailOption.None);
    }

    public string DebitText
    {
        get => _debitText;
        set => SetProperty(ref _debitText, value ?? string.Empty);
    }

    public string CreditText
    {
        get => _creditText;
        set => SetProperty(ref _creditText, value ?? string.Empty);
    }

    public string Description
    {
        get => _description;
        set => SetProperty(ref _description, value ?? string.Empty);
    }
}

/// <summary>The journal entry form: Jalali date, description, any number of lines, live balance check.</summary>
public sealed class JournalEntryViewModel : DialogViewModelBase
{
    private readonly ServiceRunner _runner;
    private readonly CurrentContext _context;
    private readonly JournalEntryType _type;
    private string _totalDebitText = string.Empty;
    private string _totalCreditText = string.Empty;
    private string _differenceText = string.Empty;
    private bool _isBalanced;
    private bool _hasInvalidAmount;

    public JournalEntryViewModel(
        ServiceRunner runner,
        CurrentContext context,
        IReadOnlyList<AccountOption> accounts,
        IReadOnlyList<DetailOption> details,
        JournalEntryType type = JournalEntryType.General,
        string title = "سند حسابداری جدید")
    {
        _runner = runner;
        _context = context;
        _type = type;
        Title = title;
        Accounts = accounts;
        Details = new[] { DetailOption.None }.Concat(details).ToList();

        var today = UiText.Today;
        DateText = UiText.Date(today >= context.FiscalYearStart && today <= context.FiscalYearEnd ? today : context.FiscalYearStart);

        Lines = new ObservableCollection<JournalLineRow>();
        Lines.CollectionChanged += (_, _) =>
        {
            Renumber();
            UpdateTotals();
        };
        AddRow();
        AddRow();

        AddLineCommand = new RelayCommand(AddRow);
        RemoveLineCommand = new RelayCommand<JournalLineRow>(RemoveRow);
        SaveDraftCommand = new AsyncRelayCommand(() => SaveAsync(post: false));
        SavePostCommand = new AsyncRelayCommand(() => SaveAsync(post: true));
        CancelCommand = new RelayCommand(() => Close(false));
    }

    public string Title { get; }

    public IReadOnlyList<AccountOption> Accounts { get; }

    public IReadOnlyList<DetailOption> Details { get; }

    public ObservableCollection<JournalLineRow> Lines { get; }

    public string DateText { get; set; }

    public string Description { get; set; } = string.Empty;

    public string Reference { get; set; } = string.Empty;

    /// <summary>Column titles that tell which unit the amounts are typed in.</summary>
    public string DebitHeader => "بدهکار (" + UiText.Unit.Label + ")";

    public string CreditHeader => "بستانکار (" + UiText.Unit.Label + ")";

    /// <summary>The id of the document that was created (valid after the dialog was confirmed).</summary>
    public Guid CreatedEntryId { get; private set; }

    public string TotalDebitText
    {
        get => _totalDebitText;
        private set => SetProperty(ref _totalDebitText, value);
    }

    public string TotalCreditText
    {
        get => _totalCreditText;
        private set => SetProperty(ref _totalCreditText, value);
    }

    public string DifferenceText
    {
        get => _differenceText;
        private set => SetProperty(ref _differenceText, value);
    }

    public bool IsBalanced
    {
        get => _isBalanced;
        private set
        {
            if (SetProperty(ref _isBalanced, value))
            {
                OnPropertyChanged(nameof(IsNotBalanced));
            }
        }
    }

    public bool IsNotBalanced => !_isBalanced;

    public bool HasInvalidAmount
    {
        get => _hasInvalidAmount;
        private set => SetProperty(ref _hasInvalidAmount, value);
    }

    public ICommand AddLineCommand { get; }

    public ICommand RemoveLineCommand { get; }

    public ICommand SaveDraftCommand { get; }

    public ICommand SavePostCommand { get; }

    public ICommand CancelCommand { get; }

    private void AddRow()
    {
        var row = new JournalLineRow();
        row.PropertyChanged += (_, _) => UpdateTotals();
        Lines.Add(row);
    }

    private void RemoveRow(JournalLineRow? row)
    {
        if (row is not null && Lines.Count > 2)
        {
            Lines.Remove(row);
        }
    }

    private void Renumber()
    {
        for (var index = 0; index < Lines.Count; index++)
        {
            Lines[index].Number = index + 1;
        }
    }

    private static JournalFormLine ToFormLine(JournalLineRow row) =>
        new(row.Account?.Id, row.Detail.Id, row.DebitText, row.CreditText, row.Description);

    private void UpdateTotals()
    {
        var totals = JournalForm.Totals(Lines.Select(ToFormLine), UiText.Unit);
        TotalDebitText = UiText.Amount(totals.Debit);
        TotalCreditText = UiText.Amount(totals.Credit);
        DifferenceText = UiText.Amount(Math.Abs(totals.Difference));
        HasInvalidAmount = totals.HasInvalidAmount;
        IsBalanced = totals.IsBalanced;
    }

    private void CompactEmptyRows()
    {
        for (var index = Lines.Count - 1; index >= 0; index--)
        {
            if (JournalForm.IsEmpty(ToFormLine(Lines[index])))
            {
                Lines.RemoveAt(index);
            }
        }
    }

    private Task SaveAsync(bool post) => ExecuteAsync(async () =>
    {
        CompactEmptyRows();
        var formLines = Lines.Select(ToFormLine).ToList();
        if (formLines.Count == 0)
        {
            AddRow();
            AddRow();
        }

        var date = JournalForm.ParseDate(DateText);
        var drafts = JournalForm.ToDrafts(formLines, UiText.Unit);
        var reference = string.IsNullOrWhiteSpace(Reference) ? null : Reference;
        var command = new CreateJournalCommand(
            _context.CompanyId,
            date,
            _type,
            Description,
            reference,
            drafts,
            AppUser.Name);

        if (post)
        {
            (Guid Id, long Number) created = await _runner.RunAsync(provider =>
                provider.GetRequiredService<JournalService>().CreatePostedAsync(command));
            CreatedEntryId = created.Id;
        }
        else
        {
            CreatedEntryId = await _runner.RunAsync(provider =>
                provider.GetRequiredService<JournalService>().CreateDraftAsync(command));
        }

        Close(true);
    });
}

/// <summary>Quick receipt or payment: one cash/bank line and one counter line, posted in one step.</summary>
public sealed class VoucherViewModel : DialogViewModelBase
{
    private readonly ServiceRunner _runner;
    private readonly CurrentContext _context;
    private readonly VoucherPreset _preset;

    public VoucherViewModel(
        VoucherKind kind,
        ServiceRunner runner,
        CurrentContext context,
        IReadOnlyList<AccountOption> accounts,
        IReadOnlyList<DetailOption> details)
        : this(kind == VoucherKind.Receipt ? VoucherPresets.CashReceipt : VoucherPresets.CashPayment, runner, context, accounts, accounts, details)
    {
    }

    public VoucherViewModel(
        VoucherPreset preset,
        ServiceRunner runner,
        CurrentContext context,
        IReadOnlyList<AccountOption> fundAccounts,
        IReadOnlyList<AccountOption> counterAccounts,
        IReadOnlyList<DetailOption> details)
    {
        _preset = preset;
        _runner = runner;
        _context = context;
        Kind = preset.Kind;
        FundAccounts = fundAccounts;
        CounterAccounts = counterAccounts;
        Details = new[] { DetailOption.None }.Concat(details).ToList();
        Title = preset.Title;
        CashLabel = preset.FundLabel;
        CounterLabel = preset.CounterLabel;
        SelectedCash = Find(fundAccounts, preset.DefaultFundCode) ?? fundAccounts.FirstOrDefault();
        SelectedCounter = Find(counterAccounts, preset.DefaultCounterCode);
        SelectedDetail = DetailOption.None;

        var today = UiText.Today;
        DateText = UiText.Date(today >= context.FiscalYearStart && today <= context.FiscalYearEnd ? today : context.FiscalYearStart);

        SaveCommand = new AsyncRelayCommand(SaveAsync);
        CancelCommand = new RelayCommand(() => Close(false));
    }

    public VoucherKind Kind { get; }

    public string Title { get; }

    public string CashLabel { get; }

    public string CounterLabel { get; }

    public string AmountLabel => "مبلغ (" + UiText.Unit.Label + ")";

    public IReadOnlyList<AccountOption> FundAccounts { get; }

    public IReadOnlyList<AccountOption> CounterAccounts { get; }

    public IReadOnlyList<DetailOption> Details { get; }

    public AccountOption? SelectedCash { get; set; }

    public AccountOption? SelectedCounter { get; set; }

    public DetailOption SelectedDetail { get; set; }

    public string DateText { get; set; }

    public string AmountText { get; set; } = string.Empty;

    public string Description { get; set; } = string.Empty;

    public ICommand SaveCommand { get; }

    public ICommand CancelCommand { get; }

    private static AccountOption? Find(IReadOnlyList<AccountOption> options, string? code)
    {
        if (string.IsNullOrEmpty(code))
        {
            return null;
        }

        var prefix = PersianText.ToPersianDigits(code);
        return options.FirstOrDefault(option => option.Display.StartsWith(prefix, StringComparison.Ordinal));
    }

    private Task SaveAsync() => ExecuteAsync(async () =>
    {
        var cash = SelectedCash;
        var counter = SelectedCounter;
        if (cash is null || counter is null)
        {
            ErrorMessage = "حساب صندوق یا بانک و حساب مقابل را انتخاب کنید.";
            return;
        }

        var date = JournalForm.ParseDate(DateText);
        if (string.IsNullOrWhiteSpace(AmountText) || !JournalForm.TryParse(AmountText, UiText.Unit, out var amount))
        {
            throw new DomainException(ErrorCodes.VoucherAmountInvalid, "The amount is missing or not a number.");
        }

        var description = string.IsNullOrWhiteSpace(Description) ? _preset.DescriptionPrefix + counter.Display : Description;
        var command = new VoucherCommand(
            _context.CompanyId,
            Kind,
            date,
            cash.Id,
            counter.Id,
            SelectedDetail.Id,
            amount,
            description,
            AppUser.Name);
        await _runner.RunAsync(provider => provider.GetRequiredService<VoucherService>().CreateAsync(command));
        Close(true);
    });
}
