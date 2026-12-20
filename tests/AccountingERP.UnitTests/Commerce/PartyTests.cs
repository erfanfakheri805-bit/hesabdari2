using AccountingERP.Application.Parties;
using AccountingERP.Domain.Common;
using AccountingERP.Domain.Journals;
using AccountingERP.Domain.Parties;
using AccountingERP.Shared.Calendar;
using AccountingERP.UnitTests.TestSupport;

namespace AccountingERP.UnitTests.Commerce;

public class PartyTests
{
    private static DateOnly Day(int month, int day) => new JalaliDate(1405, month, day).ToDateOnly();

    [Theory]
    [InlineData("0499370899", true)]
    [InlineData("1234567891", true)]
    [InlineData("1234567890", false)]
    [InlineData("1111111111", false)]
    [InlineData("12345", false)]
    [InlineData("", false)]
    [InlineData("۰۴۹۹۳۷۰۸۹۹", true)]
    public void NationalCode_UsesTheCheckDigit(string code, bool expected)
    {
        Assert.Equal(expected, PartyRules.IsValidNationalCode(code));
    }

    [Fact]
    public void LegalId_NeedsElevenDigits()
    {
        Assert.True(PartyRules.IsValidLegalId("10320012345"));
        Assert.False(PartyRules.IsValidLegalId("1032001234"));
        Assert.False(PartyRules.IsValidLegalId("1032001234a"));
    }

    [Fact]
    public async Task Create_MakesTheDetailAccountInTheSameStep_AndGivesTheNextCode()
    {
        var fixture = new LedgerFixture();
        var first = await fixture.Parties.CreateAsync(fixture.CompanyId, new PartyInput(null, "علی رضایی", PartyKind.Customer), LedgerFixture.User);
        var second = await fixture.Parties.CreateAsync(fixture.CompanyId, new PartyInput("", "شرکت آسمان", PartyKind.Supplier), LedgerFixture.User);

        var one = await fixture.Parties.GetAsync(first);
        var two = await fixture.Parties.GetAsync(second);
        Assert.Equal("10001", one.Code);
        Assert.Equal("10002", two.Code);
        Assert.True(fixture.Data.Details.ContainsKey(one.DetailAccountId));
        Assert.Equal("علی رضایی", fixture.Data.Details[one.DetailAccountId].Title);
        Assert.Equal(one.Code, fixture.Data.Details[one.DetailAccountId].Code);
    }

    [Fact]
    public async Task Create_RejectsADuplicateCode()
    {
        var fixture = new LedgerFixture();
        await fixture.Parties.CreateAsync(fixture.CompanyId, new PartyInput("500", "اول", PartyKind.Customer), LedgerFixture.User);
        var exception = await Assert.ThrowsAsync<DomainException>(() =>
            fixture.Parties.CreateAsync(fixture.CompanyId, new PartyInput("۵۰۰", "دوم", PartyKind.Customer), LedgerFixture.User));
        Assert.Equal(ErrorCodes.DetailCodeDuplicate, exception.Code);
    }

    [Theory]
    [InlineData("", ErrorCodes.PartyNameRequired)]
    [InlineData("   ", ErrorCodes.PartyNameRequired)]
    public async Task Create_RequiresAName(string name, string code)
    {
        var fixture = new LedgerFixture();
        var exception = await Assert.ThrowsAsync<DomainException>(() =>
            fixture.Parties.CreateAsync(fixture.CompanyId, new PartyInput(null, name, PartyKind.Customer), LedgerFixture.User));
        Assert.Equal(code, exception.Code);
    }

    [Fact]
    public async Task Create_ValidatesNationalIdPhoneAndCredit()
    {
        var fixture = new LedgerFixture();
        var badId = await Assert.ThrowsAsync<DomainException>(() =>
            fixture.Parties.CreateAsync(fixture.CompanyId, new PartyInput(null, "الف", PartyKind.Customer, NationalId: "1234567890"), LedgerFixture.User));
        Assert.Equal(ErrorCodes.PartyNationalIdInvalid, badId.Code);

        var badPhone = await Assert.ThrowsAsync<DomainException>(() =>
            fixture.Parties.CreateAsync(fixture.CompanyId, new PartyInput(null, "ب", PartyKind.Customer, Phone: "abc"), LedgerFixture.User));
        Assert.Equal(ErrorCodes.PartyNumberInvalid, badPhone.Code);

        var badCredit = await Assert.ThrowsAsync<DomainException>(() =>
            fixture.Parties.CreateAsync(fixture.CompanyId, new PartyInput(null, "ج", PartyKind.Customer, CreditLimit: -1m), LedgerFixture.User));
        Assert.Equal(ErrorCodes.PartyCreditInvalid, badCredit.Code);

        var good = await fixture.Parties.CreateAsync(
            fixture.CompanyId,
            new PartyInput(null, "د", PartyKind.Both, Phone: "۰۲۱-۱۲۳۴۵۶۷۸", Mobile: "09121234567", NationalId: "0499370899", CreditLimit: 5_000_000m),
            LedgerFixture.User);
        var party = await fixture.Parties.GetAsync(good);
        Assert.Equal("021-12345678", party.Phone);
        Assert.Equal("0499370899", party.NationalId);
    }

