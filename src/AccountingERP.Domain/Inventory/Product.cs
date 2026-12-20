using AccountingERP.Domain.Common;
using AccountingERP.Shared.Persian;

namespace AccountingERP.Domain.Inventory;

/// <summary>
/// A good (کالا) or a service (خدمت). Goods keep stock; services do not. Prices are stored as integer minor units like every amount.
/// </summary>
public sealed class Product
{
    private Product()
    {
        Code = string.Empty;
        Name = string.Empty;
        Unit = string.Empty;
    }

    public Guid Id { get; private set; }

    public Guid CompanyId { get; private set; }

    public string Code { get; private set; }

    public string Name { get; private set; }

    public string Unit { get; private set; }

    /// <summary>A service has no stock: selling it posts revenue only.</summary>
    public bool IsService { get; private set; }

    public string? Category { get; private set; }

    public string? Barcode { get; private set; }

    public long PurchasePriceMinor { get; private set; }

    public long SalePriceMinor { get; private set; }

    /// <summary>The VAT rate of this item in percent; null means "use the company rate", 0 means exempt.</summary>
    public decimal? VatRatePercent { get; private set; }

    /// <summary>When the stock falls to this quantity the item appears in the "to reorder" list (0 = not watched).</summary>
    public long MinStockMilli { get; private set; }

    public string? Description { get; private set; }

    public bool IsActive { get; private set; }

    public long Version { get; private set; }

    public bool TracksStock => !IsService;

    public decimal PurchasePrice => AmountStorage.FromMinor(PurchasePriceMinor);

    public decimal SalePrice => AmountStorage.FromMinor(SalePriceMinor);

    public decimal MinStock => QuantityStorage.FromMilli(MinStockMilli);

    public string Label => PersianText.ToPersianDigits(Code) + " - " + Name;

    public static Product Create(
        Guid companyId,
        string code,
        string name,
        string unit,
        bool isService = false,
        decimal purchasePrice = 0m,
        decimal salePrice = 0m,
        decimal? vatRatePercent = null,
        decimal minStock = 0m,
        string? category = null,
        string? barcode = null,
        string? description = null,
        Guid? id = null)
    {
        var product = new Product
        {
            Id = id ?? Ids.New(),
            CompanyId = companyId,
            Code = NormalizeCode(code),
            IsActive = true,
            Version = 1
        };
        product.Apply(name, unit, isService, purchasePrice, salePrice, vatRatePercent, minStock, category, barcode, description);
        return product;
    }

    public void Update(
        string name,
        string unit,
        bool isService,
        decimal purchasePrice,
        decimal salePrice,
        decimal? vatRatePercent,
        decimal minStock,
        string? category,
        string? barcode,
        string? description)
    {
        Apply(name, unit, isService, purchasePrice, salePrice, vatRatePercent, minStock, category, barcode, description);
        Version++;
    }

    public void SetActive(bool active)
    {
        IsActive = active;
        Version++;
    }

    private void Apply(
        string name,
        string unit,
        bool isService,
        decimal purchasePrice,
        decimal salePrice,
        decimal? vatRatePercent,
        decimal minStock,
        string? category,
        string? barcode,
        string? description)
    {
        var cleanName = PersianText.NormalizeLetters(name).Trim();
        if (cleanName.Length == 0 || cleanName.Length > 200)
        {
            throw new DomainException(ErrorCodes.ProductNameRequired, "The product name is required (at most 200 characters).");
        }

        var cleanUnit = PersianText.NormalizeLetters(unit).Trim();
        if (cleanUnit.Length == 0 || cleanUnit.Length > 30)
        {
            throw new DomainException(ErrorCodes.ProductUnitRequired, "The unit is required (at most 30 characters).");
        }

        if (purchasePrice < 0m || salePrice < 0m || purchasePrice > AmountStorage.MaxAbsAmount || salePrice > AmountStorage.MaxAbsAmount)
        {
            throw new DomainException(ErrorCodes.ProductPriceInvalid, "A price cannot be negative.");
        }

        if (vatRatePercent is < 0m or > 100m)
        {
            throw new DomainException(ErrorCodes.ProductVatInvalid, "The VAT rate must be between 0 and 100.");
        }

        if (minStock < 0m || !QuantityStorage.IsExact(minStock))
        {
            throw new DomainException(ErrorCodes.StockQuantityInvalid, "The minimum stock must be zero or more with at most three decimals.");
        }

        Name = cleanName;
        Unit = cleanUnit;
        IsService = isService;
        PurchasePriceMinor = AmountStorage.ToMinor(purchasePrice);
        SalePriceMinor = AmountStorage.ToMinor(salePrice);
        VatRatePercent = vatRatePercent;
        MinStockMilli = isService ? 0 : QuantityStorage.ToMilli(minStock);
        Category = Clean(category, 100);
        Barcode = Clean(barcode, 50);
        Description = Clean(description, 1000);
    }

    private static string NormalizeCode(string? code)
    {
        var cleaned = PersianText.ToLatinDigits(code).Trim();
        if (cleaned.Length == 0 || cleaned.Length > 20 || !cleaned.All(ch => char.IsAsciiLetterOrDigit(ch) || ch == '-'))
        {
            throw new DomainException(ErrorCodes.ProductCodeInvalid, "The product code is invalid.", ("code", code ?? string.Empty));
        }

        return cleaned.ToUpperInvariant();
    }

    private static string? Clean(string? text, int max)
    {
        var cleaned = PersianText.NormalizeLetters(text).Trim();
        return cleaned.Length == 0 ? null : (cleaned.Length > max ? cleaned.Substring(0, max) : cleaned);
    }
}
