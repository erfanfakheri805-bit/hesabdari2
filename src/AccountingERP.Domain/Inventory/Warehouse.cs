using AccountingERP.Domain.Common;
using AccountingERP.Shared.Persian;

namespace AccountingERP.Domain.Inventory;

/// <summary>A place where goods are kept. One warehouse is the default (used when a document does not name one).</summary>
public sealed class Warehouse
{
    private Warehouse()
    {
        Code = string.Empty;
        Name = string.Empty;
    }

    public Guid Id { get; private set; }

    public Guid CompanyId { get; private set; }

    public string Code { get; private set; }

    public string Name { get; private set; }

    public string? Keeper { get; private set; }

    public string? Address { get; private set; }

    public bool IsDefault { get; private set; }

    public bool IsActive { get; private set; }

    public long Version { get; private set; }

    public static Warehouse Create(Guid companyId, string code, string name, string? keeper = null, string? address = null, bool isDefault = false, Guid? id = null)
    {
        var warehouse = new Warehouse
        {
            Id = id ?? Ids.New(),
            CompanyId = companyId,
            Code = NormalizeCode(code),
            IsDefault = isDefault,
            IsActive = true,
            Version = 1
        };
        warehouse.Apply(name, keeper, address);
        return warehouse;
    }

    public void Update(string name, string? keeper, string? address)
    {
        Apply(name, keeper, address);
        Version++;
    }

    public void SetActive(bool active)
    {
        IsActive = active;
        Version++;
    }

    public void SetDefault(bool isDefault)
    {
        IsDefault = isDefault;
        Version++;
    }

    private void Apply(string name, string? keeper, string? address)
    {
        var cleaned = PersianText.NormalizeLetters(name).Trim();
        if (cleaned.Length == 0 || cleaned.Length > 200)
        {
            throw new DomainException(ErrorCodes.WarehouseNameRequired, "The warehouse name is required (at most 200 characters).");
        }

        Name = cleaned;
        Keeper = Clean(keeper, 200);
        Address = Clean(address, 500);
    }

    private static string NormalizeCode(string? code)
    {
        var cleaned = PersianText.ToLatinDigits(code).Trim();
        if (cleaned.Length == 0 || cleaned.Length > 20 || !cleaned.All(char.IsAsciiDigit))
        {
            throw new DomainException(ErrorCodes.AccountCodeInvalid, "The code must contain only digits.", ("code", code ?? string.Empty));
        }

        return cleaned;
    }

    private static string? Clean(string? text, int max)
    {
        var cleaned = PersianText.NormalizeLetters(text).Trim();
        return cleaned.Length == 0 ? null : (cleaned.Length > max ? cleaned.Substring(0, max) : cleaned);
    }
}
