using AccountingERP.Application.Accounting;
using AccountingERP.Application.Inventory;
using AccountingERP.Application.Settings;
using AccountingERP.Domain.Common;
using AccountingERP.Domain.Inventory;
using AccountingERP.Domain.Journals;
using AccountingERP.UnitTests.TestSupport;

namespace AccountingERP.UnitTests.Commerce;

public class SettingsAndSetupTests
{
    [Fact]
    public async Task Settings_DefaultToTheLawRate_AndCanBeSaved()
    {
        var shop = await CommerceFixture.CreateAsync();
        var defaults = await shop.Settings.GetAsync(shop.CompanyId);
        Assert.Equal(10m, defaults.VatRatePercent);
        Assert.False(defaults.AllowNegativeStock);

        await shop.Settings.SaveAsync(shop.CompanyId, defaults with { VatRatePercent = 12m, AllowNegativeStock = true, Address = "تهران، خیابان آزادی", EconomicCode = "۴۱۱۱۱۱۱۱۱۱۱۱" }, CommerceFixture.User);
        var saved = await shop.Settings.GetAsync(shop.CompanyId);
        Assert.Equal(12m, saved.VatRatePercent);
        Assert.True(saved.AllowNegativeStock);
        Assert.Equal("411111111111", saved.EconomicCode);
        Assert.Equal("تهران، خیابان آزادی", saved.Address);

        // saving again changes the same rows
        await shop.Settings.SaveAsync(shop.CompanyId, saved with { VatRatePercent = 9.5m, Address = null }, CommerceFixture.User);
        var again = await shop.Settings.GetAsync(shop.CompanyId);
        Assert.Equal(9.5m, again.VatRatePercent);
        Assert.Null(again.Address);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(101)]
    public async Task Settings_RejectAnImpossibleVatRate(int rate)
    {
        var shop = await CommerceFixture.CreateAsync();
        var exception = await Assert.ThrowsAsync<DomainException>(() =>
            shop.Settings.SaveAsync(shop.CompanyId, BusinessSettings.Default with { VatRatePercent = rate }, CommerceFixture.User));
        Assert.Equal(ErrorCodes.SettingsVatInvalid, exception.Code);
    }

    [Fact]
    public async Task Setup_CreatesTheMiscPartyAndMainWarehouse_AndIsIdempotent()
    {
        var shop = await CommerceFixture.CreateAsync();
        await shop.Setup.EnsureAsync(shop.CompanyId, CommerceFixture.User);
        await shop.Setup.EnsureAsync(shop.CompanyId, CommerceFixture.User);

        Assert.Single(await shop.Warehouses.ListAsync(shop.CompanyId));
        Assert.Single(await shop.Parties.ListAsync(shop.CompanyId, shop.FiscalYearId));
        Assert.True((await shop.Warehouses.ListAsync(shop.CompanyId)).Single().IsDefault);
    }

    [Fact]
    public async Task Setup_AddsTheNewStandardAccounts_ToACompanyThatLacksThem()
    {
        var shop = await CommerceFixture.CreateAsync();
        foreach (var account in shop.Ledger.Data.Accounts.Values.Where(a => ChartTemplates_CommerceCodes.Contains(a.Code)).ToList())
        {
            shop.Ledger.Data.Accounts.Remove(account.Id);
        }

        Assert.False(shop.Ledger.Data.Accounts.Values.Any(a => a.Code == "7210"));
        await shop.Setup.EnsureAsync(shop.CompanyId, CommerceFixture.User);

        foreach (var code in ChartTemplates_CommerceCodes)
        {
            Assert.Single(shop.Ledger.Data.Accounts.Values, a => a.Code == code);
        }

        // and a second run adds nothing
        var count = shop.Ledger.Data.Accounts.Count;
        await shop.Setup.EnsureAsync(shop.CompanyId, CommerceFixture.User);
        Assert.Equal(count, shop.Ledger.Data.Accounts.Count);
    }

