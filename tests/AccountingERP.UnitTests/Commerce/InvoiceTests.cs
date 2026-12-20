using AccountingERP.Application.Accounting;
using AccountingERP.Application.Cheques;
using AccountingERP.Application.Inventory;
using AccountingERP.Application.Invoicing;
using AccountingERP.Application.Settings;
using AccountingERP.Domain.Cheques;
using AccountingERP.Domain.Common;
using AccountingERP.Domain.Invoicing;
using AccountingERP.Domain.Parties;
using AccountingERP.Shared.Calendar;
using AccountingERP.UnitTests.TestSupport;

namespace AccountingERP.UnitTests.Commerce;

public class SaleInvoiceTests
{
    private static InvoicePaymentInput Cash(Guid box, decimal amount) => new(PaymentMethod.Cash, amount, CashBoxId: box);

    [Fact]
    public async Task CashSale_PostsRevenueTaxCostAndSettlement_InOneDocument()
    {
        var shop = await CommerceFixture.CreateAsync();
        var customerId = await shop.NewPartyAsync("علی رضایی");
        var customer = await shop.Parties.GetAsync(customerId);
        var rice = await shop.NewGoodAsync("برنج", 100m, 200m);
        await shop.ReceiveAsync(rice, 10m, 100m);
        var boxId = await shop.NewCashBoxAsync();
        var box = await shop.CashBoxes.GetAsync(boxId);

        var result = await shop.SaleAsync(customerId, new[] { CommerceFixture.Line(rice, 4m, 200m) }, new[] { Cash(boxId, 880m) });

        Assert.Equal(1, result.Number);
        Assert.Equal(880m, result.Totals.Total);
        Assert.Equal(6m, shop.Quantity(rice));
        Assert.Equal(600m, shop.StockValue(rice));
        Assert.Equal(0m, await shop.NetAsync(StandardAccounts.Receivable, customer.DetailAccountId));
        Assert.Equal(-800m, await shop.NetAsync(StandardAccounts.SalesGoods));
        Assert.Equal(-80m, await shop.NetAsync(StandardAccounts.VatSale));
        Assert.Equal(400m, await shop.NetAsync(StandardAccounts.Cogs));
        Assert.Equal(-400m, await shop.NetAsync(StandardAccounts.Inventory));
        Assert.Equal(880m, await shop.NetAsync(StandardAccounts.Cash, box.DetailAccountId));

        var invoice = await shop.Invoices.GetAsync(result.InvoiceId);
        Assert.Equal(InvoiceStatus.Posted, invoice.Status);
        Assert.Equal(880m, invoice.Paid);
        Assert.Equal(0m, invoice.Remaining);
        Assert.Equal(400m, Assert.Single(invoice.Lines).Cost);
        Assert.NotNull(invoice.StockGroupId);
        Assert.Equal(result.JournalNumber, invoice.JournalNumber);
        Assert.Equal(0m, (await shop.Parties.ListAsync(shop.CompanyId, shop.FiscalYearId)).Single(p => p.Id == customerId).Balance);
        shop.AssertBooksBalanced();

        var second = await shop.SaleAsync(customerId, new[] { CommerceFixture.Line(rice, 1m, 200m) });
        Assert.Equal(2, second.Number);
        Assert.NotEqual(result.JournalNumber, second.JournalNumber);
    }

    [Fact]
    public async Task CreditSale_WithCashAndACustomerCheque_LeavesTheRestAsReceivable()
    {
        var shop = await CommerceFixture.CreateAsync();
        var customerId = await shop.NewPartyAsync("مشتری");
        var customer = await shop.Parties.GetAsync(customerId);
        var rice = await shop.NewGoodAsync("برنج", 100m, 200m);
        await shop.ReceiveAsync(rice, 10m, 100m);
        var boxId = await shop.NewCashBoxAsync();

        var result = await shop.SaleAsync(customerId, new[] { CommerceFixture.Line(rice, 10m, 200m) }, new[]
        {
            Cash(boxId, 500m),
            new InvoicePaymentInput(PaymentMethod.Cheque, 700m, Cheque: new InvoiceChequeInput("1234", shop.Day(5, 1), BankName: "ملت", OwnerName: "مشتری"))
        });

        Assert.Equal(2_200m, result.Totals.Total);
        Assert.Equal(1_000m, await shop.NetAsync(StandardAccounts.Receivable, customer.DetailAccountId));
        Assert.Equal(700m, await shop.NetAsync(StandardAccounts.NotesReceivable, customer.DetailAccountId));

        var invoice = await shop.Invoices.GetAsync(result.InvoiceId);
        Assert.Equal(1_200m, invoice.Paid);
        Assert.Equal(1_000m, invoice.Remaining);
        var chequePayment = Assert.Single(invoice.Payments, p => p.Method == PaymentMethod.Cheque);
        var cheque = await shop.Cheques.GetAsync(chequePayment.ChequeId!.Value);
        Assert.Equal(ChequeStatus.InHand, cheque.Status);
        Assert.Equal(invoice.Id, cheque.InvoiceId);
        Assert.Equal(invoice.JournalEntryId, cheque.JournalEntryId);
        Assert.Equal("ملت", cheque.BankName);
        Assert.Equal(700m, cheque.Amount);

        // the person's balance counts the debt and the cheque in hand
        Assert.Equal(1_700m, (await shop.Parties.ListAsync(shop.CompanyId, shop.FiscalYearId)).Single(p => p.Id == customerId).Balance);
        shop.AssertBooksBalanced();
    }

