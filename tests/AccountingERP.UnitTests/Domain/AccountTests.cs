using AccountingERP.Domain.Accounts;
using AccountingERP.Domain.Common;

namespace AccountingERP.UnitTests.Domain;

public class AccountTests
{
    private static readonly Guid CompanyId = Guid.NewGuid();

    private static Account Group(string code = "1", AccountNature nature = AccountNature.Asset) =>
        Account.CreateGroup(CompanyId, code, "دارایی\u200Cها", nature);

    [Fact]
    public void Hierarchy_IsGroupThenGeneralThenSubsidiary_AndOnlySubsidiaryIsPostable()
    {
        var group = Group();
        var general = Account.CreateChild(group, "11", "دارایی\u200Cهای جاری");
        var subsidiary = Account.CreateChild(general, "1101", "صندوق");

        Assert.Equal(AccountLevel.Group, group.Level);
        Assert.Equal(AccountLevel.General, general.Level);
        Assert.Equal(AccountLevel.Subsidiary, subsidiary.Level);
        Assert.Equal(group.Id, general.ParentId);
        Assert.Equal(general.Id, subsidiary.ParentId);
        Assert.False(group.IsPostable);
        Assert.False(general.IsPostable);
        Assert.True(subsidiary.IsPostable);
        Assert.All(new[] { group, general, subsidiary }, account => Assert.Equal(CompanyId, account.CompanyId));
    }

    [Fact]
    public void Children_InheritNatureAndNormalBalance()
    {
        var liabilities = Group("2", AccountNature.Liability);
        var general = Account.CreateChild(liabilities, "21", "بدهی\u200Cهای جاری");

        Assert.Equal(AccountNature.Liability, general.Nature);
        Assert.Equal(BalanceSide.Credit, general.NormalBalance);
    }

    [Fact]
    public void ContraAccount_CanOverrideTheNormalBalance()
    {
        var assets = Group();
        var general = Account.CreateChild(assets, "12", "دارایی\u200Cهای غیرجاری");
        var accumulatedDepreciation = Account.CreateChild(general, "1201", "استهلاک انباشته", BalanceSide.Credit);

        Assert.Equal(AccountNature.Asset, accumulatedDepreciation.Nature);
        Assert.Equal(BalanceSide.Credit, accumulatedDepreciation.NormalBalance);
    }

    [Theory]
    [InlineData(AccountNature.Asset, BalanceSide.Debit)]
    [InlineData(AccountNature.Expense, BalanceSide.Debit)]
    [InlineData(AccountNature.Memorandum, BalanceSide.Debit)]
    [InlineData(AccountNature.Liability, BalanceSide.Credit)]
    [InlineData(AccountNature.Equity, BalanceSide.Credit)]
    [InlineData(AccountNature.Revenue, BalanceSide.Credit)]
    public void NormalBalance_DefaultsFromTheNature(AccountNature nature, BalanceSide expected)
    {
        Assert.Equal(expected, Account.DefaultNormalBalance(nature));
        Assert.Equal(expected, Group("9", nature).NormalBalance);
    }

    [Fact]
    public void SubsidiaryAccounts_CannotHaveChildren()
    {
        var subsidiary = Account.CreateChild(Account.CreateChild(Group(), "11", "کل"), "1101", "معین");

        var error = Assert.Throws<DomainException>(() => Account.CreateChild(subsidiary, "110101", "زیر معین"));

        Assert.Equal(ErrorCodes.AccountParentInvalid, error.Code);
    }

    [Fact]
    public void InactiveParent_CannotReceiveChildren()
    {
        var group = Group();
        group.SetActive(false);

        var error = Assert.Throws<DomainException>(() => Account.CreateChild(group, "11", "کل"));

        Assert.Equal(ErrorCodes.AccountInactive, error.Code);
    }

    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    [InlineData("11A")]
    [InlineData("11-01")]
    [InlineData("123456789012345678901")]
    public void InvalidCodes_AreRejected(string code)
    {
        var error = Assert.Throws<DomainException>(() => Account.CreateGroup(CompanyId, code, "عنوان", AccountNature.Asset));

        Assert.Equal(ErrorCodes.AccountCodeInvalid, error.Code);
    }

    [Fact]
    public void Codes_AreNormalizedToAsciiDigits()
    {
        var account = Account.CreateGroup(CompanyId, " \u06F1\u06F1\u06F0\u06F1 ", "عنوان", AccountNature.Asset);

        Assert.Equal("1101", account.Code);
    }

    [Fact]
    public void Titles_AreRequiredAndNormalized()
    {
        var error = Assert.Throws<DomainException>(
            () => Account.CreateGroup(CompanyId, "1", "  ", AccountNature.Asset));
        Assert.Equal(ErrorCodes.AccountTitleRequired, error.Code);

        var account = Account.CreateGroup(CompanyId, "1", "\u0643\u0627\u0644\u0627\u064A", AccountNature.Asset);
        Assert.Equal("\u06A9\u0627\u0644\u0627\u06CC", account.Title);

        account.Rename("\u064A\u0643");
        Assert.Equal("\u06CC\u06A9", account.Title);
    }

    [Fact]
    public void RequiresDetail_IsOnlyValidOnSubsidiaryAccounts()
    {
        var group = Group();
        var general = Account.CreateChild(group, "11", "کل");

        Assert.Equal(
            ErrorCodes.AccountDetailFlagInvalid,
            Assert.Throws<DomainException>(() => Account.CreateChild(group, "12", "کل دوم", requiresDetail: true)).Code);
        Assert.Equal(
            ErrorCodes.AccountDetailFlagInvalid,
            Assert.Throws<DomainException>(() => general.SetRequiresDetail(true)).Code);

        var subsidiary = Account.CreateChild(general, "1101", "معین", requiresDetail: true);
        Assert.True(subsidiary.RequiresDetail);
        subsidiary.SetRequiresDetail(false);
        Assert.False(subsidiary.RequiresDetail);
    }

    [Fact]
    public void ForeignCurrencyAccounts_KeepAnUpperCaseCurrencyCode()
    {
        var general = Account.CreateChild(Group(), "11", "کل");

        var account = Account.CreateChild(general, "1102", "بانک ارزی", currencyCode: " usd ");

        Assert.Equal("USD", account.CurrencyCode);
    }

    [Fact]
    public void DetailAccount_NormalizesCodeAndTitle_AndCanBeDeactivated()
    {
        var detail = DetailAccount.Create(CompanyId, "\u06F1\u06F0\u06F0\u06F0\u06F1", "\u0639\u0644\u064A");

        Assert.Equal("10001", detail.Code);
        Assert.Equal("\u0639\u0644\u06CC", detail.Title);
        Assert.True(detail.IsActive);

        detail.SetActive(false);
        Assert.False(detail.IsActive);
        Assert.Equal(
            ErrorCodes.AccountCodeInvalid,
            Assert.Throws<DomainException>(() => DetailAccount.Create(CompanyId, "A1", "x")).Code);
    }
}
