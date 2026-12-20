using AccountingERP.Application.Accounting;
using AccountingERP.Application.Banking;
using AccountingERP.Application.Cheques;
using AccountingERP.Domain.Banking;
using AccountingERP.Domain.Cheques;
using AccountingERP.Domain.Common;
using AccountingERP.UnitTests.TestSupport;

namespace AccountingERP.UnitTests.Commerce;

public class BankingTests
{
    [Fact]
    public async Task BankAccounts_GetTheirOwnDetailAccount_AndATitle()
    {
        var shop = await CommerceFixture.CreateAsync();
        var id = await shop.Banks.CreateAsync(shop.CompanyId, new BankAccountInput(" ملي ", "مرکزی", "0101-234567", "6037-9911-2233-4455", "ir 06 0170 0000 0010 1234 5678 90"), CommerceFixture.User);
        var bank = await shop.Banks.GetAsync(id);

        Assert.Equal("40001", bank.Code);
        Assert.Equal("ملی - ۰۱۰۱-۲۳۴۵۶۷", bank.Title);
        Assert.Equal("6037991122334455", bank.CardNumber);
        Assert.Equal("IR060170000000101234567890", bank.Iban);
        Assert.Equal(bank.Title, shop.Ledger.Data.Details[bank.DetailAccountId].Title);

        var second = await shop.NewBankAsync("پاسارگاد", "777");
        Assert.Equal("40002", (await shop.Banks.GetAsync(second)).Code);
    }

    [Theory]
    [InlineData("", null, null, ErrorCodes.BankNameRequired)]
    [InlineData("ملی", "12ab", null, ErrorCodes.BankNumberInvalid)]
    [InlineData("ملی", "123", "1234", ErrorCodes.BankCardInvalid)]
    public async Task BankAccounts_ValidateTheirNumbers(string name, string? number, string? card, string expected)
    {
        var shop = await CommerceFixture.CreateAsync();
        var exception = await Assert.ThrowsAsync<DomainException>(() =>
            shop.Banks.CreateAsync(shop.CompanyId, new BankAccountInput(name, AccountNumber: number, CardNumber: card), CommerceFixture.User));
        Assert.Equal(expected, exception.Code);
    }

    [Fact]
    public async Task BankAccounts_RejectABadIban()
    {
        var shop = await CommerceFixture.CreateAsync();
        var exception = await Assert.ThrowsAsync<DomainException>(() =>
            shop.Banks.CreateAsync(shop.CompanyId, new BankAccountInput("ملی", Iban: "IR12"), CommerceFixture.User));
        Assert.Equal(ErrorCodes.BankIbanInvalid, exception.Code);
    }

    [Fact]
    public async Task BankBalanceAndStatement_ComeFromTheLedger()
    {
        var shop = await CommerceFixture.CreateAsync();
        var bankId = await shop.NewBankAsync();
        var bank = await shop.Banks.GetAsync(bankId);
        var accounts = await shop.Standards.ResolveAsync(shop.CompanyId, new[] { StandardAccounts.Bank, "5101" });
        await shop.Journals.CreatePostedAsync(new AccountingERP.Application.Journals.CreateJournalCommand(
            shop.CompanyId, shop.Day(1, 3), AccountingERP.Domain.Journals.JournalEntryType.General, "واریز سرمایه", null,
            new[]
            {
                new AccountingERP.Domain.Journals.JournalLineDraft(accounts[StandardAccounts.Bank].Id, 5_000m, 0m, bank.DetailAccountId),
                new AccountingERP.Domain.Journals.JournalLineDraft(accounts["5101"].Id, 0m, 5_000m)
            },
            CommerceFixture.User));

        var list = await shop.Banks.ListAsync(shop.CompanyId, shop.FiscalYearId);
        Assert.Equal(5_000m, Assert.Single(list).Balance);

        var statement = await shop.Banks.GetStatementAsync(shop.CompanyId, shop.FiscalYearId, bankId);
        Assert.Equal(5_000m, statement.ClosingBalance);
        Assert.Contains("بانک", Assert.Single(statement.Rows).Account);
    }