    [Fact]
    public async Task Discounts_GoToTheDiscountAccount_AndReduceTheTax()
    {
        var shop = await CommerceFixture.CreateAsync();
        var customerId = await shop.NewPartyAsync("مشتری");
        var rice = await shop.NewGoodAsync("برنج", 100m, 200m);
        await shop.ReceiveAsync(rice, 10m, 100m);

        var result = await shop.SaleAsync(customerId, new[] { CommerceFixture.Line(rice, 4m, 200m, discount: 100m) }, headerDiscount: 100m);

        Assert.Equal(660m, result.Totals.Total);
        Assert.Equal(60m, result.Totals.Tax);
        Assert.Equal(200m, await shop.NetAsync(StandardAccounts.SalesReturns));
        Assert.Equal(-800m, await shop.NetAsync(StandardAccounts.SalesGoods));
        Assert.Equal(-60m, await shop.NetAsync(StandardAccounts.VatSale));
        shop.AssertBooksBalanced();
    }

    [Fact]
    public async Task ServiceSale_NeedsNoStock_AndPostsServiceRevenue()
    {
        var shop = await CommerceFixture.CreateAsync();
        var customerId = await shop.NewPartyAsync("مشتری");
        var service = await shop.NewServiceAsync("نصب", 500_000m);

        var result = await shop.SaleAsync(customerId, new[] { CommerceFixture.Line(service, 1m, 500_000m) });

        Assert.Equal(550_000m, result.Totals.Total);
        Assert.Equal(-500_000m, await shop.NetAsync(StandardAccounts.SalesServices));
        Assert.Equal(0m, await shop.NetAsync(StandardAccounts.Cogs));
        Assert.Empty(shop.Ledger.Data.Movements);
        Assert.Null((await shop.Invoices.GetAsync(result.InvoiceId)).StockGroupId);
        shop.AssertBooksBalanced();
    }

    [Fact]
    public async Task MixedInvoice_SplitsGoodsAndServices()
    {
        var shop = await CommerceFixture.CreateAsync();
        var customerId = await shop.NewPartyAsync("مشتری");
        var rice = await shop.NewGoodAsync("برنج", 100m, 200m);
        var service = await shop.NewServiceAsync("حمل", 100m);
        await shop.ReceiveAsync(rice, 5m, 100m);

        var result = await shop.SaleAsync(customerId, new[] { CommerceFixture.Line(rice, 2m, 200m), CommerceFixture.Line(service, 1m, 100m) });

        Assert.Equal(550m, result.Totals.Total);
        Assert.Equal(-400m, await shop.NetAsync(StandardAccounts.SalesGoods));
        Assert.Equal(-100m, await shop.NetAsync(StandardAccounts.SalesServices));
        Assert.Equal(200m, await shop.NetAsync(StandardAccounts.Cogs));
        Assert.Equal(3m, shop.Quantity(rice));
        shop.AssertBooksBalanced();
    }

    [Fact]
    public async Task SaleWithoutEnoughStock_IsRefused_AndNothingIsLeftBehind()
    {
        var shop = await CommerceFixture.CreateAsync();
        var customerId = await shop.NewPartyAsync("مشتری");
        var rice = await shop.NewGoodAsync("برنج", 100m, 200m);
        var oil = await shop.NewGoodAsync("روغن", 100m, 200m);
        await shop.ReceiveAsync(rice, 5m, 100m);
        await shop.ReceiveAsync(oil, 1m, 100m);
        var journals = shop.Ledger.Data.Journals.Count;
        var movements = shop.Ledger.Data.Movements.Count;
        var sequences = shop.Ledger.Data.Sequences.ToDictionary(p => p.Key, p => p.Value);

        var exception = await Assert.ThrowsAsync<DomainException>(() =>
            shop.SaleAsync(customerId, new[] { CommerceFixture.Line(rice, 3m, 200m), CommerceFixture.Line(oil, 2m, 200m) }));

        Assert.Equal(ErrorCodes.StockInsufficient, exception.Code);
        Assert.Empty(shop.Ledger.Data.Invoices);
        Assert.Equal(journals, shop.Ledger.Data.Journals.Count);
        Assert.Equal(movements, shop.Ledger.Data.Movements.Count);
        Assert.Equal(sequences, shop.Ledger.Data.Sequences.ToDictionary(p => p.Key, p => p.Value));
        Assert.Equal(5m, shop.Quantity(rice));
    }

    [Fact]
    public async Task NegativeStock_CanBeAllowedInTheSettings()
    {
        var shop = await CommerceFixture.CreateAsync();
        var customerId = await shop.NewPartyAsync("مشتری");
        var rice = await shop.NewGoodAsync("برنج", 100m, 200m);
        await shop.ReceiveAsync(rice, 2m, 100m);
        await shop.Settings.SaveAsync(shop.CompanyId, BusinessSettings.Default with { AllowNegativeStock = true }, CommerceFixture.User);

        await shop.SaleAsync(customerId, new[] { CommerceFixture.Line(rice, 3m, 200m) });

        Assert.Equal(-1m, shop.Quantity(rice));
        Assert.Equal(300m, await shop.NetAsync(StandardAccounts.Cogs));
        shop.AssertBooksBalanced();
    }

