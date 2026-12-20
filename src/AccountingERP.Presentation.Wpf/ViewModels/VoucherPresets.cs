using System;
using AccountingERP.Application.Journals;

namespace AccountingERP.Presentation.Wpf.ViewModels;

/// <summary>
/// One kind of quick document (receipt, payment, expense, income, bank deposit...). All of them are two-line documents:
/// money moves between a cash/bank account and a counter account, so one dialog serves them all with different wording and account lists.
/// </summary>
/// <param name="FundPrefixes">Account-code prefixes offered for the cash/bank side (empty = every account).</param>
/// <param name="CounterPrefixes">Account-code prefixes offered for the other side (empty = every account).</param>
public sealed record VoucherPreset(
    string Key,
    string Title,
    VoucherKind Kind,
    string FundLabel,
    string CounterLabel,
    string[] FundPrefixes,
    string[] CounterPrefixes,
    string DefaultFundCode,
    string? DefaultCounterCode,
    string DescriptionPrefix);

public static class VoucherPresets
{
    private static readonly string[] Funds = { "1101", "1102", "1103" };
    private static readonly string[] Any = Array.Empty<string>();

    public static readonly VoucherPreset CashReceipt = new(
        "voucher.receipt", "دریافت نقدی", VoucherKind.Receipt,
        "دریافت در (صندوق یا بانک)", "دریافت از (حساب مقابل)", Funds, Any, "1101", "1201", "دریافت وجه از ");

    public static readonly VoucherPreset CashPayment = new(
        "voucher.payment", "پرداخت نقدی", VoucherKind.Payment,
        "پرداخت از (صندوق یا بانک)", "پرداخت به (حساب مقابل)", Funds, Any, "1101", "3101", "پرداخت وجه به ");

    public static readonly VoucherPreset BankDeposit = new(
        "voucher.deposit", "واریز نقدی به بانک", VoucherKind.Receipt,
        "واریز به (حساب بانک)", "برداشت از (صندوق یا تنخواه‌گردان)", new[] { "1102" }, new[] { "1101", "1103" }, "1102", "1101", "واریز نقدی به بانک از ");

    public static readonly VoucherPreset InternalTransfer = new(
        "voucher.transfer", "مبادلات داخلی (انتقال بین صندوق و بانک)", VoucherKind.Payment,
        "انتقال از (صندوق یا بانک)", "انتقال به (صندوق یا بانک)", Funds, Funds, "1101", "1102", "انتقال وجه به ");

    public static readonly VoucherPreset ExpensePayment = new(
        "voucher.expense", "پرداخت هزینه", VoucherKind.Payment,
        "پرداخت از (صندوق یا بانک)", "هزینه (حساب هزینه)", Funds, new[] { "71", "72", "73" }, "1101", "7208", "پرداخت هزینه: ");

    public static readonly VoucherPreset ExpenseReturn = new(
        "voucher.expense.return", "برگشت از هزینه", VoucherKind.Receipt,
        "دریافت در (صندوق یا بانک)", "هزینه (حساب هزینه)", Funds, new[] { "71", "72", "73" }, "1101", "7208", "برگشت از هزینه: ");

    public static readonly VoucherPreset BankFeePayment = new(
        "voucher.bankfee", "پرداخت هزینهٔ کارمزد بانکی", VoucherKind.Payment,
        "پرداخت از (حساب بانک)", "هزینه (کارمزد بانکی)", new[] { "1102" }, new[] { "7301" }, "1102", "7301", "کارمزد بانکی: ");

    public static readonly VoucherPreset BankFeeReturn = new(
        "voucher.bankfee.return", "برگشت هزینهٔ کارمزد بانکی", VoucherKind.Receipt,
        "دریافت در (حساب بانک)", "هزینه (کارمزد بانکی)", new[] { "1102" }, new[] { "7301" }, "1102", "7301", "برگشت کارمزد بانکی: ");

    public static readonly VoucherPreset ServiceSale = new(
        "voucher.service", "فروش خدمات", VoucherKind.Receipt,
        "دریافت در (صندوق یا بانک)", "درآمد (حساب درآمد)", Funds, new[] { "61", "62" }, "1101", "6102", "فروش خدمات: ");

    public static readonly VoucherPreset OtherIncome = new(
        "voucher.income", "سایر درآمدها", VoucherKind.Receipt,
        "دریافت در (صندوق یا بانک)", "درآمد (حساب درآمد)", Funds, new[] { "62" }, "1101", "6202", "درآمد: ");

    public static readonly VoucherPreset ServiceSaleReturn = new(
        "voucher.service.return", "برگشت از فروش خدمات", VoucherKind.Payment,
        "پرداخت از (صندوق یا بانک)", "برگشت از فروش (حساب درآمد)", Funds, new[] { "61" }, "1101", "6103", "برگشت از فروش: ");

    public static readonly VoucherPreset OtherIncomeReturn = new(
        "voucher.income.return", "برگشت از سایر درآمدها", VoucherKind.Payment,
        "پرداخت از (صندوق یا بانک)", "درآمد (حساب درآمد)", Funds, new[] { "62" }, "1101", "6202", "برگشت از درآمد: ");
}