    [Fact]
    public async Task CashBoxes_AreCreatedInTheirOwnRange_AndTheDefaultOnlyOnce()
    {
        var shop = await CommerceFixture.CreateAsync();
        var first = await shop.CashBoxes.EnsureDefaultAsync(shop.CompanyId, CommerceFixture.User);
        var again = await shop.CashBoxes.EnsureDefaultAsync(shop.CompanyId, CommerceFixture.User);
        Assert.Equal(first, again);
        Assert.Equal("30001", (await shop.CashBoxes.GetAsync(first)).Code);

        var petty = await shop.CashBoxes.CreateAsync(shop.CompanyId, new CashBoxInput("تنخواه آقای رضایی", CashBoxKind.PettyCash, "رضایی"), CommerceFixture.User);
        Assert.Equal("30002", (await shop.CashBoxes.GetAsync(petty)).Code);

        await shop.CashBoxes.SetActiveAsync(petty, false, CommerceFixture.User);
        Assert.Single(await shop.CashBoxes.ListAsync(shop.CompanyId, shop.FiscalYearId));
        Assert.Equal(2, (await shop.CashBoxes.ListAsync(shop.CompanyId, shop.FiscalYearId, includeInactive: true)).Count);
        Assert.False(shop.Ledger.Data.Details[(await shop.CashBoxes.GetAsync(petty)).DetailAccountId].IsActive);

        var empty = await Assert.ThrowsAsync<DomainException>(() => shop.CashBoxes.CreateAsync(shop.CompanyId, new CashBoxInput("  "), CommerceFixture.User));
        Assert.Equal(ErrorCodes.CashBoxTitleRequired, empty.Code);
    }
}

public class ChequeTests
{
    private static ReceivedChequeInput Received(CommerceFixture shop, Guid party, decimal amount = 400m, string number = "123456", string bank = "ملی", int dueMonth = 2, int dueDay = 1) =>
        new(shop.Day(1, 10), number, bank, party, amount, shop.Day(1, 10), shop.Day(dueMonth, dueDay), OwnerName: "صاحب حساب");

    [Fact]
    public async Task ReceivedCheque_MovesTheDebtFromReceivablesToNotesReceivable()
    {
        var shop = await CommerceFixture.CreateAsync();
        var customerId = await shop.NewPartyAsync("علی رضایی");
        var customer = await shop.Parties.GetAsync(customerId);
        await shop.OweAsync(customerId, 1_000m);

        var chequeId = await shop.Cheques.ReceiveAsync(shop.CompanyId, Received(shop, customerId), CommerceFixture.User);

        Assert.Equal(600m, await shop.NetAsync(StandardAccounts.Receivable, customer.DetailAccountId));
        Assert.Equal(400m, await shop.NetAsync(StandardAccounts.NotesReceivable, customer.DetailAccountId));
        var cheque = await shop.Cheques.GetAsync(chequeId);
        Assert.Equal(ChequeStatus.InHand, cheque.Status);
        Assert.NotNull(cheque.JournalEntryId);
        Assert.Single(await shop.Cheques.GetHistoryAsync(chequeId));
    }

    [Fact]
    public async Task ReceivedCheque_FullLifeCycle_DepositThenCollect()
    {
        var shop = await CommerceFixture.CreateAsync();
        var customerId = await shop.NewPartyAsync("مشتری");
        var customer = await shop.Parties.GetAsync(customerId);
        var bankId = await shop.NewBankAsync();
        var bank = await shop.Banks.GetAsync(bankId);
        await shop.OweAsync(customerId, 1_000m);
        var chequeId = await shop.Cheques.ReceiveAsync(shop.CompanyId, Received(shop, customerId), CommerceFixture.User);

        await shop.Cheques.DepositAsync(chequeId, shop.Day(1, 20), bankId, CommerceFixture.User);
        Assert.Equal(ChequeStatus.Deposited, (await shop.Cheques.GetAsync(chequeId)).Status);
        Assert.Equal(0m, await shop.NetAsync(StandardAccounts.NotesReceivable, customer.DetailAccountId));
        Assert.Equal(400m, await shop.NetAsync(StandardAccounts.NotesAtBank));

        await shop.Cheques.CollectAsync(chequeId, shop.Day(2, 1), null, CommerceFixture.User);
        Assert.Equal(ChequeStatus.Collected, (await shop.Cheques.GetAsync(chequeId)).Status);
        Assert.Equal(0m, await shop.NetAsync(StandardAccounts.NotesAtBank));
        Assert.Equal(400m, await shop.NetAsync(StandardAccounts.Bank, bank.DetailAccountId));
        Assert.Equal(3, (await shop.Cheques.GetHistoryAsync(chequeId)).Count);

        // a collected cheque cannot be collected again
        var again = await Assert.ThrowsAsync<DomainException>(() => shop.Cheques.CollectAsync(chequeId, shop.Day(2, 2), null, CommerceFixture.User));
        Assert.Equal(ErrorCodes.ChequeStatusInvalid, again.Code);
    }