    private static readonly string[] ChartTemplates_CommerceCodes = { "1204", "6203", "7209", "7210" };

    [Fact]
    public async Task StandardAccounts_ExplainWhichAccountIsMissing()
    {
        var shop = await CommerceFixture.CreateAsync();
        var account = shop.Ledger.Data.Accounts.Values.Single(a => a.Code == StandardAccounts.Cogs);
        shop.Ledger.Data.Accounts.Remove(account.Id);

        var exception = await Assert.ThrowsAsync<DomainException>(() =>
            shop.Standards.ResolveAsync(shop.CompanyId, new[] { StandardAccounts.Inventory, StandardAccounts.Cogs }));
        Assert.Equal(ErrorCodes.StandardAccountMissing, exception.Code);
        Assert.Contains("بهای تمام", exception.Args["account"]!.ToString()!);
    }
}

public class CatalogTests
{
    [Fact]
    public async Task Warehouses_AutoCodes_Duplicates_AndTheDefaultIsProtected()
    {
        var shop = await CommerceFixture.CreateAsync();
        var second = await shop.Warehouses.CreateAsync(shop.CompanyId, new WarehouseInput(null, "انبار فروشگاه"), CommerceFixture.User);
        Assert.Equal("2", (await shop.Warehouses.GetAsync(second)).Code);

        var duplicate = await Assert.ThrowsAsync<DomainException>(() =>
            shop.Warehouses.CreateAsync(shop.CompanyId, new WarehouseInput("۲", "تکراری"), CommerceFixture.User));
        Assert.Equal(ErrorCodes.WarehouseCodeDuplicate, duplicate.Code);

        var protectedDefault = await Assert.ThrowsAsync<DomainException>(() =>
            shop.Warehouses.SetActiveAsync(shop.MainWarehouseId, false, CommerceFixture.User));
        Assert.Equal(ErrorCodes.WarehouseDefaultProtected, protectedDefault.Code);

        await shop.Warehouses.SetDefaultAsync(second, CommerceFixture.User);
        var list = await shop.Warehouses.ListAsync(shop.CompanyId);
        Assert.Equal(second, Assert.Single(list, w => w.IsDefault).Id);
        await shop.Warehouses.SetActiveAsync(shop.MainWarehouseId, false, CommerceFixture.User);
        Assert.Single(await shop.Warehouses.ListAsync(shop.CompanyId));
        Assert.Equal(2, (await shop.Warehouses.ListAsync(shop.CompanyId, includeInactive: true)).Count);
    }

    [Fact]
    public async Task Products_GetAutomaticCodes_AndNormalizedOnes()
    {
        var shop = await CommerceFixture.CreateAsync();
        var first = await shop.NewGoodAsync("برنج ایرانی", 100m, 130m);
        var second = await shop.NewGoodAsync("روغن", 50m, 70m);
        Assert.Equal("1001", (await shop.Products.GetAsync(first)).Code);
        Assert.Equal("1002", (await shop.Products.GetAsync(second)).Code);

        var custom = await shop.Products.CreateAsync(shop.CompanyId, new ProductInput("ab-12", "کالای ویژه", "عدد"), CommerceFixture.User);
        Assert.Equal("AB-12", (await shop.Products.GetAsync(custom)).Code);

        var duplicate = await Assert.ThrowsAsync<DomainException>(() =>
            shop.Products.CreateAsync(shop.CompanyId, new ProductInput("AB-12", "تکراری", "عدد"), CommerceFixture.User));
        Assert.Equal(ErrorCodes.ProductCodeDuplicate, duplicate.Code);

        var badCode = await Assert.ThrowsAsync<DomainException>(() =>
            shop.Products.CreateAsync(shop.CompanyId, new ProductInput("a b", "کد بد", "عدد"), CommerceFixture.User));
        Assert.Equal(ErrorCodes.ProductCodeInvalid, badCode.Code);
    }

