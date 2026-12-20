using AccountingERP.Application.Abstractions;
using AccountingERP.Domain.Accounts;
using AccountingERP.Domain.Common;
using AccountingERP.Shared.Persian;

namespace AccountingERP.Application.Accounting;

/// <summary>
/// The accounts that automatic documents (invoices, cheques, stock) post to, identified by their code in the standard chart.
/// A business may rename an account but must keep its code; if one is missing the user gets a clear message instead of a wrong document.
/// </summary>
public static class StandardAccounts
{
    public const string Cash = "1101";
    public const string Bank = "1102";
    public const string PettyCash = "1103";
    public const string Receivable = "1201";
    public const string NotesReceivable = "1202";
    public const string NotesAtBank = "1204";
    public const string Inventory = "1301";
    public const string VatPurchase = "1402";
    public const string Payable = "3101";
    public const string NotesPayable = "3102";
    public const string VatSale = "3201";
    public const string SalesGoods = "6101";
    public const string SalesServices = "6102";
    public const string SalesReturns = "6103";
    public const string OtherIncome = "6202";
    public const string StockSurplus = "6203";
    public const string Cogs = "7101";
    public const string OtherExpense = "7208";
    public const string StockWaste = "7209";
    public const string StockShortage = "7210";
    public const string BankFee = "7301";

    /// <summary>The default title of each account, used in messages when an account is missing.</summary>
    public static readonly IReadOnlyDictionary<string, string> Titles = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        [Cash] = "صندوق",
        [Bank] = "بانک‌ها",
        [PettyCash] = "تنخواه‌گردان",
        [Receivable] = "حساب‌های دریافتنی (مشتریان)",
        [NotesReceivable] = "اسناد دریافتنی",
        [NotesAtBank] = "اسناد دریافتنی در جریان وصول",
        [Inventory] = "موجودی کالا",
        [VatPurchase] = "مالیات بر ارزش افزوده خرید",
        [Payable] = "حساب‌های پرداختنی (تأمین‌کنندگان)",
        [NotesPayable] = "اسناد پرداختنی",
        [VatSale] = "مالیات بر ارزش افزوده فروش",
        [SalesGoods] = "فروش کالا",
        [SalesServices] = "فروش خدمات",
        [SalesReturns] = "برگشت از فروش و تخفیفات",
        [OtherIncome] = "سایر درآمدها",
        [StockSurplus] = "مازاد انبار",
        [Cogs] = "بهای تمام‌شدهٔ کالای فروخته‌شده",
        [OtherExpense] = "سایر هزینه‌های عملیاتی",
        [StockWaste] = "ضایعات و مصرف کالا",
        [StockShortage] = "کسری انبار",
        [BankFee] = "کارمزد بانکی"
    };

    public static string Label(string code) =>
        PersianText.ToPersianDigits(code) + " - " + (Titles.TryGetValue(code, out var title) ? title : code);
}

/// <summary>Looks up the standard accounts of a company and explains clearly when one is missing or switched off.</summary>
public sealed class StandardAccountResolver
{
    private readonly IAccountRepository _accounts;

    public StandardAccountResolver(IAccountRepository accounts) => _accounts = accounts;

    public async Task<IReadOnlyDictionary<string, Account>> ResolveAsync(Guid companyId, IEnumerable<string> codes, CancellationToken cancellationToken = default)
    {
        var wanted = codes.Distinct(StringComparer.Ordinal).ToList();
        var found = await _accounts.GetByCodesAsync(companyId, wanted, cancellationToken);
        foreach (var code in wanted)
        {
            if (!found.TryGetValue(code, out var account) || !account.IsActive)
            {
                throw new DomainException(
                    ErrorCodes.StandardAccountMissing,
                    "A standard account is missing.",
                    ("account", StandardAccounts.Label(code)));
            }
        }

        return found;
    }
}