    [Fact]
    public async Task MiscParty_IsCreatedOnce_AndProtected()
    {
        var fixture = new LedgerFixture();
        var a = await fixture.Parties.EnsureMiscPartyAsync(fixture.CompanyId, LedgerFixture.User);
        var b = await fixture.Parties.EnsureMiscPartyAsync(fixture.CompanyId, LedgerFixture.User);
        Assert.Equal(a, b);

        var misc = await fixture.Parties.GetAsync(a);
        Assert.True(misc.IsMisc);
        Assert.Equal("متفرقه", misc.Name);

        var deactivate = await Assert.ThrowsAsync<DomainException>(() => fixture.Parties.SetActiveAsync(a, false, LedgerFixture.User));
        Assert.Equal(ErrorCodes.PartyMiscProtected, deactivate.Code);
        var rename = await Assert.ThrowsAsync<DomainException>(() =>
            fixture.Parties.UpdateAsync(a, new PartyInput(null, "کس دیگر", PartyKind.Customer), LedgerFixture.User));
        Assert.Equal(ErrorCodes.PartyMiscProtected, rename.Code);

        // contact details can still be edited
        await fixture.Parties.UpdateAsync(a, new PartyInput(null, "متفرقه", PartyKind.Customer, Phone: "1234"), LedgerFixture.User);
        Assert.Equal("1234", (await fixture.Parties.GetAsync(a)).Phone);
    }

    [Fact]
    public async Task Update_RenamesTheDetailAccountToo()
    {
        var fixture = new LedgerFixture();
        var id = await fixture.Parties.CreateAsync(fixture.CompanyId, new PartyInput(null, "نام قدیم", PartyKind.Customer), LedgerFixture.User);
        await fixture.Parties.UpdateAsync(id, new PartyInput(null, "نام جدید", PartyKind.Both, Address: "تهران"), LedgerFixture.User);

        var party = await fixture.Parties.GetAsync(id);
        Assert.Equal("نام جدید", party.Name);
        Assert.Equal(PartyKind.Both, party.Kind);
        Assert.Equal("نام جدید", fixture.Data.Details[party.DetailAccountId].Title);
        Assert.Equal(2, party.Version);
    }

    [Fact]
    public async Task Deactivate_DeactivatesTheDetailAccount_SoDocumentsCannotUseIt()
    {
        var fixture = new LedgerFixture();
        await fixture.OpenFiscalYearAsync();
        var chart = await fixture.BuildChartAsync();
        var id = await fixture.Parties.CreateAsync(fixture.CompanyId, new PartyInput(null, "مشتری", PartyKind.Customer), LedgerFixture.User);
        var party = await fixture.Parties.GetAsync(id);

        await fixture.Parties.SetActiveAsync(id, false, LedgerFixture.User);
        Assert.False(fixture.Data.Details[party.DetailAccountId].IsActive);

        var exception = await Assert.ThrowsAsync<DomainException>(() => fixture.Journals.CreatePostedAsync(fixture.Command(
            Day(2, 1),
            "فروش",
            new JournalLineDraft(chart.Receivable, 100m, 0m, DetailAccountId: party.DetailAccountId),
            new JournalLineDraft(chart.Sales, 0m, 100m))));
        Assert.Equal(ErrorCodes.DetailInactive, exception.Code);

        await fixture.Parties.SetActiveAsync(id, true, LedgerFixture.User);
        Assert.True(fixture.Data.Details[party.DetailAccountId].IsActive);
    }

