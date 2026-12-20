using AccountingERP.Domain.Common;
using AccountingERP.Shared.Persian;

namespace AccountingERP.Domain.Companies;

/// <summary>The company whose books live in this database (one SQLite file per company).</summary>
public sealed class Company
{
    private Company()
    {
        Name = string.Empty;
    }

    public Guid Id { get; private set; }

    public string Name { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public long Version { get; private set; }

    public static Company Create(string name, DateTimeOffset now, Guid? id = null)
    {
        return new Company
        {
            Id = id ?? Ids.New(),
            Name = NormalizeName(name),
            CreatedAt = now,
            Version = 1
        };
    }

    public void Rename(string name)
    {
        Name = NormalizeName(name);
        Version++;
    }

    private static string NormalizeName(string? name)
    {
        var cleaned = PersianText.NormalizeLetters(name).Trim();
        if (cleaned.Length == 0 || cleaned.Length > 200)
        {
            throw new DomainException(
                ErrorCodes.CompanyNameInvalid,
                "The company name is required and may have at most 200 characters.");
        }

        return cleaned;
    }
}
