using System.Globalization;
using AccountingERP.Application.Abstractions;
using AccountingERP.Application.Auditing;
using AccountingERP.Domain.Common;
using AccountingERP.Domain.Inventory;
using AccountingERP.Shared.Persian;

namespace AccountingERP.Application.Inventory;

public sealed record WarehouseInput(string? Code, string Name, string? Keeper = null, string? Address = null);

public sealed record WarehouseListItem(Guid Id, string Code, string Name, string? Keeper, bool IsDefault, bool IsActive, decimal StockValue);

/// <summary>Warehouses: where goods are kept. The first one ("انبار اصلی") is created automatically and is the default.</summary>
public sealed class WarehouseService
{
    public const string DefaultName = "انبار اصلی";

    private readonly IUnitOfWork _unitOfWork;
    private readonly IWarehouseRepository _warehouses;
    private readonly IStockRepository _stock;
    private readonly IAuditLog _audit;
    private readonly IClock _clock;

    public WarehouseService(IUnitOfWork unitOfWork, IWarehouseRepository warehouses, IStockRepository stock, IAuditLog audit, IClock clock)
    {
        _unitOfWork = unitOfWork;
        _warehouses = warehouses;
        _stock = stock;
        _audit = audit;
        _clock = clock;
    }

    public Task<Guid> CreateAsync(Guid companyId, WarehouseInput input, string user, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);
        return _unitOfWork.ExecuteAsync(ct => CreateCoreAsync(companyId, input, user, makeDefault: false, ct), cancellationToken);
    }

    /// <summary>Creates the main warehouse once (idempotent) and returns the default warehouse id.</summary>
    public Task<Guid> EnsureDefaultAsync(Guid companyId, string user, CancellationToken cancellationToken = default) =>
        _unitOfWork.ExecuteAsync(async ct =>
        {
            var existing = await _warehouses.FindDefaultAsync(companyId, ct);
            if (existing is not null)
            {
                return existing.Id;
            }

            var any = await _warehouses.ListAsync(companyId, ct);
            if (any.Count > 0)
            {
                var first = any.OrderBy(w => w.Code.Length).ThenBy(w => w.Code, StringComparer.Ordinal).First();
                first.SetDefault(true);
                return first.Id;
            }

            return await CreateCoreAsync(companyId, new WarehouseInput(null, DefaultName), user, makeDefault: true, ct);
        }, cancellationToken);

    public Task UpdateAsync(Guid warehouseId, WarehouseInput input, string user, CancellationToken cancellationToken = default) =>
        _unitOfWork.ExecuteAsync<bool>(async ct =>
        {
            var warehouse = await RequireAsync(warehouseId, ct);
            var before = Describe(warehouse);
            warehouse.Update(input.Name, input.Keeper, input.Address);
            await _audit.AppendAsync(AuditFactory.Create(_clock, user, "warehouse.update", nameof(Warehouse), warehouse.Id, before, Describe(warehouse)), ct);
            return true;
        }, cancellationToken);

    public Task SetActiveAsync(Guid warehouseId, bool active, string user, CancellationToken cancellationToken = default) =>
        _unitOfWork.ExecuteAsync<bool>(async ct =>
        {
            var warehouse = await RequireAsync(warehouseId, ct);
            if (!active && warehouse.IsDefault)
            {
                throw new DomainException(ErrorCodes.WarehouseDefaultProtected, "The default warehouse cannot be deactivated.");
            }

            var before = Describe(warehouse);
            warehouse.SetActive(active);
            await _audit.AppendAsync(
                AuditFactory.Create(_clock, user, active ? "warehouse.activate" : "warehouse.deactivate", nameof(Warehouse), warehouse.Id, before, Describe(warehouse)),
                ct);
            return true;
        }, cancellationToken);

    public Task SetDefaultAsync(Guid warehouseId, string user, CancellationToken cancellationToken = default) =>
        _unitOfWork.ExecuteAsync<bool>(async ct =>
        {
            var target = await RequireAsync(warehouseId, ct);
            if (!target.IsActive)
            {
                throw new DomainException(ErrorCodes.WarehouseInactive, "The warehouse is inactive.", ("warehouse", target.Name));
            }

            foreach (var warehouse in await _warehouses.ListAsync(target.CompanyId, ct))
            {
                if (warehouse.IsDefault && warehouse.Id != target.Id)
                {
                    warehouse.SetDefault(false);
                }
            }

            if (!target.IsDefault)
            {
                target.SetDefault(true);
            }

            await _audit.AppendAsync(AuditFactory.Create(_clock, user, "warehouse.set_default", nameof(Warehouse), target.Id, null, Describe(target)), ct);
            return true;
        }, cancellationToken);

    public Task<Warehouse> GetAsync(Guid warehouseId, CancellationToken cancellationToken = default) => RequireAsync(warehouseId, cancellationToken);

    public async Task<IReadOnlyList<WarehouseListItem>> ListAsync(Guid companyId, bool includeInactive = false, CancellationToken cancellationToken = default)
    {
        var warehouses = await _warehouses.ListAsync(companyId, cancellationToken);
        var balances = await _stock.GetBalancesAsync(companyId, null, null, cancellationToken);
        var values = balances.GroupBy(row => row.WarehouseId).ToDictionary(group => group.Key, group => group.Sum(row => row.ValueMinor));
        return warehouses
            .Where(w => includeInactive || w.IsActive)
            .OrderBy(w => w.Code.Length)
            .ThenBy(w => w.Code, StringComparer.Ordinal)
            .Select(w => new WarehouseListItem(w.Id, w.Code, w.Name, w.Keeper, w.IsDefault, w.IsActive, AmountStorage.FromMinor(values.GetValueOrDefault(w.Id))))
            .ToList();
    }

    private async Task<Guid> CreateCoreAsync(Guid companyId, WarehouseInput input, string user, bool makeDefault, CancellationToken ct)
    {
        var code = PersianText.ToLatinDigits(input.Code).Trim();
        if (code.Length == 0)
        {
            var existing = await _warehouses.ListAsync(companyId, ct);
            long max = 0;
            foreach (var w in existing)
            {
                if (w.Code.Length <= 15 && long.TryParse(w.Code, NumberStyles.None, CultureInfo.InvariantCulture, out var n) && n > max)
                {
                    max = n;
                }
            }

            code = (max + 1).ToString(CultureInfo.InvariantCulture);
        }

        if (await _warehouses.CodeExistsAsync(companyId, code, ct))
        {
            throw new DomainException(ErrorCodes.WarehouseCodeDuplicate, "The warehouse code is already used.", ("code", PersianText.ToPersianDigits(code)));
        }

        var warehouse = Warehouse.Create(companyId, code, input.Name, input.Keeper, input.Address, makeDefault);
        await _warehouses.AddAsync(warehouse, ct);
        await _audit.AppendAsync(AuditFactory.Create(_clock, user, "warehouse.create", nameof(Warehouse), warehouse.Id, null, Describe(warehouse)), ct);
        return warehouse.Id;
    }

    private async Task<Warehouse> RequireAsync(Guid id, CancellationToken ct) =>
        await _warehouses.GetAsync(id, ct) ?? throw new DomainException(ErrorCodes.WarehouseNotFound, "Warehouse not found.");

    private static string Describe(Warehouse w) =>
        string.Create(CultureInfo.InvariantCulture, $"code={w.Code};name={w.Name};default={w.IsDefault};active={w.IsActive}");
}