    [Fact]
    public async Task Products_ValidateTheirFields()
    {
        var shop = await CommerceFixture.CreateAsync();
        async Task<string> CodeOf(ProductInput input) =>
            (await Assert.ThrowsAsync<DomainException>(() => shop.Products.CreateAsync(shop.CompanyId, input, CommerceFixture.User))).Code;

        Assert.Equal(ErrorCodes.ProductNameRequired, await CodeOf(new ProductInput(null, " ", "عدد")));
        Assert.Equal(ErrorCodes.ProductUnitRequired, await CodeOf(new ProductInput(null, "الف", "")));
        Assert.Equal(ErrorCodes.ProductPriceInvalid, await CodeOf(new ProductInput(null, "ب", "عدد", SalePrice: -1m)));
        Assert.Equal(ErrorCodes.ProductVatInvalid, await CodeOf(new ProductInput(null, "ج", "عدد", VatRatePercent: 101m)));
        Assert.Equal(ErrorCodes.StockQuantityInvalid, await CodeOf(new ProductInput(null, "د", "عدد", MinStock: 1.2345m)));
    }

    [Fact]
    public async Task Services_DoNotKeepStock()
    {
        var shop = await CommerceFixture.CreateAsync();
        var service = await shop.NewServiceAsync("نصب و راه‌اندازی", 500_000m);
        var product = await shop.Products.GetAsync(service);
        Assert.False(product.TracksStock);
        Assert.Equal(0m, product.MinStock);

        var exception = await Assert.ThrowsAsync<DomainException>(() => shop.ReceiveAsync(service, 1m, 100m));
        Assert.Equal(ErrorCodes.StockServiceItem, exception.Code);
    }

    [Fact]
    public async Task ProductList_ShowsStock_AndFlagsItemsAtOrBelowTheirMinimum()
    {
        var shop = await CommerceFixture.CreateAsync();
        var rice = await shop.NewGoodAsync("برنج", 100m, 130m, minStock: 5m);
        var oil = await shop.NewGoodAsync("روغن", 50m, 70m, minStock: 5m);
        await shop.ReceiveAsync(rice, 4m, 100m);
        await shop.ReceiveAsync(oil, 20m, 50m);

        var list = await shop.Products.ListAsync(shop.CompanyId);
        Assert.True(list.Single(p => p.Id == rice).BelowMinimum);
        Assert.False(list.Single(p => p.Id == oil).BelowMinimum);
        Assert.Equal(20m, list.Single(p => p.Id == oil).StockQuantity);
        Assert.Equal(1_000m, list.Single(p => p.Id == oil).StockValue);

        var found = await shop.Products.ListAsync(shop.CompanyId, "برنج");
        Assert.Equal(rice, Assert.Single(found).Id);
    }
}

public class StockTests
{
    [Fact]
    public async Task Receipts_Then_Issues_UseTheMovingAverageCost()
    {
        var shop = await CommerceFixture.CreateAsync();
        var item = await shop.NewGoodAsync("کالا", 100m, 200m);
        await shop.ReceiveAsync(item, 10m, 100m);
        await shop.ReceiveAsync(item, 10m, 200m);
        Assert.Equal(20m, shop.Quantity(item));
        Assert.Equal(3_000m, shop.StockValue(item));

        var issue = await shop.Stock.InOutAsync(new StockInOutCommand(
            shop.CompanyId, shop.Day(1, 10), false, new[] { new StockLineInput(item, shop.MainWarehouseId, 5m) }, "برداشت", null, null, CommerceFixture.User));
        Assert.Equal(750m, issue.TotalValue);
        Assert.Equal(15m, shop.Quantity(item));
        Assert.Equal(2_250m, shop.StockValue(item));
    }