    [Fact]
    public async Task CollectingStraightFromTheHand_NeedsABankAccount()
    {
        var shop = await CommerceFixture.CreateAsync();
        var customerId = await shop.NewPartyAsync("مشتری");
        var bankId = await shop.NewBankAsync();
        var chequeId = await shop.Cheques.ReceiveAsync(shop.CompanyId, Received(shop, customerId), CommerceFixture.User);

        var missing = await Assert.ThrowsAsync<DomainException>(() => shop.Cheques.CollectAsync(chequeId, shop.Day(1, 15), null, CommerceFixture.User));
        Assert.Equal(ErrorCodes.ChequeBankAccountRequired, missing.Code);
        Assert.Equal(ChequeStatus.InHand, (await shop.Cheques.GetAsync(chequeId)).Status);

        await shop.Cheques.CollectAsync(chequeId, shop.Day(1, 15), bankId, CommerceFixture.User);
        var customer = await shop.Parties.GetAsync(customerId);
        var bank = await shop.Banks.GetAsync(bankId);
        Assert.Equal(0m, await shop.NetAsync(StandardAccounts.NotesReceivable, customer.DetailAccountId));
        Assert.Equal(400m, await shop.NetAsync(StandardAccounts.Bank, bank.DetailAccountId));
    }

    [Fact]
    public async Task BouncedCheque_PutsTheDebtBackOnTheCustomer()
    {
        var shop = await CommerceFixture.CreateAsync();
        var customerId = await shop.NewPartyAsync("مشتری");
        var customer = await shop.Parties.GetAsync(customerId);
        var bankId = await shop.NewBankAsync();
        await shop.OweAsync(customerId, 1_000m);
        var chequeId = await shop.Cheques.ReceiveAsync(shop.CompanyId, Received(shop, customerId), CommerceFixture.User);
        await shop.Cheques.DepositAsync(chequeId, shop.Day(1, 20), bankId, CommerceFixture.User);

        await shop.Cheques.BounceAsync(chequeId, shop.Day(2, 5), CommerceFixture.User);

        Assert.Equal(ChequeStatus.Bounced, (await shop.Cheques.GetAsync(chequeId)).Status);
        Assert.Equal(1_000m, await shop.NetAsync(StandardAccounts.Receivable, customer.DetailAccountId));
        Assert.Equal(0m, await shop.NetAsync(StandardAccounts.NotesAtBank));
    }

    [Fact]
    public async Task EndorsingAReceivedCheque_PaysASupplier()
    {
        var shop = await CommerceFixture.CreateAsync();
        var customerId = await shop.NewPartyAsync("مشتری");
        var supplierId = await shop.NewPartyAsync("تأمین‌کننده", AccountingERP.Domain.Parties.PartyKind.Supplier);
        var supplier = await shop.Parties.GetAsync(supplierId);
        var chequeId = await shop.Cheques.ReceiveAsync(shop.CompanyId, Received(shop, customerId), CommerceFixture.User);

        var same = await Assert.ThrowsAsync<DomainException>(() => shop.Cheques.EndorseAsync(chequeId, shop.Day(1, 12), customerId, CommerceFixture.User));
        Assert.Equal(ErrorCodes.ChequeEndorseSameParty, same.Code);

        await shop.Cheques.EndorseAsync(chequeId, shop.Day(1, 12), supplierId, CommerceFixture.User);
        var cheque = await shop.Cheques.GetAsync(chequeId);
        Assert.Equal(ChequeStatus.Endorsed, cheque.Status);
        Assert.Equal(supplierId, cheque.EndorsedToPartyId);
        Assert.Equal(400m, await shop.NetAsync(StandardAccounts.Payable, supplier.DetailAccountId));
    }