public sealed record ProductInput(
    string? Code,
    string Name,
    string Unit,
    bool IsService = false,
    decimal PurchasePrice = 0m,
    decimal SalePrice = 0m,
    decimal? VatRatePercent = null,
    decimal MinStock = 0m,
    string? Category = null,
    string? Barcode = null,
    string? Description = null);

public sealed record ProductListItem(
    Guid Id,
    string Code,
    string Name,
    string Unit,
    bool IsService,
    string? Category,
    string? Barcode,
    decimal PurchasePrice,
    decimal SalePrice,
    decimal? VatRatePercent,
    bool IsActive,
    decimal StockQuantity,
    decimal StockValue,
    decimal MinStock,
    bool BelowMinimum);

/// <summary>Goods and services. A new item gets the next free code unless the user types one.</summary>
public sealed class ProductService
{
    public const long FirstAutomaticCode = 1001;

    public static readonly IReadOnlyList<string> CommonUnits = new[]
    {
        "عدد", "کیلوگرم", "گرم", "تن", "متر", "سانتی‌متر", "متر مربع", "لیتر", "بسته", "جعبه", "کارتن", "دستگاه", "جفت", "عدل", "ساعت", "خدمت"
    };

    private readonly IUnitOfWork _unitOfWork;
    private readonly IProductRepository _products;
    private readonly IStockRepository _stock;
    private readonly IAuditLog _audit;
    private readonly IClock _clock;

    public ProductService(IUnitOfWork unitOfWork, IProductRepository products, IStockRepository stock, IAuditLog audit, IClock clock)
    {
        _unitOfWork = unitOfWork;
        _products = products;
        _stock = stock;
        _audit = audit;
        _clock = clock;
    }

