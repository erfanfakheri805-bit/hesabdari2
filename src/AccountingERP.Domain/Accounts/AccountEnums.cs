namespace AccountingERP.Domain.Accounts;

/// <summary>Hierarchy of the chart of accounts: گروه → کل → معین. (تفصیلی accounts are separate, floating.)</summary>
public enum AccountLevel
{
    Group = 1,
    General = 2,
    Subsidiary = 3
}

public enum AccountNature
{
    Asset = 1,
    Liability = 2,
    Equity = 3,
    Revenue = 4,
    Expense = 5,
    Memorandum = 6
}

public enum BalanceSide
{
    Debit = 1,
    Credit = 2
}