    [Fact]
    public async Task IssuedCheque_PostsNotesPayable_ThenPassesOrReturns()
    {
        var shop = await CommerceFixture.CreateAsync();
        var supplierId = await shop.NewPartyAsync("تأمین‌کننده", AccountingERP.Domain.Parties.PartyKind.Supplier);
        var supplier = await shop.Parties.GetAsync(supplierId);
        var bankId = await shop.NewBankAsync();
        var bank = await shop.Banks.GetAsync(bankId);

        var passing = await shop.Cheques.IssueAsync(shop.CompanyId,
            new IssuedChequeInput(shop.Day(1, 10), "5001", bankId, supplierId, 700m, shop.Day(1, 10), shop.Day(2, 10)), CommerceFixture.User);
        Assert.Equal(700m, await shop.NetAsync(StandardAccounts.Payable, supplier.DetailAccountId));
        Assert.Equal(-700m, await shop.NetAsync(StandardAccounts.NotesPayable, supplier.DetailAccountId));
        Assert.Equal("ملی", (await shop.Cheques.GetAsync(passing)).BankName);

        await shop.Cheques.PassAsync(passing, shop.Day(2, 10), CommerceFixture.User);
        Assert.Equal(ChequeStatus.Passed, (await shop.Cheques.GetAsync(passing)).Status);
        Assert.Equal(0m, await shop.NetAsync(StandardAccounts.NotesPayable, supplier.DetailAccountId));
        Assert.Equal(-700m, await shop.NetAsync(StandardAccounts.Bank, bank.DetailAccountId));

        var returning = await shop.Cheques.IssueAsync(shop.CompanyId,
            new IssuedChequeInput(shop.Day(1, 11), "5002", bankId, supplierId, 300m, shop.Day(1, 11), shop.Day(2, 20)), CommerceFixture.User);
        await shop.Cheques.ReturnAsync(returning, shop.Day(1, 15), CommerceFixture.User);
        Assert.Equal(ChequeStatus.Returned, (await shop.Cheques.GetAsync(returning)).Status);
        Assert.Equal(700m, await shop.NetAsync(StandardAccounts.Payable, supplier.DetailAccountId) + 0m);
    }

    [Fact]
    public async Task Cancel_ReversesTheDocument_ButNotAfterTheChequeMoved()
    {
        var shop = await CommerceFixture.CreateAsync();
        var customerId = await shop.NewPartyAsync("مشتری");
        var customer = await shop.Parties.GetAsync(customerId);
        var bankId = await shop.NewBankAsync();
        await shop.OweAsync(customerId, 1_000m);
        var fresh = await shop.Cheques.ReceiveAsync(shop.CompanyId, Received(shop, customerId, 400m, "111"), CommerceFixture.User);
        var moved = await shop.Cheques.ReceiveAsync(shop.CompanyId, Received(shop, customerId, 100m, "222"), CommerceFixture.User);
        await shop.Cheques.DepositAsync(moved, shop.Day(1, 20), bankId, CommerceFixture.User);

        await shop.Cheques.CancelAsync(fresh, shop.Day(1, 11), CommerceFixture.User);
        Assert.Equal(ChequeStatus.Cancelled, (await shop.Cheques.GetAsync(fresh)).Status);
        Assert.Equal(900m, await shop.NetAsync(StandardAccounts.Receivable, customer.DetailAccountId));

        var exception = await Assert.ThrowsAsync<DomainException>(() => shop.Cheques.CancelAsync(moved, shop.Day(1, 21), CommerceFixture.User));
        Assert.Equal(ErrorCodes.ChequeStatusInvalid, exception.Code);

        // a cancelled number can be recorded again
        await shop.Cheques.ReceiveAsync(shop.CompanyId, Received(shop, customerId, 400m, "111"), CommerceFixture.User);
    }

