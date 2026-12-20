namespace AccountingERP.Domain.Common;

/// <summary>
/// Stable machine-readable error codes. Every code must have a Persian message in
/// AccountingERP.Application.Localization.FaMessages (enforced by a unit test).
/// </summary>
public static class ErrorCodes
{
    // Journal entries
    public const string JournalDescriptionRequired = "journal.description_required";
    public const string JournalMinLines = "journal.min_lines";
    public const string JournalUnbalanced = "journal.unbalanced";
    public const string JournalLineAccountRequired = "journal.line.account_required";
    public const string JournalLineNegative = "journal.line.negative";
    public const string JournalLineBothSides = "journal.line.both_sides";
    public const string JournalLineZero = "journal.line.zero";
    public const string JournalLinePrecision = "journal.line.precision";
    public const string JournalLineForeignInvalid = "journal.line.foreign_invalid";
    public const string JournalNotEditable = "journal.not_editable";
    public const string JournalInvalidTransition = "journal.invalid_transition";
    public const string JournalNotFound = "journal.not_found";
    public const string JournalOnlyPostedReversible = "journal.only_posted_reversible";
    public const string JournalLocked = "journal.locked";
    public const string JournalCancelReasonRequired = "journal.cancel_reason_required";
    public const string JournalAmountTooLarge = "journal.amount_too_large";

    // Fiscal years
    public const string FiscalNotFound = "fiscal.not_found";
    public const string FiscalNoYearForDate = "fiscal.no_year_for_date";
    public const string FiscalNotOpen = "fiscal.not_open";
    public const string FiscalDateOutOfRange = "fiscal.date_out_of_range";
    public const string FiscalPeriodLocked = "fiscal.period_locked";
    public const string FiscalInvalidTransition = "fiscal.invalid_transition";
    public const string FiscalPeriodNotFound = "fiscal.period_not_found";
    public const string FiscalStartInvalid = "fiscal.start_invalid";
    public const string FiscalOverlap = "fiscal.overlap";

    // Chart of accounts
    public const string AccountNotFound = "account.not_found";
    public const string AccountInactive = "account.inactive";
    public const string AccountNotPostable = "account.not_postable";
    public const string AccountDetailRequired = "account.detail_required";
    public const string AccountCodeInvalid = "account.code_invalid";
    public const string AccountCodeDuplicate = "account.code_duplicate";
    public const string AccountParentInvalid = "account.parent_invalid";
    public const string AccountTitleRequired = "account.title_required";
    public const string AccountDetailFlagInvalid = "account.detail_flag_invalid";
    public const string DetailNotFound = "detail.not_found";
    public const string DetailInactive = "detail.inactive";
    public const string DetailCodeDuplicate = "detail.code_duplicate";

    // Company and setup
    public const string CompanyNameInvalid = "company.name_invalid";
    public const string CompanyAlreadyExists = "company.already_exists";
    public const string SetupYearInvalid = "setup.year_invalid";

    // Data-entry forms, vouchers and reports
    public const string JournalFormDateInvalid = "journal.form.date_invalid";
    public const string JournalFormAmountInvalid = "journal.form.amount_invalid";
    public const string JournalFormNoLines = "journal.form.no_lines";
    public const string VoucherAmountInvalid = "voucher.amount_invalid";
    public const string ReportAccountRequired = "report.account_required";
    public const string ReportDateInvalid = "report.date_invalid";

    // Backup and restore
    public const string BackupFailed = "backup.failed";
    public const string BackupInvalid = "backup.invalid";
    public const string RestoreFailed = "restore.failed";

    // Parties
    public const string PartyNameRequired = "party.name_required";
    public const string PartyNationalIdInvalid = "party.national_id_invalid";
    public const string PartyNumberInvalid = "party.number_invalid";
    public const string PartyNotFound = "party.not_found";
    public const string PartyInactive = "party.inactive";
    public const string PartyCreditInvalid = "party.credit_invalid";
    public const string PartyMiscProtected = "party.misc_protected";
    public const string StandardAccountMissing = "account.standard_missing";

    // Settings
    public const string SettingsVatInvalid = "settings.vat_invalid";