    [Fact]
    public async Task IssuingTheLastUnits_TakesTheWholeRemainingValue_SoNoRialIsLostToRounding()
    {
        var shop = await CommerceFixture.CreateAsync();
        var item = await shop.NewGoodAsync("سه‌تایی");
        await shop.Stock.InOutAsync(new StockInOutCommand(
            shop.CompanyId, shop.Day(1, 5), true, new[] { new StockLineInput(item, shop.MainWarehouseId, 3m, 33.34m) }, null, null, null, CommerceFixture.User));
        var received = shop.StockValue(item);

        decimal issued = 0;
        for (var index = 0; index < 3; index++)
        {
            var result = await shop.Stock.InOutAsync(new StockInOutCommand(
                shop.CompanyId, shop.Day(1, 6 + index), false, new[] { new StockLineInput(item, shop.MainWarehouseId, 1m) }, null, null, null, CommerceFixture.User));
            issued += result.TotalValue;
            Assert.Equal(0m, result.TotalValue % 1m);
        }

        Assert.Equal(received, issued);
        Assert.Equal(0m, shop.Quantity(item));
        Assert.Equal(0m, shop.StockValue(item));
    }

    [Fact]
    public async Task FractionalQuantities_Work()
    {
        var shop = await CommerceFixture.CreateAsync();
        var item = await shop.NewGoodAsync("برنج", unit: "کیلوگرم");
        await shop.ReceiveAsync(item, 2.5m, 1_000m);
        Assert.Equal(2_500m, shop.StockValue(item));
        await shop.Stock.WasteAsync(new WasteCommand(shop.CompanyId, shop.Day(1, 9), new[] { new StockLineInput(item, shop.MainWarehouseId, 0.5m) }, null, CommerceFixture.User));
        Assert.Equal(2m, shop.Quantity(item));

        var tooPrecise = await Assert.ThrowsAsync<DomainException>(() => shop.ReceiveAsync(item, 1.0005m, 10m));
        Assert.Equal(ErrorCodes.StockQuantityInvalid, tooPrecise.Code);
        var zero = await Assert.ThrowsAsync<DomainException>(() => shop.ReceiveAsync(item, 0m, 10m));
        Assert.Equal(ErrorCodes.StockQuantityInvalid, zero.Code);
    }

    [Fact]
    public async Task Issue_WithoutEnoughStock_Fails_UnlessNegativeStockIsAllowed()
    {
        var shop = await CommerceFixture.CreateAsync();
        var item = await shop.NewGoodAsync("کالا", 100m);
        await shop.ReceiveAsync(item, 2m, 100m);

        StockInOutCommand Take(decimal qty) => new(
            shop.CompanyId, shop.Day(1, 10), false, new[] { new StockLineInput(item, shop.MainWarehouseId, qty) }, null, null, null, CommerceFixture.User);

        var exception = await Assert.ThrowsAsync<DomainException>(() => shop.Stock.InOutAsync(Take(3m)));
        Assert.Equal(ErrorCodes.StockInsufficient, exception.Code);
        Assert.Equal(2m, shop.Quantity(item));

        await shop.Settings.SaveAsync(shop.CompanyId, BusinessSettings.Default with { AllowNegativeStock = true }, CommerceFixture.User);
        var result = await shop.Stock.InOutAsync(Take(3m));
        Assert.Equal(-1m, shop.Quantity(item));
        // 2 units from stock at 100 plus 1 unit beyond stock at the purchase price (100)
        Assert.Equal(300m, result.TotalValue);
    }

    [Fact]
    public async Task AFailingDocument_LeavesNothingBehind()
    {
        var shop = await CommerceFixture.CreateAsync();
        var a = await shop.NewGoodAsync("الف", 10m);
        var b = await shop.NewGoodAsync("ب", 10m);
        await shop.ReceiveAsync(a, 10m, 10m);
        await shop.ReceiveAsync(b, 1m, 10m);
        var movements = shop.Ledger.Data.Movements.Count;
        var numbers = shop.Ledger.Data.Sequences.ToDictionary(p => p.Key, p => p.Value);

        await Assert.ThrowsAsync<DomainException>(() => shop.Stock.InOutAsync(new StockInOutCommand(
            shop.CompanyId, shop.Day(1, 10), false,
            new[] { new StockLineInput(a, shop.MainWarehouseId, 4m), new StockLineInput(b, shop.MainWarehouseId, 2m) },
            null, null, null, CommerceFixture.User)));

        Assert.Equal(movements, shop.Ledger.Data.Movements.Count);
        Assert.Equal(10m, shop.Quantity(a));
        Assert.Equal(numbers, shop.Ledger.Data.Sequences.ToDictionary(p => p.Key, p => p.Value));
    }