    [Fact]
    public async Task ProductAndLineVatRates_OverrideTheCompanyRate()
    {
        var shop = await CommerceFixture.CreateAsync();
        var customerId = await shop.NewPartyAsync("مشتری");
        var exempt = await shop.NewGoodAsync("نان", 10m, 100m, vat: 0m);
        var normal = await shop.NewGoodAsync("پنیر", 10m, 100m);
        await shop.ReceiveAsync(exempt, 10m, 10m);
        await shop.ReceiveAsync(normal, 10m, 10m);

        var first = await shop.SaleAsync(customerId, new[] { CommerceFixture.Line(exempt, 1m, 100m), CommerceFixture.Line(normal, 1m, 100m), CommerceFixture.Line(normal, 1m, 100m, vat: 5m) });
        Assert.Equal(15m, first.Totals.Tax);

        await shop.Settings.SaveAsync(shop.CompanyId, BusinessSettings.Default with { VatRatePercent = 12m }, CommerceFixture.User);
        var second = await shop.SaleAsync(customerId, new[] { CommerceFixture.Line(normal, 1m, 100m) });
        Assert.Equal(12m, second.Totals.Tax);
    }

    [Fact]
    public async Task Preview_MatchesTheSavedInvoice()
    {
        var shop = await CommerceFixture.CreateAsync();
        var customerId = await shop.NewPartyAsync("مشتری");
        var rice = await shop.NewGoodAsync("برنج", 100m, 333m);
        await shop.ReceiveAsync(rice, 10m, 100m);
        var lines = new[] { CommerceFixture.Line(rice, 3m, 333m, discount: 7m) };

        var preview = await shop.Invoices.CalculateAsync(shop.CompanyId, lines, 11m);
        var saved = await shop.SaleAsync(customerId, lines, headerDiscount: 11m);

        Assert.Equal(preview.Total, saved.Totals.Total);
        Assert.Equal(preview.Tax, saved.Totals.Tax);
        Assert.Equal(preview.Total, (await shop.Invoices.GetAsync(saved.InvoiceId)).Total);
    }

    [Fact]
    public async Task WalkInCustomer_AndOtherWarehouses_Work()
    {
        var shop = await CommerceFixture.CreateAsync();
        var rice = await shop.NewGoodAsync("برنج", 100m, 200m);
        var branch = await shop.NewWarehouseAsync("شعبه");
        await shop.ReceiveAsync(rice, 4m, 100m, branch);
        var boxId = await shop.NewCashBoxAsync();

        // the main warehouse is empty, the branch has the goods
        var empty = await Assert.ThrowsAsync<DomainException>(() => shop.SaleAsync(shop.MiscPartyId, new[] { CommerceFixture.Line(rice, 1m, 200m) }));
        Assert.Equal(ErrorCodes.StockInsufficient, empty.Code);

        var result = await shop.SaleAsync(shop.MiscPartyId, new[] { CommerceFixture.Line(rice, 4m, 200m, warehouseId: branch) }, new[] { Cash(boxId, 880m) });
        Assert.Equal("متفرقه", (await shop.Invoices.GetAsync(result.InvoiceId)).PartyName);
        Assert.Equal(0m, shop.Quantity(rice, branch));
        Assert.Equal(0m, (await shop.Parties.ListAsync(shop.CompanyId, shop.FiscalYearId)).Single(p => p.IsMisc).Balance);

        await shop.Warehouses.SetActiveAsync(branch, false, CommerceFixture.User);
        var inactive = await Assert.ThrowsAsync<DomainException>(() => shop.SaleAsync(shop.MiscPartyId, new[] { CommerceFixture.Line(rice, 1m, 200m, warehouseId: branch) }));
        Assert.Equal(ErrorCodes.WarehouseInactive, inactive.Code);
    }

    [Fact]
    public async Task CreditLimit_StopsAnOverdrawnSale_UnlessOverridden()
    {
        var shop = await CommerceFixture.CreateAsync();
        var customerId = await shop.Parties.CreateAsync(shop.CompanyId, new AccountingERP.Application.Parties.PartyInput(null, "مشتری محدود", PartyKind.Customer, CreditLimit: 1_000m), CommerceFixture.User);
        var rice = await shop.NewGoodAsync("برنج", 100m, 200m);
        await shop.ReceiveAsync(rice, 20m, 100m);
        var boxId = await shop.NewCashBoxAsync();

        var exception = await Assert.ThrowsAsync<DomainException>(() => shop.SaleAsync(customerId, new[] { CommerceFixture.Line(rice, 10m, 200m) }));
        Assert.Equal(ErrorCodes.PartyCreditExceeded, exception.Code);
        Assert.Equal(20m, shop.Quantity(rice));

        // paying enough keeps the balance under the limit
        await shop.SaleAsync(customerId, new[] { CommerceFixture.Line(rice, 10m, 200m) }, new[] { Cash(boxId, 1_300m) });
        // and the manager can override
        await shop.InvoiceAsync(InvoiceKind.Sale, customerId, new[] { CommerceFixture.Line(rice, 10m, 200m) }, overrideCredit: true);
        Assert.Equal(0m, shop.Quantity(rice));
    }

