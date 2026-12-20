using AccountingERP.Domain.Accounts;
using AccountingERP.Domain.Common;
using AccountingERP.UnitTests.TestSupport;

namespace AccountingERP.UnitTests.Application;

public class ChartOfAccountsServiceTests
{
    [Fact]
    public async Task DuplicateCodes_AreRejected_EvenWhenTypedWithPersianDigits()
    {
        var ledger = new LedgerFixture();
        var group = await ledger.Chart.CreateGroupAsync(ledger.CompanyId, "1", "دارایی\u200Cها", AccountNature.Asset, LedgerFixture.User);
        await ledger.Chart.CreateChildAsync(group, "11", "کل", LedgerFixture.User);

        var error = await Assert.ThrowsAsync<DomainException>(
            () => ledger.Chart.CreateChildAsync(group, "\u06F1\u06F1", "کل تکراری", LedgerFixture.User));

        Assert.Equal(ErrorCodes.AccountCodeDuplicate, error.Code);
        Assert.Equal("11", error.Args["code"]);
        Assert.Equal(2, ledger.Data.Accounts.Count);
    }

    [Fact]
    public async Task SameCode_IsAllowedInADifferentCompany()
    {
        var ledger = new LedgerFixture();
        await ledger.Chart.CreateGroupAsync(ledger.CompanyId, "1", "دارایی\u200Cها", AccountNature.Asset, LedgerFixture.User);

        var other = await ledger.Chart.CreateGroupAsync(Guid.NewGuid(), "1", "دارایی\u200Cها", AccountNature.Asset, LedgerFixture.User);

        Assert.Equal(2, ledger.Data.Accounts.Count);
        Assert.NotEqual(ledger.CompanyId, ledger.Data.Accounts[other].CompanyId);
    }

    [Fact]
    public async Task ChildUnderASubsidiaryAccount_IsRejected()
    {
        var ledger = new LedgerFixture();
        var chart = await ledger.BuildChartAsync();

        var error = await Assert.ThrowsAsync<DomainException>(
            () => ledger.Chart.CreateChildAsync(chart.Cash, "110101", "زیرمعین", LedgerFixture.User));

        Assert.Equal(ErrorCodes.AccountParentInvalid, error.Code);
    }

    [Fact]
    public async Task UnknownParent_IsRejected()
    {
        var ledger = new LedgerFixture();

        var error = await Assert.ThrowsAsync<DomainException>(
            () => ledger.Chart.CreateChildAsync(Guid.NewGuid(), "11", "کل", LedgerFixture.User));

        Assert.Equal(ErrorCodes.AccountNotFound, error.Code);
    }

    [Fact]
    public async Task DetailAccounts_HaveUniqueCodesPerCompany()
    {
        var ledger = new LedgerFixture();
        await ledger.Chart.CreateDetailAsync(ledger.CompanyId, "10001", "مشتری اول", LedgerFixture.User);

        var error = await Assert.ThrowsAsync<DomainException>(
            () => ledger.Chart.CreateDetailAsync(ledger.CompanyId, "10001", "مشتری دوم", LedgerFixture.User));

        Assert.Equal(ErrorCodes.DetailCodeDuplicate, error.Code);
    }

    [Fact]
    public async Task Activation_IsAudited()
    {
        var ledger = new LedgerFixture();
        var chart = await ledger.BuildChartAsync();

        await ledger.Chart.SetActiveAsync(chart.Cash, false, "admin");

        var record = ledger.Data.Audit.Last();
        Assert.Equal("account.deactivate", record.Action);
        Assert.Equal("admin", record.User);
        Assert.Contains("active=True", record.OldValue);
        Assert.Contains("active=False", record.NewValue);
        Assert.False(ledger.Data.Accounts[chart.Cash].IsActive);
    }

    [Fact]
    public async Task UnknownAccount_CannotBeDeactivated()
    {
        var ledger = new LedgerFixture();

        var error = await Assert.ThrowsAsync<DomainException>(
            () => ledger.Chart.SetActiveAsync(Guid.NewGuid(), false, LedgerFixture.User));

        Assert.Equal(ErrorCodes.AccountNotFound, error.Code);
    }
}

public class FiscalYearServiceTests
{
    [Fact]
    public async Task Create_RejectsAnOverlappingYear_ButAllowsTheNextOne()
    {
        var ledger = new LedgerFixture();
        await ledger.OpenFiscalYearAsync(1405);

        var overlap = await Assert.ThrowsAsync<DomainException>(
            () => ledger.FiscalYears.CreateAsync(
                ledger.CompanyId, new AccountingERP.Shared.Calendar.JalaliDate(1405, 7, 1), LedgerFixture.User));
        var next = await ledger.FiscalYears.CreateAsync(
            ledger.CompanyId, new AccountingERP.Shared.Calendar.JalaliDate(1406, 1, 1), LedgerFixture.User);

        Assert.Equal(ErrorCodes.FiscalOverlap, overlap.Code);
        Assert.Equal(2, ledger.Data.FiscalYears.Count);
        Assert.Equal(AccountingERP.Domain.FiscalYears.FiscalYearStatus.Draft, ledger.Data.FiscalYears[next].Status);
    }

    [Fact]
    public async Task StatusChanges_AreAuditedWithOldAndNewValues()
    {
        var ledger = new LedgerFixture();
        var id = await ledger.OpenFiscalYearAsync();

        await ledger.FiscalYears.CloseAsync(id, "admin");

        var record = ledger.Data.Audit.Last();
        Assert.Equal("fiscalyear.close", record.Action);
        Assert.Contains("status=Open", record.OldValue);
        Assert.Contains("status=Closed", record.NewValue);
    }

    [Fact]
    public async Task InvalidStatusChange_IsRejected()
    {
        var ledger = new LedgerFixture();
        var id = await ledger.FiscalYears.CreateAsync(
            ledger.CompanyId, new AccountingERP.Shared.Calendar.JalaliDate(1405, 1, 1), LedgerFixture.User);

        var error = await Assert.ThrowsAsync<DomainException>(() => ledger.FiscalYears.CloseAsync(id, LedgerFixture.User));

        Assert.Equal(ErrorCodes.FiscalInvalidTransition, error.Code);
    }

    [Fact]
    public async Task UnknownFiscalYear_IsRejected()
    {
        var ledger = new LedgerFixture();

        var error = await Assert.ThrowsAsync<DomainException>(
            () => ledger.FiscalYears.OpenAsync(Guid.NewGuid(), LedgerFixture.User));

        Assert.Equal(ErrorCodes.FiscalNotFound, error.Code);
    }
}
