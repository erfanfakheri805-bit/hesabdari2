namespace AccountingERP.Domain.Parties;

/// <summary>What a person or company is to this business.</summary>
public enum PartyKind
{
    Customer = 1,
    Supplier = 2,
    Both = 3,
    Other = 4
}
