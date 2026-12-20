namespace AccountingERP.Domain.Journals;

/// <summary>Input for one journal line. Exactly one of Debit/Credit must be greater than zero.</summary>
public sealed record JournalLineDraft(
    Guid AccountId,
    decimal Debit,
    decimal Credit,
    Guid? DetailAccountId = null,
    string? Description = null,
    Guid? CostCenterId = null,
    Guid? ProjectId = null,
    Guid? BranchId = null,
    string? CurrencyCode = null,
    decimal? ForeignAmount = null,
    decimal? ExchangeRate = null);