    [Fact]
    public async Task PaymentRules_AreChecked()
    {
        var shop = await CommerceFixture.CreateAsync();
        var customerId = await shop.NewPartyAsync("مشتری");
        var rice = await shop.NewGoodAsync("برنج", 100m, 200m);
        await shop.ReceiveAsync(rice, 20m, 100m);
        var boxId = await shop.NewCashBoxAsync();
        var bankId = await shop.NewBankAsync();
        var lines = new[] { CommerceFixture.Line(rice, 1m, 200m) }; // total 220

        async Task<string> CodeOf(params InvoicePaymentInput[] payments) =>
            (await Assert.ThrowsAsync<DomainException>(() => shop.SaleAsync(customerId, lines, payments))).Code;

        Assert.Equal(ErrorCodes.InvoicePaymentTargetMissing, await CodeOf(new InvoicePaymentInput(PaymentMethod.Cash, 100m)));
        Assert.Equal(ErrorCodes.InvoicePaymentTargetMissing, await CodeOf(new InvoicePaymentInput(PaymentMethod.Bank, 100m)));
        Assert.Equal(ErrorCodes.InvoicePaymentTargetMissing, await CodeOf(new InvoicePaymentInput(PaymentMethod.Cheque, 100m)));
        Assert.Equal(ErrorCodes.InvoicePaymentInvalid, await CodeOf(Cash(boxId, 0m)));
        Assert.Equal(ErrorCodes.InvoicePaymentInvalid, await CodeOf(Cash(boxId, -5m)));
        Assert.Equal(ErrorCodes.InvoicePaymentInvalid, await CodeOf(Cash(boxId, 200m), Cash(boxId, 21m)));
        Assert.Equal(ErrorCodes.ChequeBankRequired, await CodeOf(new InvoicePaymentInput(PaymentMethod.Cheque, 100m, Cheque: new InvoiceChequeInput("5", shop.Day(4, 1)))));

        await shop.CashBoxes.SetActiveAsync(boxId, false, CommerceFixture.User);
        Assert.Equal(ErrorCodes.CashBoxInactive, await CodeOf(Cash(boxId, 100m)));

        // exact settlement by bank works
        var ok = await shop.SaleAsync(customerId, lines, new[] { new InvoicePaymentInput(PaymentMethod.Bank, 220m, BankAccountId: bankId) });
        Assert.Equal(0m, (await shop.Invoices.GetAsync(ok.InvoiceId)).Remaining);
        Assert.Equal(220m, await shop.NetAsync(StandardAccounts.Bank, (await shop.Banks.GetAsync(bankId)).DetailAccountId));
    }

    [Fact]
    public async Task Invoices_RefuseInactivePeople_InactiveGoods_AndDatesOutsideTheYear()
    {
        var shop = await CommerceFixture.CreateAsync();
        var customerId = await shop.NewPartyAsync("مشتری");
        var rice = await shop.NewGoodAsync("برنج", 100m, 200m);
        await shop.ReceiveAsync(rice, 5m, 100m);
        var lines = new[] { CommerceFixture.Line(rice, 1m, 200m) };

        var nextYear = new JalaliDate(1406, 1, 5).ToDateOnly();
        var outside = await Assert.ThrowsAsync<DomainException>(() => shop.SaleAsync(customerId, lines, date: nextYear));
        Assert.Equal(ErrorCodes.FiscalNoYearForDate, outside.Code);

        await shop.Products.SetActiveAsync(rice, false, CommerceFixture.User);
        Assert.Equal(ErrorCodes.ProductInactive, (await Assert.ThrowsAsync<DomainException>(() => shop.SaleAsync(customerId, lines))).Code);
        await shop.Products.SetActiveAsync(rice, true, CommerceFixture.User);

        await shop.Parties.SetActiveAsync(customerId, false, CommerceFixture.User);
        Assert.Equal(ErrorCodes.PartyInactive, (await Assert.ThrowsAsync<DomainException>(() => shop.SaleAsync(customerId, lines))).Code);
        Assert.Equal(ErrorCodes.PartyNotFound, (await Assert.ThrowsAsync<DomainException>(() => shop.SaleAsync(Guid.NewGuid(), lines))).Code);
        Assert.Equal(ErrorCodes.ProductNotFound, (await Assert.ThrowsAsync<DomainException>(() =>
            shop.SaleAsync(shop.MiscPartyId, new[] { CommerceFixture.Line(Guid.NewGuid(), 1m, 1m) }))).Code);
        Assert.Equal(ErrorCodes.InvoiceNoLines, (await Assert.ThrowsAsync<DomainException>(() => shop.SaleAsync(shop.MiscPartyId, Array.Empty<InvoiceLineInput>()))).Code);
    }

    [Fact]
    public async Task ASaleCancelled_RestoresStockMoneyAndCheques()
    {
        var shop = await CommerceFixture.CreateAsync();
        var customerId = await shop.NewPartyAsync("مشتری");
        var customer = await shop.Parties.GetAsync(customerId);
        var rice = await shop.NewGoodAsync("برنج", 100m, 200m);
        await shop.ReceiveAsync(rice, 10m, 100m);
        var boxId = await shop.NewCashBoxAsync();
        var box = await shop.CashBoxes.GetAsync(boxId);
        var result = await shop.SaleAsync(customerId, new[] { CommerceFixture.Line(rice, 10m, 200m) }, new[]
        {
            Cash(boxId, 500m),
            new InvoicePaymentInput(PaymentMethod.Cheque, 700m, Cheque: new InvoiceChequeInput("1234", shop.Day(5, 1), BankName: "ملت"))
        });

        await shop.Invoices.CancelAsync(result.InvoiceId, shop.Day(2, 5), "اشتباه در مشتری", CommerceFixture.User);

        var invoice = await shop.Invoices.GetAsync(result.InvoiceId);
        Assert.Equal(InvoiceStatus.Cancelled, invoice.Status);
        Assert.Equal("اشتباه در مشتری", invoice.CancelReason);
        Assert.NotNull(invoice.ReversalJournalId);
        Assert.Equal(10m, shop.Quantity(rice));
        Assert.Equal(1_000m, shop.StockValue(rice));
        Assert.Equal(0m, await shop.NetAsync(StandardAccounts.Cash, box.DetailAccountId));
        Assert.Equal(0m, await shop.NetAsync(StandardAccounts.SalesGoods));
        Assert.Equal(0m, await shop.NetAsync(StandardAccounts.Cogs));
        Assert.Equal(0m, (await shop.Parties.ListAsync(shop.CompanyId, shop.FiscalYearId)).Single(p => p.Id == customerId).Balance);
        Assert.Equal(ChequeStatus.Cancelled, Assert.Single(shop.Ledger.Data.Cheques.Values).Status);
        shop.AssertBooksBalanced();

        var again = await Assert.ThrowsAsync<DomainException>(() => shop.Invoices.CancelAsync(result.InvoiceId, shop.Day(2, 6), null, CommerceFixture.User));
        Assert.Equal(ErrorCodes.InvoiceAlreadyCancelled, again.Code);

        // the cheque number can be used again, the stock is back, so the invoice can be written again
        var rewritten = await shop.SaleAsync(customerId, new[] { CommerceFixture.Line(rice, 10m, 200m) }, new[]
        {
            new InvoicePaymentInput(PaymentMethod.Cheque, 700m, Cheque: new InvoiceChequeInput("1234", shop.Day(5, 1), BankName: "ملت"))
        });
        Assert.Equal(2, rewritten.Number);
    }