    [Fact]
    public async Task GuaranteeCheques_AreOnlyRecorded()
    {
        var shop = await CommerceFixture.CreateAsync();
        var customerId = await shop.NewPartyAsync("مشتری");
        var journals = shop.Ledger.Data.Journals.Count;
        var input = Received(shop, customerId, 5_000m, "9000") with { IsGuarantee = true };
        var id = await shop.Cheques.ReceiveAsync(shop.CompanyId, input, CommerceFixture.User);

        Assert.Equal(journals, shop.Ledger.Data.Journals.Count);
        var bankId = await shop.NewBankAsync();
        var deposit = await Assert.ThrowsAsync<DomainException>(() => shop.Cheques.DepositAsync(id, shop.Day(1, 20), bankId, CommerceFixture.User));
        Assert.Equal(ErrorCodes.ChequeStatusInvalid, deposit.Code);

        await shop.Cheques.ReturnAsync(id, shop.Day(3, 1), CommerceFixture.User);
        Assert.Equal(ChequeStatus.Returned, (await shop.Cheques.GetAsync(id)).Status);
        Assert.Equal(journals, shop.Ledger.Data.Journals.Count);

        var summary = await shop.Cheques.GetSummaryAsync(shop.CompanyId, shop.Day(1, 11));
        Assert.Equal(0m, summary.ReceivedInHand);
    }

    [Fact]
    public async Task Validation_NumberAmountBankSayadDuplicate()
    {
        var shop = await CommerceFixture.CreateAsync();
        var customerId = await shop.NewPartyAsync("مشتری");
        async Task<string> CodeOf(ReceivedChequeInput input) =>
            (await Assert.ThrowsAsync<DomainException>(() => shop.Cheques.ReceiveAsync(shop.CompanyId, input, CommerceFixture.User))).Code;

        Assert.Equal(ErrorCodes.ChequeNumberInvalid, await CodeOf(Received(shop, customerId, number: "12ab")));
        Assert.Equal(ErrorCodes.ChequeAmountInvalid, await CodeOf(Received(shop, customerId, amount: 0m)));
        Assert.Equal(ErrorCodes.ChequeBankRequired, await CodeOf(Received(shop, customerId, bank: " ")));
        Assert.Equal(ErrorCodes.ChequeSayadInvalid, await CodeOf(Received(shop, customerId) with { SayadId = "123" }));

        await shop.Cheques.ReceiveAsync(shop.CompanyId, Received(shop, customerId), CommerceFixture.User);
        Assert.Equal(ErrorCodes.ChequeDuplicate, await CodeOf(Received(shop, customerId)));
        await shop.Cheques.ReceiveAsync(shop.CompanyId, Received(shop, customerId, bank: "ملت"), CommerceFixture.User);

        var inactive = await shop.NewPartyAsync("غیرفعال");
        await shop.Parties.SetActiveAsync(inactive, false, CommerceFixture.User);
        Assert.Equal(ErrorCodes.PartyInactive, await CodeOf(Received(shop, inactive, number: "777")));
    }

    [Fact]
    public async Task ListAndSummary_ShowOverdueAndSoonDueCheques()
    {
        var shop = await CommerceFixture.CreateAsync();
        var customerId = await shop.NewPartyAsync("مشتری");
        var supplierId = await shop.NewPartyAsync("تأمین‌کننده", AccountingERP.Domain.Parties.PartyKind.Supplier);
        var bankId = await shop.NewBankAsync();
        var today = shop.Day(3, 10);

        await shop.Cheques.ReceiveAsync(shop.CompanyId, Received(shop, customerId, 100m, "1", dueMonth: 3, dueDay: 1), CommerceFixture.User);   // overdue
        await shop.Cheques.ReceiveAsync(shop.CompanyId, Received(shop, customerId, 200m, "2", dueMonth: 3, dueDay: 14), CommerceFixture.User);  // due within a week
        await shop.Cheques.ReceiveAsync(shop.CompanyId, Received(shop, customerId, 300m, "3", dueMonth: 6, dueDay: 1), CommerceFixture.User);   // later
        var atBank = await shop.Cheques.ReceiveAsync(shop.CompanyId, Received(shop, customerId, 50m, "4", dueMonth: 3, dueDay: 12), CommerceFixture.User);
        await shop.Cheques.DepositAsync(atBank, shop.Day(3, 9), bankId, CommerceFixture.User);
        await shop.Cheques.IssueAsync(shop.CompanyId,
            new IssuedChequeInput(shop.Day(3, 1), "9001", bankId, supplierId, 70m, shop.Day(3, 1), shop.Day(3, 20)), CommerceFixture.User);

        var summary = await shop.Cheques.GetSummaryAsync(shop.CompanyId, today);
        Assert.Equal(600m, summary.ReceivedInHand);
        Assert.Equal(50m, summary.ReceivedAtBank);
        Assert.Equal(70m, summary.IssuedPending);
        Assert.Equal(1, summary.OverdueCount);
        Assert.Equal(100m, summary.OverdueAmount);
        Assert.Equal(2, summary.DueWithinWeekCount);
        Assert.Equal(250m, summary.DueWithinWeekAmount);

        var all = await shop.Cheques.ListAsync(shop.CompanyId, today);
        Assert.Equal(new[] { "1", "4", "2", "9001", "3" }, all.Select(c => c.Number).ToArray());
        Assert.True(all[0].IsOverdue);
        Assert.Equal(-9, all[0].DaysToDue);

        var received = await shop.Cheques.ListAsync(shop.CompanyId, today, new ChequeFilter(ChequeDirection.Received, OpenOnly: true));
        Assert.Equal(4, received.Count);
        var search = await shop.Cheques.ListAsync(shop.CompanyId, today, new ChequeFilter(Search: "تأمین"));
        Assert.Equal("9001", Assert.Single(search).Number);
        var window = await shop.Cheques.ListAsync(shop.CompanyId, today, new ChequeFilter(DueFrom: shop.Day(3, 11), DueTo: shop.Day(3, 15)));
        Assert.Equal(new[] { "4", "2" }.OrderBy(x => x).ToArray(), window.Select(c => c.Number).OrderBy(x => x).ToArray());
    }

