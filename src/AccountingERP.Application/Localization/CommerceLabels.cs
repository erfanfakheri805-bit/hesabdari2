using AccountingERP.Domain.Banking;
using AccountingERP.Domain.Cheques;
using AccountingERP.Domain.Inventory;
using AccountingERP.Domain.Parties;

namespace AccountingERP.Application.Localization;

/// <summary>Persian names of the trade enums, in one place so every screen and report says the same words.</summary>
public static class CommerceLabels
{
    public static string PartyKind(PartyKind kind) => kind switch
    {
        Domain.Parties.PartyKind.Customer => "مشتری",
        Domain.Parties.PartyKind.Supplier => "تأمین‌کننده",
        Domain.Parties.PartyKind.Both => "مشتری و تأمین‌کننده",
        _ => "سایر"
    };

    public static string ChequeStatus(ChequeStatus status) => status switch
    {
        Domain.Cheques.ChequeStatus.InHand => "نزد صندوق",
        Domain.Cheques.ChequeStatus.Deposited => "در جریان وصول (نزد بانک)",
        Domain.Cheques.ChequeStatus.Collected => "وصول‌شده",
        Domain.Cheques.ChequeStatus.Bounced => "برگشتی",
        Domain.Cheques.ChequeStatus.Endorsed => "خرج‌شده",
        Domain.Cheques.ChequeStatus.Cancelled => "باطل‌شده",
        Domain.Cheques.ChequeStatus.Issued => "صادرشده (در انتظار پاس)",
        Domain.Cheques.ChequeStatus.Passed => "پاس‌شده",
        Domain.Cheques.ChequeStatus.Returned => "برگشت‌خورده",
        _ => status.ToString()
    };

    public static string ChequeDirection(ChequeDirection direction) =>
        direction == Domain.Cheques.ChequeDirection.Received ? "دریافتی" : "پرداختی";

    public static string CashBoxKind(CashBoxKind kind) =>
        kind == Domain.Banking.CashBoxKind.PettyCash ? "تنخواه‌گردان" : "صندوق";

    public static string StockKind(StockMovementKind kind) => kind switch
    {
        StockMovementKind.Opening => "موجودی اول دوره",
        StockMovementKind.PurchaseReceipt => "خرید",
        StockMovementKind.SaleIssue => "فروش",
        StockMovementKind.SaleReturnReceipt => "برگشت از فروش",
        StockMovementKind.PurchaseReturnIssue => "برگشت از خرید",
        StockMovementKind.ManualReceipt => "ورود کالا",
        StockMovementKind.ManualIssue => "خروج کالا",
        StockMovementKind.TransferIn => "انتقال (ورود)",
        StockMovementKind.TransferOut => "انتقال (خروج)",
        StockMovementKind.CountSurplus => "مازاد شمارش",
        StockMovementKind.CountShortage => "کسری شمارش",
        StockMovementKind.Waste => "ضایعات",
        StockMovementKind.AssemblyIn => "تولید (ورود محصول)",
        StockMovementKind.AssemblyOut => "تولید (مصرف مواد)",
        StockMovementKind.Reversal => "برگشت سند",
        _ => kind.ToString()
    };
}