    [Fact]
    public async Task OpeningStock_FillsTheCard_WithoutAnAccountingDocument()
    {
        var shop = await CommerceFixture.CreateAsync();
        var item = await shop.NewGoodAsync("کالا");
        var journals = shop.Ledger.Data.Journals.Count;
        var result = await shop.Stock.OpeningAsync(new OpeningStockCommand(
            shop.CompanyId, shop.Day(1, 1), new[] { new StockLineInput(item, shop.MainWarehouseId, 8m, 250m) }, CommerceFixture.User));

        Assert.Null(result.JournalEntryId);
        Assert.Equal(journals, shop.Ledger.Data.Journals.Count);
        Assert.Equal(8m, shop.Quantity(item));
        Assert.Equal(2_000m, shop.StockValue(item));
        Assert.Equal(StockMovementKind.Opening, Assert.Single(shop.Ledger.Data.Movements).Kind);
    }

    [Fact]
    public async Task ManualReceiptWithACounterAccount_PostsTheJournal_WithoutOneItDoesNot()
    {
        var shop = await CommerceFixture.CreateAsync();
        var item = await shop.NewGoodAsync("کالا");
        var capital = (await shop.Standards.ResolveAsync(shop.CompanyId, new[] { "5101" })).Values.Single();

        var without = await shop.ReceiveAsync(item, 2m, 100m);
        Assert.Null(without.JournalEntryId);
        Assert.Equal(0m, await shop.NetAsync(StandardAccounts.Inventory));

        var with = await shop.Stock.InOutAsync(new StockInOutCommand(
            shop.CompanyId, shop.Day(1, 6), true, new[] { new StockLineInput(item, shop.MainWarehouseId, 3m, 100m) }, "سهم‌الشرکه غیرنقدی", capital.Id, null, CommerceFixture.User));
        Assert.NotNull(with.JournalEntryId);
        Assert.Equal(300m, await shop.NetAsync(StandardAccounts.Inventory));
        Assert.Equal(-300m, await shop.NetAsync("5101"));
    }

    [Fact]
    public async Task Transfer_MovesQuantityAndValueBetweenWarehouses()
    {
        var shop = await CommerceFixture.CreateAsync();
        var item = await shop.NewGoodAsync("کالا");
        var shopWarehouse = await shop.NewWarehouseAsync("فروشگاه");
        await shop.ReceiveAsync(item, 10m, 100m);

        var result = await shop.Stock.TransferAsync(new TransferCommand(
            shop.CompanyId, shop.Day(1, 8), shop.MainWarehouseId, shopWarehouse, new[] { new StockLineInput(item, shop.MainWarehouseId, 4m) }, null, CommerceFixture.User));

        Assert.Equal(400m, result.TotalValue);
        Assert.Equal(6m, shop.Quantity(item, shop.MainWarehouseId));
        Assert.Equal(4m, shop.Quantity(item, shopWarehouse));
        Assert.Equal(1_000m, shop.StockValue(item));
        Assert.Null(result.JournalEntryId);

        var same = await Assert.ThrowsAsync<DomainException>(() => shop.Stock.TransferAsync(new TransferCommand(
            shop.CompanyId, shop.Day(1, 8), shopWarehouse, shopWarehouse, new[] { new StockLineInput(item, shopWarehouse, 1m) }, null, CommerceFixture.User)));
        Assert.Equal(ErrorCodes.StockTransferSameWarehouse, same.Code);

        var tooMuch = await Assert.ThrowsAsync<DomainException>(() => shop.Stock.TransferAsync(new TransferCommand(
            shop.CompanyId, shop.Day(1, 9), shopWarehouse, shop.MainWarehouseId, new[] { new StockLineInput(item, shopWarehouse, 5m) }, null, CommerceFixture.User)));
        Assert.Equal(ErrorCodes.StockInsufficient, tooMuch.Code);
    }