    [Fact]
    public async Task List_ShowsBalancesAcrossAllAccounts_AndSearches()
    {
        var fixture = new LedgerFixture();
        var yearId = await fixture.OpenFiscalYearAsync();
        var chart = await fixture.BuildChartAsync();
        var customerId = await fixture.Parties.CreateAsync(fixture.CompanyId, new PartyInput(null, "كريم رضايي", PartyKind.Customer, Mobile: "09120000000"), LedgerFixture.User);
        var supplierId = await fixture.Parties.CreateAsync(fixture.CompanyId, new PartyInput(null, "شرکت پارس", PartyKind.Supplier), LedgerFixture.User);
        var customer = await fixture.Parties.GetAsync(customerId);
        var supplier = await fixture.Parties.GetAsync(supplierId);

        // customer: bought 1,000 on credit and paid 300 -> owes 700 ; supplier: we owe 400
        await fixture.Journals.CreatePostedAsync(fixture.Command(Day(2, 1), "فروش نسیه",
            new JournalLineDraft(chart.Receivable, 1_000m, 0m, DetailAccountId: customer.DetailAccountId),
            new JournalLineDraft(chart.Sales, 0m, 1_000m)));
        await fixture.Journals.CreatePostedAsync(fixture.Command(Day(2, 5), "دریافت",
            new JournalLineDraft(chart.Cash, 300m, 0m),
            new JournalLineDraft(chart.Receivable, 0m, 300m, DetailAccountId: customer.DetailAccountId)));
        await fixture.Journals.CreatePostedAsync(fixture.Command(Day(2, 6), "خرید نسیه",
            new JournalLineDraft(chart.Inventory, 400m, 0m),
            new JournalLineDraft(chart.Payable, 0m, 400m, DetailAccountId: supplier.DetailAccountId)));

        var all = await fixture.Parties.ListAsync(fixture.CompanyId, yearId);
        Assert.Equal(2, all.Count);
        Assert.Equal(700m, all.Single(item => item.Id == customerId).Balance);
        Assert.Equal(-400m, all.Single(item => item.Id == supplierId).Balance);

        // forgiving search: Arabic letters in the data, Persian letters typed
        var found = await fixture.Parties.ListAsync(fixture.CompanyId, yearId, "کریم");
        Assert.Equal(customerId, Assert.Single(found).Id);
        var byPhone = await fixture.Parties.ListAsync(fixture.CompanyId, yearId, "0912");
        Assert.Equal(customerId, Assert.Single(byPhone).Id);
        Assert.Empty(await fixture.Parties.ListAsync(fixture.CompanyId, yearId, "ناموجود"));
    }

    [Fact]
    public async Task Statement_WalksEveryAccountWithARunningBalance_AndOpeningBalance()
    {
        var fixture = new LedgerFixture();
        var yearId = await fixture.OpenFiscalYearAsync();
        var chart = await fixture.BuildChartAsync();
        var id = await fixture.Parties.CreateAsync(fixture.CompanyId, new PartyInput(null, "مشتری", PartyKind.Customer), LedgerFixture.User);
        var party = await fixture.Parties.GetAsync(id);

        await fixture.Journals.CreatePostedAsync(fixture.Command(Day(1, 10), "فروش",
            new JournalLineDraft(chart.Receivable, 1_000m, 0m, DetailAccountId: party.DetailAccountId),
            new JournalLineDraft(chart.Sales, 0m, 1_000m)));
        await fixture.Journals.CreatePostedAsync(fixture.Command(Day(2, 10), "دریافت",
            new JournalLineDraft(chart.Cash, 300m, 0m),
            new JournalLineDraft(chart.Receivable, 0m, 300m, DetailAccountId: party.DetailAccountId)));
        await fixture.Journals.CreatePostedAsync(fixture.Command(Day(3, 10), "فروش دوم",
            new JournalLineDraft(chart.Receivable, 500m, 0m, DetailAccountId: party.DetailAccountId),
            new JournalLineDraft(chart.Sales, 0m, 500m)));

        var full = await fixture.Parties.GetStatementAsync(fixture.CompanyId, yearId, id);
        Assert.Equal(0m, full.OpeningBalance);
        Assert.Equal(new[] { 1_000m, 700m, 1_200m }, full.Rows.Select(row => row.Balance).ToArray());
        Assert.Equal(1_500m, full.TotalDebit);
        Assert.Equal(300m, full.TotalCredit);
        Assert.Equal(1_200m, full.ClosingBalance);

        // from the 2nd month on: the first month becomes the opening balance
        var part = await fixture.Parties.GetStatementAsync(fixture.CompanyId, yearId, id, from: Day(2, 1));
        Assert.Equal(1_000m, part.OpeningBalance);
        Assert.Equal(2, part.Rows.Count);
        Assert.Equal(new[] { 700m, 1_200m }, part.Rows.Select(row => row.Balance).ToArray());
        Assert.Equal(1_200m, part.ClosingBalance);

        // up to the end of month 2
        var upTo = await fixture.Parties.GetStatementAsync(fixture.CompanyId, yearId, id, to: Day(2, 29));
        Assert.Equal(2, upTo.Rows.Count);
        Assert.Equal(700m, upTo.ClosingBalance);
    }

    [Fact]
    public async Task Get_UnknownParty_Throws()
    {
        var fixture = new LedgerFixture();
        var exception = await Assert.ThrowsAsync<DomainException>(() => fixture.Parties.GetAsync(Guid.NewGuid()));
        Assert.Equal(ErrorCodes.PartyNotFound, exception.Code);
    }
}