    [Fact]
    public async Task ChequeBooks_TrackFreeUsedAndSpoiledLeaves()
    {
        var shop = await CommerceFixture.CreateAsync();
        var supplierId = await shop.NewPartyAsync("تأمین‌کننده", AccountingERP.Domain.Parties.PartyKind.Supplier);
        var bankId = await shop.NewBankAsync();
        var bookId = await shop.Cheques.CreateBookAsync(shop.CompanyId, bankId, 1001, 10, "دسته اول", CommerceFixture.User);

        await shop.Cheques.IssueAsync(shop.CompanyId,
            new IssuedChequeInput(shop.Day(2, 1), "1003", bankId, supplierId, 100m, shop.Day(2, 1), shop.Day(3, 1), ChequeBookId: bookId), CommerceFixture.User);
        await shop.Cheques.VoidLeafAsync(bookId, 1005, CommerceFixture.User);

        var leaves = await shop.Cheques.GetLeavesAsync(bookId);
        Assert.Equal(10, leaves.Count);
        Assert.Equal(LeafState.Used, leaves.Single(l => l.Number == 1003).State);
        Assert.Equal(LeafState.Void, leaves.Single(l => l.Number == 1005).State);
        Assert.Equal(LeafState.Free, leaves.Single(l => l.Number == 1001).State);

        var book = Assert.Single(await shop.Cheques.ListBooksAsync(shop.CompanyId));
        Assert.Equal((1, 1, 8), (book.Used, book.Voided, book.Free));
        Assert.Equal(1010, book.LastNumber);

        async Task<string> CodeOf(string number)
        {
            var exception = await Assert.ThrowsAsync<DomainException>(() => shop.Cheques.IssueAsync(shop.CompanyId,
                new IssuedChequeInput(shop.Day(2, 2), number, bankId, supplierId, 100m, shop.Day(2, 2), shop.Day(3, 2), ChequeBookId: bookId), CommerceFixture.User));
            return exception.Code;
        }

        Assert.Equal(ErrorCodes.ChequeLeafUsed, await CodeOf("1003"));
        Assert.Equal(ErrorCodes.ChequeLeafUsed, await CodeOf("1005"));
        Assert.Equal(ErrorCodes.ChequeLeafOutOfRange, await CodeOf("2000"));

        var used = await Assert.ThrowsAsync<DomainException>(() => shop.Cheques.VoidLeafAsync(bookId, 1003, CommerceFixture.User));
        Assert.Equal(ErrorCodes.ChequeLeafUsed, used.Code);

        // cancelling the cheque frees nothing: the leaf is spent, but the number may be recorded again only after cancelling
        var bad = await Assert.ThrowsAsync<DomainException>(() => shop.Cheques.CreateBookAsync(shop.CompanyId, bankId, 1, 101, null, CommerceFixture.User));
        Assert.Equal(ErrorCodes.ChequeBookInvalid, bad.Code);
    }
}