    [Fact]
    public async Task Waste_ChargesTheCostToTheWasteAccount()
    {
        var shop = await CommerceFixture.CreateAsync();
        var item = await shop.NewGoodAsync("کالا");
        await shop.Stock.InOutAsync(new StockInOutCommand(
            shop.CompanyId, shop.Day(1, 5), true, new[] { new StockLineInput(item, shop.MainWarehouseId, 10m, 100m) }, null,
            (await shop.Standards.ResolveAsync(shop.CompanyId, new[] { "5101" })).Values.Single().Id, null, CommerceFixture.User));

        var result = await shop.Stock.WasteAsync(new WasteCommand(shop.CompanyId, shop.Day(1, 9), new[] { new StockLineInput(item, shop.MainWarehouseId, 2m) }, "کپک زده", CommerceFixture.User));
        Assert.Equal(200m, result.TotalValue);
        Assert.NotNull(result.JournalEntryId);
        Assert.Equal(200m, await shop.NetAsync(StandardAccounts.StockWaste));
        Assert.Equal(800m, await shop.NetAsync(StandardAccounts.Inventory));
        Assert.Equal(8m, shop.Quantity(item));
    }

    [Fact]
    public async Task Count_BooksSurplusAsIncome_AndShortageAsExpense()
    {
        var shop = await CommerceFixture.CreateAsync();
        var shortItem = await shop.NewGoodAsync("کم", 100m);
        var extraItem = await shop.NewGoodAsync("زیاد", 50m);
        var sameItem = await shop.NewGoodAsync("برابر", 10m);
        foreach (var (id, cost) in new[] { (shortItem, 100m), (extraItem, 50m), (sameItem, 10m) })
        {
            await shop.ReceiveAsync(id, 10m, cost);
        }

        var result = await shop.Stock.CountAsync(new CountCommand(
            shop.CompanyId, shop.Day(12, 28),
            new[]
            {
                new CountLineInput(shortItem, shop.MainWarehouseId, 8m),
                new CountLineInput(extraItem, shop.MainWarehouseId, 12m),
                new CountLineInput(sameItem, shop.MainWarehouseId, 10m)
            },
            null, CommerceFixture.User));

        Assert.Equal(8m, shop.Quantity(shortItem));
        Assert.Equal(12m, shop.Quantity(extraItem));
        Assert.Equal(10m, shop.Quantity(sameItem));
        Assert.Equal(200m, await shop.NetAsync(StandardAccounts.StockShortage));
        Assert.Equal(-100m, await shop.NetAsync(StandardAccounts.StockSurplus));
        Assert.Equal(-100m, await shop.NetAsync(StandardAccounts.Inventory));
        Assert.Equal(300m, result.TotalValue);

        var nothing = await Assert.ThrowsAsync<DomainException>(() => shop.Stock.CountAsync(new CountCommand(
            shop.CompanyId, shop.Day(12, 29), new[] { new CountLineInput(sameItem, shop.MainWarehouseId, 10m) }, null, CommerceFixture.User)));
        Assert.Equal(ErrorCodes.StockNoDifference, nothing.Code);

        var negative = await Assert.ThrowsAsync<DomainException>(() => shop.Stock.CountAsync(new CountCommand(
            shop.CompanyId, shop.Day(12, 29), new[] { new CountLineInput(sameItem, shop.MainWarehouseId, -1m) }, null, CommerceFixture.User)));
        Assert.Equal(ErrorCodes.StockCountInvalid, negative.Code);
    }

