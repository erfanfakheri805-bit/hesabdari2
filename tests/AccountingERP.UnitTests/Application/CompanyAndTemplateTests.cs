using AccountingERP.Application.Companies;
using AccountingERP.Application.Journals;
using AccountingERP.Domain.Accounts;
using AccountingERP.Domain.Common;
using AccountingERP.Domain.FiscalYears;
using AccountingERP.Domain.Journals;
using AccountingERP.UnitTests.TestSupport;

namespace AccountingERP.UnitTests.Application;

public class ChartTemplatesTests
{
    private static IReadOnlyList<ChartTemplateAccount> Template => ChartTemplates.SmallBusiness;

    [Fact]
    public void Codes_AreUnique()
    {
        Assert.Equal(Template.Count, Template.Select(account => account.Code).Distinct().Count());
    }

    [Fact]
    public void Parents_ExistAndComeBeforeTheirChildren()
    {
        var seen = new HashSet<string>();
        foreach (var account in Template)
        {
            if (account.ParentCode is not null)
            {
                Assert.True(seen.Contains(account.ParentCode), account.Code + " comes before its parent " + account.ParentCode);
            }

            seen.Add(account.Code);
        }
    }

    [Fact]
    public void Levels_FollowTheCodeLength()
    {
        foreach (var account in Template)
        {
            switch (account.Code.Length)
            {
                case 1:
                    Assert.Null(account.ParentCode);
                    Assert.NotNull(account.Nature);
                    break;
                case 2:
                    Assert.NotNull(account.ParentCode);
                    Assert.Equal(1, account.ParentCode!.Length);
                    Assert.StartsWith(account.ParentCode, account.Code);
                    break;
                case 4:
                    Assert.NotNull(account.ParentCode);
                    Assert.Equal(2, account.ParentCode!.Length);
                    Assert.StartsWith(account.ParentCode, account.Code);
                    break;
                default:
                    Assert.Fail("Unexpected code length: " + account.Code);
                    break;
            }
        }
    }

    [Fact]
    public void ADetailAccount_IsOnlyRequiredOnSubsidiaryAccounts()
    {
        Assert.All(Template.Where(account => account.RequiresDetail), account => Assert.Equal(4, account.Code.Length));
    }

    [Fact]
    public void Titles_ArePersian_WithoutArabicLetterVariants()
    {
        foreach (var account in Template)
        {
            Assert.True(account.Title.Any(ch => ch >= '\u0600' && ch <= '\u06FF'), account.Code);
            Assert.DoesNotContain('\u064A', account.Title);
            Assert.DoesNotContain('\u0643', account.Title);
        }
    }

    [Fact]
    public void ContainsTheAccountsOtherFeaturesRelyOn()
    {
        var codes = Template.ToDictionary(account => account.Code);
        foreach (var code in new[] { "1101", "1102", "1201", "3101", "5101", "6101", "7101" })
        {
            Assert.True(codes.ContainsKey(code), code);
        }

        Assert.True(codes["1201"].RequiresDetail);
        Assert.True(codes["3101"].RequiresDetail);
        Assert.Equal(BalanceSide.Credit, codes["2104"].NormalBalance);
        Assert.Equal(BalanceSide.Debit, codes["6103"].NormalBalance);
    }
}

public class CompanyServiceTests
{
    [Fact]
    public async Task GetCurrent_BeforeSetup_IsNull()
    {
        var ledger = new LedgerFixture();

        Assert.Null(await ledger.Companies.GetCurrentAsync());
    }