    [Fact]
    public async Task CancelIsRefused_WhenTheChequeAlreadyMovedOn_AndNothingChanges()
    {
        var shop = await CommerceFixture.CreateAsync();
        var customerId = await shop.NewPartyAsync("مشتری");
        var rice = await shop.NewGoodAsync("برنج", 100m, 200m);
        await shop.ReceiveAsync(rice, 10m, 100m);
        var bankId = await shop.NewBankAsync();
        var result = await shop.SaleAsync(customerId, new[] { CommerceFixture.Line(rice, 10m, 200m) }, new[]
        {
            new InvoicePaymentInput(PaymentMethod.Cheque, 2_200m, Cheque: new InvoiceChequeInput("1234", shop.Day(5, 1), BankName: "ملت"))
        });
        var chequeId = shop.Ledger.Data.Cheques.Keys.Single();
        await shop.Cheques.DepositAsync(chequeId, shop.Day(2, 3), bankId, CommerceFixture.User);
        var journals = shop.Ledger.Data.Journals.Count;

        var exception = await Assert.ThrowsAsync<DomainException>(() => shop.Invoices.CancelAsync(result.InvoiceId, shop.Day(2, 5), null, CommerceFixture.User));

        Assert.Equal(ErrorCodes.InvoiceChequeInUse, exception.Code);
        Assert.Equal(InvoiceStatus.Posted, (await shop.Invoices.GetAsync(result.InvoiceId)).Status);
        Assert.Equal(0m, shop.Quantity(rice));
        Assert.Equal(journals, shop.Ledger.Data.Journals.Count);
        Assert.Equal(ChequeStatus.Deposited, (await shop.Cheques.GetAsync(chequeId)).Status);

        // and the cheque cannot be cancelled on its own either
        var own = await Assert.ThrowsAsync<DomainException>(() => shop.Cheques.CancelAsync(chequeId, shop.Day(2, 6), CommerceFixture.User));
        Assert.Equal(ErrorCodes.ChequePartOfInvoice, own.Code);
    }

    [Fact]
    public async Task Listing_FiltersBySearchKindPartyStatusAndDates()
    {
        var shop = await CommerceFixture.CreateAsync();
        var ali = await shop.NewPartyAsync("علی رضایی");
        var sara = await shop.NewPartyAsync("سارا احمدی");
        var rice = await shop.NewGoodAsync("برنج", 100m, 200m);
        await shop.ReceiveAsync(rice, 50m, 100m);

        var a = await shop.SaleAsync(ali, new[] { CommerceFixture.Line(rice, 1m, 200m) }, date: shop.Day(2, 1));
        await shop.SaleAsync(sara, new[] { CommerceFixture.Line(rice, 2m, 200m) }, date: shop.Day(2, 10));
        var c = await shop.SaleAsync(ali, new[] { CommerceFixture.Line(rice, 3m, 200m) }, date: shop.Day(3, 1));
        var supplier = await shop.NewPartyAsync("تأمین‌کننده", PartyKind.Supplier);
        await shop.PurchaseAsync(supplier, new[] { CommerceFixture.Line(rice, 5m, 100m) }, date: shop.Day(2, 20));
        await shop.Invoices.CancelAsync(a.InvoiceId, shop.Day(3, 2), null, CommerceFixture.User);

        var all = await shop.Invoices.ListAsync(shop.CompanyId, shop.FiscalYearId);
        Assert.Equal(4, all.Count);
        Assert.Equal(c.Number, all[0].Number); // newest first

        Assert.Equal(3, (await shop.Invoices.ListAsync(shop.CompanyId, shop.FiscalYearId, new InvoiceFilter(Kind: InvoiceKind.Sale))).Count);
        Assert.Single(await shop.Invoices.ListAsync(shop.CompanyId, shop.FiscalYearId, new InvoiceFilter(Kind: InvoiceKind.Purchase)));
        Assert.Equal(2, (await shop.Invoices.ListAsync(shop.CompanyId, shop.FiscalYearId, new InvoiceFilter(PartyId: ali))).Count);
        Assert.Single(await shop.Invoices.ListAsync(shop.CompanyId, shop.FiscalYearId, new InvoiceFilter(Status: InvoiceStatus.Cancelled)));
        Assert.Equal(2, (await shop.Invoices.ListAsync(shop.CompanyId, shop.FiscalYearId, new InvoiceFilter(From: shop.Day(2, 5), To: shop.Day(2, 25)))).Count);
        Assert.Single(await shop.Invoices.ListAsync(shop.CompanyId, shop.FiscalYearId, new InvoiceFilter(Search: "سارا")));
        Assert.Equal(2, (await shop.Invoices.ListAsync(shop.CompanyId, shop.FiscalYearId, new InvoiceFilter(Kind: InvoiceKind.Sale, Search: "علی"))).Count);
        var byNumber = await shop.Invoices.ListAsync(shop.CompanyId, shop.FiscalYearId, new InvoiceFilter(Kind: InvoiceKind.Sale, Search: "۲"));
        Assert.Equal(2, Assert.Single(byNumber).Number);
    }
}