    [Fact]
    public async Task Assembly_TurnsComponentsIntoAFinishedProduct_AtTheirCost()
    {
        var shop = await CommerceFixture.CreateAsync();
        var wood = await shop.NewGoodAsync("چوب");
        var screws = await shop.NewGoodAsync("پیچ");
        var table = await shop.NewGoodAsync("میز");
        await shop.ReceiveAsync(wood, 10m, 1_000m);
        await shop.ReceiveAsync(screws, 100m, 10m);

        var result = await shop.Stock.AssembleAsync(new AssemblyCommand(
            shop.CompanyId, shop.Day(2, 1), table, shop.MainWarehouseId, 2m,
            new[] { new StockLineInput(wood, shop.MainWarehouseId, 4m), new StockLineInput(screws, shop.MainWarehouseId, 20m) },
            null, CommerceFixture.User));

        Assert.Equal(4_200m, result.TotalValue);
        Assert.Equal(6m, shop.Quantity(wood));
        Assert.Equal(80m, shop.Quantity(screws));
        Assert.Equal(2m, shop.Quantity(table));
        Assert.Equal(4_200m, shop.StockValue(table));
    }

    [Fact]
    public async Task ReverseDocument_RestoresTheStockAndTheJournal_OnlyOnce()
    {
        var shop = await CommerceFixture.CreateAsync();
        var item = await shop.NewGoodAsync("کالا");
        await shop.Stock.InOutAsync(new StockInOutCommand(
            shop.CompanyId, shop.Day(1, 5), true, new[] { new StockLineInput(item, shop.MainWarehouseId, 10m, 100m) }, null,
            (await shop.Standards.ResolveAsync(shop.CompanyId, new[] { "5101" })).Values.Single().Id, null, CommerceFixture.User));
        var waste = await shop.Stock.WasteAsync(new WasteCommand(shop.CompanyId, shop.Day(1, 9), new[] { new StockLineInput(item, shop.MainWarehouseId, 3m) }, null, CommerceFixture.User));
        Assert.Equal(7m, shop.Quantity(item));

        var reversal = await shop.Stock.ReverseDocumentAsync(waste.GroupId, shop.Day(1, 10), CommerceFixture.User);
        Assert.Equal(10m, shop.Quantity(item));
        Assert.Equal(1_000m, shop.StockValue(item));
        Assert.NotNull(reversal.JournalEntryId);
        Assert.Equal(0m, await shop.NetAsync(StandardAccounts.StockWaste));
        Assert.Equal(1_000m, await shop.NetAsync(StandardAccounts.Inventory));

        var again = await Assert.ThrowsAsync<DomainException>(() => shop.Stock.ReverseDocumentAsync(waste.GroupId, shop.Day(1, 11), CommerceFixture.User));
        Assert.Equal(ErrorCodes.StockAlreadyReversed, again.Code);
        var missing = await Assert.ThrowsAsync<DomainException>(() => shop.Stock.ReverseDocumentAsync(Guid.NewGuid(), shop.Day(1, 11), CommerceFixture.User));
        Assert.Equal(ErrorCodes.StockDocumentNotFound, missing.Code);
    }

    [Fact]
    public async Task ReversingAReceipt_IsRefusedWhenTheGoodsAreAlreadyGone()
    {
        var shop = await CommerceFixture.CreateAsync();
        var item = await shop.NewGoodAsync("کالا");
        var receipt = await shop.ReceiveAsync(item, 5m, 100m);
        await shop.Stock.WasteAsync(new WasteCommand(shop.CompanyId, shop.Day(1, 9), new[] { new StockLineInput(item, shop.MainWarehouseId, 4m) }, null, CommerceFixture.User));

        var exception = await Assert.ThrowsAsync<DomainException>(() => shop.Stock.ReverseDocumentAsync(receipt.GroupId, shop.Day(1, 10), CommerceFixture.User));
        Assert.Equal(ErrorCodes.StockInsufficient, exception.Code);
        Assert.Equal(1m, shop.Quantity(item));
    }