    public Task<Guid> CreateAsync(Guid companyId, ProductInput input, string user, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);
        return _unitOfWork.ExecuteAsync(async ct =>
        {
            var code = PersianText.ToLatinDigits(input.Code).Trim();
            if (code.Length == 0)
            {
                code = await NextCodeAsync(companyId, ct);
            }

            var product = Product.Create(
                companyId, code, input.Name, input.Unit, input.IsService, input.PurchasePrice, input.SalePrice,
                input.VatRatePercent, input.MinStock, input.Category, input.Barcode, input.Description);
            if (await _products.CodeExistsAsync(companyId, product.Code, ct))
            {
                throw new DomainException(ErrorCodes.ProductCodeDuplicate, "The product code is already used.", ("code", PersianText.ToPersianDigits(product.Code)));
            }

            await _products.AddAsync(product, ct);
            await _audit.AppendAsync(AuditFactory.Create(_clock, user, "product.create", nameof(Product), product.Id, null, Describe(product)), ct);
            return product.Id;
        }, cancellationToken);
    }

    public Task UpdateAsync(Guid productId, ProductInput input, string user, CancellationToken cancellationToken = default) =>
        _unitOfWork.ExecuteAsync<bool>(async ct =>
        {
            var product = await RequireAsync(productId, ct);
            var before = Describe(product);
            product.Update(
                input.Name, input.Unit, input.IsService, input.PurchasePrice, input.SalePrice,
                input.VatRatePercent, input.MinStock, input.Category, input.Barcode, input.Description);
            await _audit.AppendAsync(AuditFactory.Create(_clock, user, "product.update", nameof(Product), product.Id, before, Describe(product)), ct);
            return true;
        }, cancellationToken);

    public Task SetActiveAsync(Guid productId, bool active, string user, CancellationToken cancellationToken = default) =>
        _unitOfWork.ExecuteAsync<bool>(async ct =>
        {
            var product = await RequireAsync(productId, ct);
            var before = Describe(product);
            product.SetActive(active);
            await _audit.AppendAsync(
                AuditFactory.Create(_clock, user, active ? "product.activate" : "product.deactivate", nameof(Product), product.Id, before, Describe(product)),
                ct);
            return true;
        }, cancellationToken);

    public Task<Product> GetAsync(Guid productId, CancellationToken cancellationToken = default) => RequireAsync(productId, cancellationToken);

    public async Task<IReadOnlyList<ProductListItem>> ListAsync(
        Guid companyId,
        string? search = null,
        bool includeInactive = false,
        CancellationToken cancellationToken = default)
    {
        var products = await _products.ListAsync(companyId, cancellationToken);
        var balances = await _stock.GetBalancesAsync(companyId, null, null, cancellationToken);
        var qty = balances.GroupBy(row => row.ProductId).ToDictionary(g => g.Key, g => (Qty: g.Sum(r => r.QuantityMilli), Value: g.Sum(r => r.ValueMinor)));

        return products
            .Where(p => includeInactive || p.IsActive)
            .Where(p => Matches(p, search))
            .OrderBy(p => p.Code.Length)
            .ThenBy(p => p.Code, StringComparer.Ordinal)
            .Select(p =>
            {
                var stock = qty.GetValueOrDefault(p.Id);
                var below = p.TracksStock && p.MinStockMilli > 0 && stock.Qty <= p.MinStockMilli;
                return new ProductListItem(
                    p.Id, p.Code, p.Name, p.Unit, p.IsService, p.Category, p.Barcode, p.PurchasePrice, p.SalePrice, p.VatRatePercent,
                    p.IsActive, QuantityStorage.FromMilli(stock.Qty), AmountStorage.FromMinor(stock.Value), p.MinStock, below);
            })
            .ToList();
    }

    private async Task<string> NextCodeAsync(Guid companyId, CancellationToken ct)
    {
        var all = await _products.ListAsync(companyId, ct);
        var max = FirstAutomaticCode - 1;
        foreach (var p in all)
        {
            if (p.Code.Length <= 15 && long.TryParse(p.Code, NumberStyles.None, CultureInfo.InvariantCulture, out var n) && n > max)
            {
                max = n;
            }
        }

        return (max + 1).ToString(CultureInfo.InvariantCulture);
    }

    private async Task<Product> RequireAsync(Guid id, CancellationToken ct) =>
        await _products.GetAsync(id, ct) ?? throw new DomainException(ErrorCodes.ProductNotFound, "Product not found.");

    private static bool Matches(Product product, string? search)
    {
        if (string.IsNullOrWhiteSpace(search))
        {
            return true;
        }

        return PersianText.ContainsNormalized(product.Name, search)
            || PersianText.ContainsNormalized(product.Code, search)
            || PersianText.ContainsNormalized(product.Barcode, search)
            || PersianText.ContainsNormalized(product.Category, search);
    }

    private static string Describe(Product p) =>
        string.Create(CultureInfo.InvariantCulture, $"code={p.Code};name={p.Name};unit={p.Unit};service={p.IsService};buy={p.PurchasePriceMinor};sell={p.SalePriceMinor};active={p.IsActive}");
}