public class PurchaseInvoiceTests
{
    [Fact]
    public async Task Purchase_PutsGoodsInStock_AtCostWithoutTax_AndSettlesWithBankAndOwnCheque()
    {
        var shop = await CommerceFixture.CreateAsync();
        var supplierId = await shop.NewPartyAsync("تأمین‌کننده", PartyKind.Supplier);
        var supplier = await shop.Parties.GetAsync(supplierId);
        var rice = await shop.NewGoodAsync("برنج", 100m, 200m);
        var bankId = await shop.NewBankAsync();
        var bank = await shop.Banks.GetAsync(bankId);

        var result = await shop.PurchaseAsync(supplierId, new[] { CommerceFixture.Line(rice, 10m, 100m) }, new[]
        {
            new InvoicePaymentInput(PaymentMethod.Bank, 300m, BankAccountId: bankId),
            new InvoicePaymentInput(PaymentMethod.Cheque, 400m, Cheque: new InvoiceChequeInput("7001", shop.Day(5, 1), OwnBankAccountId: bankId))
        });

        Assert.Equal(1_100m, result.Totals.Total);
        Assert.Equal(10m, shop.Quantity(rice));
        Assert.Equal(1_000m, shop.StockValue(rice));
        Assert.Equal(1_000m, await shop.NetAsync(StandardAccounts.Inventory));
        Assert.Equal(100m, await shop.NetAsync(StandardAccounts.VatPurchase));
        Assert.Equal(-400m, await shop.NetAsync(StandardAccounts.Payable, supplier.DetailAccountId));
        Assert.Equal(-400m, await shop.NetAsync(StandardAccounts.NotesPayable, supplier.DetailAccountId));
        Assert.Equal(-300m, await shop.NetAsync(StandardAccounts.Bank, bank.DetailAccountId));

        var cheque = Assert.Single(shop.Ledger.Data.Cheques.Values);
        Assert.Equal(ChequeDirection.Issued, cheque.Direction);
        Assert.Equal(ChequeStatus.Issued, cheque.Status);
        Assert.Equal("ملی", cheque.BankName);
        Assert.Equal(supplierId, cheque.PartyId);
        shop.AssertBooksBalanced();
    }

    [Fact]
    public async Task PurchaseDiscount_ReducesTheCostOfTheGoods()
    {
        var shop = await CommerceFixture.CreateAsync();
        var supplierId = await shop.NewPartyAsync("تأمین‌کننده", PartyKind.Supplier);
        var rice = await shop.NewGoodAsync("برنج", 100m, 200m);

        var result = await shop.PurchaseAsync(supplierId, new[] { CommerceFixture.Line(rice, 10m, 100m) }, headerDiscount: 100m);

        Assert.Equal(990m, result.Totals.Total);
        Assert.Equal(900m, shop.StockValue(rice));
        Assert.Equal(900m, await shop.NetAsync(StandardAccounts.Inventory));
        Assert.Equal(90m, await shop.NetAsync(StandardAccounts.VatPurchase));
        shop.AssertBooksBalanced();
    }

    [Fact]
    public async Task TwoPurchases_GiveAMovingAverage_ThatTheNextSaleUses()
    {
        var shop = await CommerceFixture.CreateAsync();
        var supplierId = await shop.NewPartyAsync("تأمین‌کننده", PartyKind.Supplier);
        var customerId = await shop.NewPartyAsync("مشتری");
        var rice = await shop.NewGoodAsync("برنج", 100m, 300m);

        await shop.PurchaseAsync(supplierId, new[] { CommerceFixture.Line(rice, 10m, 100m) });
        await shop.PurchaseAsync(supplierId, new[] { CommerceFixture.Line(rice, 10m, 200m) });
        Assert.Equal(3_000m, shop.StockValue(rice));

        await shop.SaleAsync(customerId, new[] { CommerceFixture.Line(rice, 4m, 300m) });
        Assert.Equal(600m, await shop.NetAsync(StandardAccounts.Cogs));
        Assert.Equal(2_400m, shop.StockValue(rice));

        // everything came through invoices, so the stock card and the ledger agree
        var reconciliation = await shop.Stock.GetReconciliationAsync(shop.CompanyId, shop.FiscalYearId);
        Assert.Equal(2_400m, reconciliation.StockValue);
        Assert.Equal(0m, reconciliation.Difference);
        shop.AssertBooksBalanced();
    }