    [Fact]
    public async Task Kardex_ListsMovementsWithRunningBalances_AndAnOpeningBalance()
    {
        var shop = await CommerceFixture.CreateAsync();
        var item = await shop.NewGoodAsync("کالا");
        await shop.ReceiveAsync(item, 10m, 100m, date: shop.Day(1, 5));
        await shop.Stock.WasteAsync(new WasteCommand(shop.CompanyId, shop.Day(2, 5), new[] { new StockLineInput(item, shop.MainWarehouseId, 4m) }, "ضایعات", CommerceFixture.User));
        await shop.ReceiveAsync(item, 6m, 200m, date: shop.Day(3, 5));

        var full = await shop.Stock.GetKardexAsync(shop.CompanyId, item, null, null, null);
        Assert.Equal(3, full.Rows.Count);
        Assert.Equal(new[] { 10m, 6m, 12m }, full.Rows.Select(r => r.BalanceQuantity).ToArray());
        Assert.Equal(new[] { 1_000m, 600m, 1_800m }, full.Rows.Select(r => r.BalanceValue).ToArray());
        Assert.Equal(12m, full.ClosingQuantity);

        var part = await shop.Stock.GetKardexAsync(shop.CompanyId, item, null, shop.Day(3, 1), null);
        Assert.Equal(6m, part.OpeningQuantity);
        Assert.Equal(600m, part.OpeningValue);
        Assert.Single(part.Rows);
        Assert.Equal(6m, part.Rows[0].InQuantity);
        Assert.Equal(1_200m, part.Rows[0].InValue);
        Assert.Equal(12m, part.ClosingQuantity);
    }

    [Fact]
    public async Task StockReport_And_Reconciliation_ShowTheDifferenceWithTheLedger()
    {
        var shop = await CommerceFixture.CreateAsync();
        var item = await shop.NewGoodAsync("کالا", minStock: 2m);
        var other = await shop.NewGoodAsync("دیگر");
        var capital = (await shop.Standards.ResolveAsync(shop.CompanyId, new[] { "5101" })).Values.Single();

        // 1,000 worth of stock with an accounting document, 500 without (e.g. opening stock the accountant has not booked yet)
        await shop.Stock.InOutAsync(new StockInOutCommand(
            shop.CompanyId, shop.Day(1, 5), true, new[] { new StockLineInput(item, shop.MainWarehouseId, 10m, 100m) }, null, capital.Id, null, CommerceFixture.User));
        await shop.Stock.OpeningAsync(new OpeningStockCommand(
            shop.CompanyId, shop.Day(1, 1), new[] { new StockLineInput(other, shop.MainWarehouseId, 5m, 100m) }, CommerceFixture.User));

        var report = await shop.Stock.GetStockReportAsync(shop.CompanyId, null, null, null, includeZero: false);
        Assert.Equal(2, report.Rows.Count);
        Assert.Equal(1_500m, report.TotalValue);
        Assert.Equal(100m, report.Rows.Single(r => r.ProductId == item).UnitCost);

        var reconciliation = await shop.Stock.GetReconciliationAsync(shop.CompanyId, shop.FiscalYearId);
        Assert.Equal(1_500m, reconciliation.StockValue);
        Assert.Equal(1_000m, reconciliation.LedgerValue);
        Assert.Equal(500m, reconciliation.Difference);

        // as of an earlier date only the opening stock existed
        var early = await shop.Stock.GetStockReportAsync(shop.CompanyId, null, shop.Day(1, 2), null, includeZero: false);
        Assert.Equal(500m, early.TotalValue);
        var filtered = await shop.Stock.GetStockReportAsync(shop.CompanyId, null, null, "دیگر", includeZero: false);
        Assert.Equal(other, Assert.Single(filtered.Rows).ProductId);
    }
}