    [Fact]
    public async Task Create_BuildsTheCompany_AnOpenFiscalYear_AndTheStandardChart()
    {
        var ledger = new LedgerFixture();

        var context = await ledger.Companies.CreateAsync("  شرکت نمونه  ", 1405, LedgerFixture.User);

        Assert.Equal("شرکت نمونه", context.CompanyName);
        Assert.Equal(FiscalYearStatus.Open, context.FiscalYearStatus);
        Assert.Equal(new DateOnly(2026, 3, 21), context.FiscalYearStart);
        Assert.Equal(new DateOnly(2027, 3, 20), context.FiscalYearEnd);
        Assert.Equal(ChartTemplates.SmallBusiness.Count, ledger.Data.Accounts.Count);
        Assert.All(ledger.Data.Accounts.Values, account => Assert.Equal(context.CompanyId, account.CompanyId));
        Assert.Contains(ledger.Data.Audit, record => record.Action == "company.setup");
        Assert.Equal(context, await ledger.Companies.GetCurrentAsync());
    }

    [Fact]
    public async Task Create_RefusesASecondCompany()
    {
        var ledger = new LedgerFixture();
        await ledger.Companies.CreateAsync("اول", 1405, LedgerFixture.User);

        var error = await Assert.ThrowsAsync<DomainException>(
            () => ledger.Companies.CreateAsync("دوم", 1405, LedgerFixture.User));

        Assert.Equal(ErrorCodes.CompanyAlreadyExists, error.Code);
        Assert.Single(ledger.Data.Companies);
    }

    [Theory]
    [InlineData(1379)]
    [InlineData(1501)]
    [InlineData(0)]
    public async Task Create_RejectsAYearOutsideTheSupportedRange(int year)
    {
        var ledger = new LedgerFixture();

        var error = await Assert.ThrowsAsync<DomainException>(
            () => ledger.Companies.CreateAsync("شرکت", year, LedgerFixture.User));

        Assert.Equal(ErrorCodes.SetupYearInvalid, error.Code);
        Assert.Empty(ledger.Data.Companies);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task Create_RequiresAName(string name)
    {
        var ledger = new LedgerFixture();

        var error = await Assert.ThrowsAsync<DomainException>(
            () => ledger.Companies.CreateAsync(name, 1405, LedgerFixture.User));

        Assert.Equal(ErrorCodes.CompanyNameInvalid, error.Code);
    }

    [Fact]
    public async Task TheStandardChart_CanBePostedToImmediately()
    {
        var ledger = new LedgerFixture();
        var context = await ledger.Companies.CreateAsync("شرکت نمونه", 1405, LedgerFixture.User);
        var accounts = (await ledger.Chart.ListAccountsAsync(context.CompanyId)).ToDictionary(account => account.Code);
        var date = new DateOnly(2026, 11, 24);

        var (id, number) = await ledger.Journals.CreatePostedAsync(ledger.Command(
            date,
            "سرمایه اولیه",
            new JournalLineDraft(accounts["1101"].Id, 5_000_000m, 0m),
            new JournalLineDraft(accounts["5101"].Id, 0m, 5_000_000m)) with { CompanyId = context.CompanyId });

        Assert.Equal(1, number);
        Assert.Equal(DocumentState.Posted, ledger.Data.Journals[id].State);
        var report = await ledger.Reports.GetTrialBalanceAsync(context.CompanyId, context.FiscalYearId);
        Assert.True(report.IsBalanced);
        Assert.Equal(5_000_000m, report.TotalDebit);
    }

    [Fact]
    public async Task ReceivablesInTheStandardChart_NeedADetailAccount()
    {
        var ledger = new LedgerFixture();
        var context = await ledger.Companies.CreateAsync("شرکت نمونه", 1405, LedgerFixture.User);
        var accounts = (await ledger.Chart.ListAccountsAsync(context.CompanyId)).ToDictionary(account => account.Code);

        var error = await Assert.ThrowsAsync<DomainException>(() => ledger.Journals.CreatePostedAsync(ledger.Command(
            new DateOnly(2026, 11, 24),
            "فروش",
            new JournalLineDraft(accounts["1201"].Id, 100m, 0m),
            new JournalLineDraft(accounts["6101"].Id, 0m, 100m)) with { CompanyId = context.CompanyId }));

        Assert.Equal(ErrorCodes.AccountDetailRequired, error.Code);
        Assert.Empty(ledger.Data.Journals);
    }
}
