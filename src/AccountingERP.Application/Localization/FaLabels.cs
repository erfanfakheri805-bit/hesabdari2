using AccountingERP.Domain.Accounts;
using AccountingERP.Domain.FiscalYears;
using AccountingERP.Domain.Journals;

namespace AccountingERP.Application.Localization;

/// <summary>
/// Persian display names of domain enums (standard accounting terminology).
/// "\u200C" is the zero-width non-joiner (نیم‌فاصله).
/// </summary>
public static class FaLabels
{
    public static string Of(DocumentState state) => state switch
    {
        DocumentState.Draft => "پیش\u200Cنویس",
        DocumentState.Approved => "تأیید\u200Cشده",
        DocumentState.Posted => "ثبت\u200Cشده",
        DocumentState.Reversed => "معکوس\u200Cشده",
        DocumentState.Cancelled => "باطل\u200Cشده",
        DocumentState.Locked => "قفل\u200Cشده",
        _ => state.ToString()
    };

    public static string Of(JournalEntryType type) => type switch
    {
        JournalEntryType.General => "سند عمومی",
        JournalEntryType.Opening => "سند افتتاحیه",
        JournalEntryType.Closing => "سند اختتامیه",
        JournalEntryType.Adjustment => "سند اصلاحی",
        JournalEntryType.Automatic => "سند خودکار",
        JournalEntryType.Reversal => "سند معکوس",
        _ => type.ToString()
    };

    public static string Of(AccountLevel level) => level switch
    {
        AccountLevel.Group => "گروه",
        AccountLevel.General => "کل",
        AccountLevel.Subsidiary => "معین",
        _ => level.ToString()
    };

    public static string Of(AccountNature nature) => nature switch
    {
        AccountNature.Asset => "دارایی",
        AccountNature.Liability => "بدهی",
        AccountNature.Equity => "حقوق صاحبان سرمایه",
        AccountNature.Revenue => "درآمد",
        AccountNature.Expense => "هزینه",
        AccountNature.Memorandum => "انتظامی",
        _ => nature.ToString()
    };

    public static string Of(BalanceSide side) => side switch
    {
        BalanceSide.Debit => "بدهکار",
        BalanceSide.Credit => "بستانکار",
        _ => side.ToString()
    };

    public static string Of(FiscalYearStatus status) => status switch
    {
        FiscalYearStatus.Draft => "پیش\u200Cنویس",
        FiscalYearStatus.Open => "باز",
        FiscalYearStatus.Closed => "بسته",
        FiscalYearStatus.Locked => "قفل\u200Cشده",
        _ => status.ToString()
    };

    public static string Of(FiscalPeriodStatus status) => status switch
    {
        FiscalPeriodStatus.Open => "باز",
        FiscalPeriodStatus.Locked => "قفل\u200Cشده",
        _ => status.ToString()
    };
}