    // Warehouses and goods
    public const string WarehouseNameRequired = "warehouse.name_required";
    public const string WarehouseNotFound = "warehouse.not_found";
    public const string WarehouseInactive = "warehouse.inactive";
    public const string WarehouseCodeDuplicate = "warehouse.code_duplicate";
    public const string ProductNameRequired = "product.name_required";
    public const string ProductCodeInvalid = "product.code_invalid";
    public const string ProductCodeDuplicate = "product.code_duplicate";
    public const string ProductNotFound = "product.not_found";
    public const string ProductInactive = "product.inactive";
    public const string ProductPriceInvalid = "product.price_invalid";
    public const string ProductVatInvalid = "product.vat_invalid";
    public const string ProductUnitRequired = "product.unit_required";
    public const string StockQuantityInvalid = "stock.quantity_invalid";
    public const string StockInsufficient = "stock.insufficient";
    public const string StockNoLines = "stock.no_lines";
    public const string StockServiceItem = "stock.service_item";
    public const string StockTransferSameWarehouse = "stock.transfer_same_warehouse";
    public const string StockCostInvalid = "stock.cost_invalid";
    public const string StockDocumentNotFound = "stock.document_not_found";
    public const string StockAlreadyReversed = "stock.already_reversed";
    public const string StockCountInvalid = "stock.count_invalid";

    // Warehouses and goods (2)
    public const string WarehouseDefaultProtected = "warehouse.default_protected";
    public const string StockNoDifference = "stock.no_difference";

    // Stock documents
    public const string StockDocumentLinked = "stock.document_linked";

    // Banks and cash boxes
    public const string BankNameRequired = "bank.name_required";
    public const string BankNumberInvalid = "bank.number_invalid";
    public const string BankCardInvalid = "bank.card_invalid";
    public const string BankIbanInvalid = "bank.iban_invalid";
    public const string BankNotFound = "bank.not_found";
    public const string BankInactive = "bank.inactive";
    public const string CashBoxTitleRequired = "cashbox.title_required";
    public const string CashBoxNotFound = "cashbox.not_found";
    public const string CashBoxInactive = "cashbox.inactive";

    // Cheques
    public const string ChequeNumberInvalid = "cheque.number_invalid";
    public const string ChequeAmountInvalid = "cheque.amount_invalid";
    public const string ChequeBankRequired = "cheque.bank_required";
    public const string ChequeSayadInvalid = "cheque.sayad_invalid";
    public const string ChequeDuplicate = "cheque.duplicate";
    public const string ChequeNotFound = "cheque.not_found";
    public const string ChequeStatusInvalid = "cheque.status_invalid";
    public const string ChequeBankAccountRequired = "cheque.bank_account_required";
    public const string ChequePartOfInvoice = "cheque.part_of_invoice";
    public const string ChequeEndorseSameParty = "cheque.endorse_same_party";
    public const string ChequeBookNotFound = "chequebook.not_found";
    public const string ChequeBookInvalid = "chequebook.invalid";
    public const string ChequeLeafOutOfRange = "chequebook.leaf_out_of_range";
    public const string ChequeLeafUsed = "chequebook.leaf_used";

    // Invoices
    public const string InvoiceNoLines = "invoice.no_lines";
    public const string InvoiceLineInvalid = "invoice.line_invalid";
    public const string InvoiceLineDiscountInvalid = "invoice.line_discount_invalid";
    public const string InvoiceHeaderDiscountInvalid = "invoice.header_discount_invalid";
    public const string InvoicePaymentInvalid = "invoice.payment_invalid";
    public const string InvoicePaymentTargetMissing = "invoice.payment_target_missing";
    public const string InvoiceReturnMethodInvalid = "invoice.return_method_invalid";
    public const string InvoiceNotFound = "invoice.not_found";
    public const string InvoiceAlreadyCancelled = "invoice.already_cancelled";
    public const string InvoiceChequeInUse = "invoice.cheque_in_use";
    public const string PartyCreditExceeded = "party.credit_exceeded";

    // Common
    public const string ConcurrencyConflict = "common.concurrency_conflict";
    public const string OperationCancelled = "common.cancelled";
    public const string Unexpected = "common.unexpected";
}
