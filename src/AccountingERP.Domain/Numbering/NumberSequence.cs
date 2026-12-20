using AccountingERP.Domain.Common;

namespace AccountingERP.Domain.Numbering;

/// <summary>
/// A gap-free counter per company, fiscal year and document kind (for example "journal").
/// The number is consumed inside the same transaction that posts the document, so a rollback never burns a number.
/// </summary>
public sealed class NumberSequence
{
    private NumberSequence()
    {
        Key = string.Empty;
    }

    public Guid Id { get; private set; }

    public Guid CompanyId { get; private set; }

    public Guid FiscalYearId { get; private set; }

    public string Key { get; private set; }

    public long LastNumber { get; private set; }

    public long Version { get; private set; }

    public static NumberSequence Create(Guid companyId, Guid fiscalYearId, string key)
    {
        if (string.IsNullOrWhiteSpace(key))
        {
            throw new ArgumentException("A sequence key is required.", nameof(key));
        }

        return new NumberSequence
        {
            Id = Ids.New(),
            CompanyId = companyId,
            FiscalYearId = fiscalYearId,
            Key = key.Trim(),
            LastNumber = 0,
            Version = 1
        };
    }

    public long Next()
    {
        LastNumber++;
        Version++;
        return LastNumber;
    }
}