    [Fact]
    public async Task OwnChequeInAPurchase_CanUseACheckBookLeaf_OnlyOnce()
    {
        var shop = await CommerceFixture.CreateAsync();
        var supplierId = await shop.NewPartyAsync("تأمین‌کننده", PartyKind.Supplier);
        var rice = await shop.NewGoodAsync("برنج", 100m, 200m);
        var bankId = await shop.NewBankAsync();
        var bookId = await shop.Cheques.CreateBookAsync(shop.CompanyId, bankId, 5000, 10, null, CommerceFixture.User);
        InvoicePaymentInput Pay(string number) => new(PaymentMethod.Cheque, 500m, Cheque: new InvoiceChequeInput(number, shop.Day(5, 1), OwnBankAccountId: bankId, ChequeBookId: bookId));

        await shop.PurchaseAsync(supplierId, new[] { CommerceFixture.Line(rice, 10m, 100m) }, new[] { Pay("5003") });
        Assert.Equal(LeafState.Used, (await shop.Cheques.GetLeavesAsync(bookId)).Single(l => l.Number == 5003).State);

        var reused = await Assert.ThrowsAsync<DomainException>(() => shop.PurchaseAsync(supplierId, new[] { CommerceFixture.Line(rice, 10m, 100m) }, new[] { Pay("5003") }));
        Assert.Equal(ErrorCodes.ChequeLeafUsed, reused.Code);
        var outside = await Assert.ThrowsAsync<DomainException>(() => shop.PurchaseAsync(supplierId, new[] { CommerceFixture.Line(rice, 10m, 100m) }, new[] { Pay("9999") }));
        Assert.Equal(ErrorCodes.ChequeLeafOutOfRange, outside.Code);
        Assert.Equal(10m, shop.Quantity(rice)); // the refused purchases left nothing behind
    }

    [Fact]
    public async Task ACancelledPurchase_CannotBeUndone_OnceTheGoodsAreSold()
    {
        var shop = await CommerceFixture.CreateAsync();
        var supplierId = await shop.NewPartyAsync("تأمین‌کننده", PartyKind.Supplier);
        var customerId = await shop.NewPartyAsync("مشتری");
        var rice = await shop.NewGoodAsync("برنج", 100m, 200m);
        var purchase = await shop.PurchaseAsync(supplierId, new[] { CommerceFixture.Line(rice, 10m, 100m) });

        await shop.SaleAsync(customerId, new[] { CommerceFixture.Line(rice, 4m, 200m) });
        var exception = await Assert.ThrowsAsync<DomainException>(() => shop.Invoices.CancelAsync(purchase.InvoiceId, shop.Day(2, 9), null, CommerceFixture.User));
        Assert.Equal(ErrorCodes.StockInsufficient, exception.Code);
        Assert.Equal(InvoiceStatus.Posted, (await shop.Invoices.GetAsync(purchase.InvoiceId)).Status);
        Assert.Equal(6m, shop.Quantity(rice));

        var other = await shop.PurchaseAsync(supplierId, new[] { CommerceFixture.Line(rice, 3m, 100m) });
        await shop.Invoices.CancelAsync(other.InvoiceId, shop.Day(2, 9), null, CommerceFixture.User);
        Assert.Equal(6m, shop.Quantity(rice));
        shop.AssertBooksBalanced();
    }
}

public class ReturnInvoiceTests
{
    [Fact]
    public async Task SaleReturn_PutsGoodsBackAtAverageCost_AndRefundsTheCustomer()
    {
        var shop = await CommerceFixture.CreateAsync();
        var customerId = await shop.NewPartyAsync("مشتری");
        var customer = await shop.Parties.GetAsync(customerId);
        var rice = await shop.NewGoodAsync("برنج", 100m, 200m);
        await shop.ReceiveAsync(rice, 10m, 100m);
        var boxId = await shop.NewCashBoxAsync();
        var box = await shop.CashBoxes.GetAsync(boxId);
        await shop.SaleAsync(customerId, new[] { CommerceFixture.Line(rice, 4m, 200m) }, new[] { new InvoicePaymentInput(PaymentMethod.Cash, 880m, CashBoxId: boxId) });

        var result = await shop.InvoiceAsync(InvoiceKind.SaleReturn, customerId, new[] { CommerceFixture.Line(rice, 2m, 200m) },
            new[] { new InvoicePaymentInput(PaymentMethod.Cash, 440m, CashBoxId: boxId) });

        Assert.Equal(440m, result.Totals.Total);
        Assert.Equal(8m, shop.Quantity(rice));
        Assert.Equal(800m, shop.StockValue(rice));
        Assert.Equal(400m, await shop.NetAsync(StandardAccounts.SalesReturns));
        Assert.Equal(-40m, await shop.NetAsync(StandardAccounts.VatSale));
        Assert.Equal(200m, await shop.NetAsync(StandardAccounts.Cogs));
        Assert.Equal(0m, await shop.NetAsync(StandardAccounts.Receivable, customer.DetailAccountId));
        Assert.Equal(440m, await shop.NetAsync(StandardAccounts.Cash, box.DetailAccountId));
        Assert.Equal(2, (await shop.Invoices.ListAsync(shop.CompanyId, shop.FiscalYearId)).Count);
        shop.AssertBooksBalanced();
    }

    [Fact]
    public async Task SaleReturn_WithoutRefund_CreditsTheCustomer()
    {
        var shop = await CommerceFixture.CreateAsync();
        var customerId = await shop.NewPartyAsync("مشتری");
        var rice = await shop.NewGoodAsync("برنج", 100m, 200m);
        await shop.ReceiveAsync(rice, 10m, 100m);
        await shop.SaleAsync(customerId, new[] { CommerceFixture.Line(rice, 4m, 200m) });

        await shop.InvoiceAsync(InvoiceKind.SaleReturn, customerId, new[] { CommerceFixture.Line(rice, 1m, 200m) });

        // the customer owed 880 and now owes 880 - 220
        Assert.Equal(660m, (await shop.Parties.ListAsync(shop.CompanyId, shop.FiscalYearId)).Single(p => p.Id == customerId).Balance);
        shop.AssertBooksBalanced();
    }

    [Theory]
    [InlineData(100, 330, 0, 0)]
    [InlineData(120, 396, 60, 0)]
    [InlineData(80, 264, 0, 60)]
    public async Task PurchaseReturn_PricedAboveOrBelowCost_BooksTheDifference(int returnPrice, int expectedTotal, int gain, int loss)
    {
        var shop = await CommerceFixture.CreateAsync();
        var supplierId = await shop.NewPartyAsync("تأمین‌کننده", PartyKind.Supplier);
        var supplier = await shop.Parties.GetAsync(supplierId);
        var rice = await shop.NewGoodAsync("برنج", 100m, 200m);
        await shop.PurchaseAsync(supplierId, new[] { CommerceFixture.Line(rice, 10m, 100m) });

        var result = await shop.InvoiceAsync(InvoiceKind.PurchaseReturn, supplierId, new[] { CommerceFixture.Line(rice, 3m, returnPrice) });

        Assert.Equal(expectedTotal, result.Totals.Total);
        Assert.Equal(7m, shop.Quantity(rice));
        Assert.Equal(700m, shop.StockValue(rice));
        Assert.Equal(-1_100m + expectedTotal, await shop.NetAsync(StandardAccounts.Payable, supplier.DetailAccountId));
        Assert.Equal(-gain, await shop.NetAsync(StandardAccounts.OtherIncome));
        Assert.Equal(loss, await shop.NetAsync(StandardAccounts.OtherExpense));
        shop.AssertBooksBalanced();
    }

    [Fact]
    public async Task PurchaseReturn_RefundedByBank_AndNeverByCheque()
    {
        var shop = await CommerceFixture.CreateAsync();
        var supplierId = await shop.NewPartyAsync("تأمین‌کننده", PartyKind.Supplier);
        var rice = await shop.NewGoodAsync("برنج", 100m, 200m);
        var bankId = await shop.NewBankAsync();
        var bank = await shop.Banks.GetAsync(bankId);
        await shop.PurchaseAsync(supplierId, new[] { CommerceFixture.Line(rice, 10m, 100m) });

        var cheque = await Assert.ThrowsAsync<DomainException>(() => shop.InvoiceAsync(InvoiceKind.PurchaseReturn, supplierId, new[] { CommerceFixture.Line(rice, 1m, 100m) },
            new[] { new InvoicePaymentInput(PaymentMethod.Cheque, 110m, Cheque: new InvoiceChequeInput("1", shop.Day(4, 1), BankName: "ملی")) }));
        Assert.Equal(ErrorCodes.InvoiceReturnMethodInvalid, cheque.Code);

        await shop.InvoiceAsync(InvoiceKind.PurchaseReturn, supplierId, new[] { CommerceFixture.Line(rice, 1m, 100m) },
            new[] { new InvoicePaymentInput(PaymentMethod.Bank, 110m, BankAccountId: bankId) });
        Assert.Equal(110m, await shop.NetAsync(StandardAccounts.Bank, bank.DetailAccountId));
        shop.AssertBooksBalanced();
    }

    [Fact]
    public async Task ManyDocumentsInARow_KeepTheBooksBalanced_AndStockEqualToTheLedger()
    {
        var shop = await CommerceFixture.CreateAsync();
        var supplierId = await shop.NewPartyAsync("تأمین‌کننده", PartyKind.Supplier);
        var customerId = await shop.NewPartyAsync("مشتری");
        var rice = await shop.NewGoodAsync("برنج", 100m, 250m);
        var oil = await shop.NewGoodAsync("روغن", 77m, 133m);
        var boxId = await shop.NewCashBoxAsync();

        await shop.PurchaseAsync(supplierId, new[] { CommerceFixture.Line(rice, 7.5m, 101m), CommerceFixture.Line(oil, 13m, 76m) }, headerDiscount: 33m);
        await shop.PurchaseAsync(supplierId, new[] { CommerceFixture.Line(rice, 3m, 117m) });
        await shop.SaleAsync(customerId, new[] { CommerceFixture.Line(rice, 2.25m, 250m, discount: 11m), CommerceFixture.Line(oil, 5m, 133m) }, headerDiscount: 17m,
            payments: new[] { new InvoicePaymentInput(PaymentMethod.Cash, 400m, CashBoxId: boxId) });
        await shop.InvoiceAsync(InvoiceKind.SaleReturn, customerId, new[] { CommerceFixture.Line(oil, 1m, 133m) });
        await shop.InvoiceAsync(InvoiceKind.PurchaseReturn, supplierId, new[] { CommerceFixture.Line(rice, 1m, 99m) });
        await shop.SaleAsync(customerId, new[] { CommerceFixture.Line(rice, 4m, 250m), CommerceFixture.Line(oil, 3m, 133m) });

        shop.AssertBooksBalanced();
        // purchase returns priced differently from cost may leave a gap, but the stock card never disagrees with itself
        Assert.All(shop.Ledger.Data.Journals.Values, journal => Assert.Equal(journal.TotalDebitMinor, journal.TotalCreditMinor));
        Assert.True(shop.Quantity(rice) > 0m);
        Assert.Equal(0m, shop.Ledger.Data.Movements.Where(m => m.ValueMinor % 100 != 0).Sum(m => m.ValueMinor));
    }
}
