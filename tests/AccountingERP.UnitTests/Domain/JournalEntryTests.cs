using AccountingERP.Domain.Common;
using AccountingERP.Domain.Journals;

namespace AccountingERP.UnitTests.Domain;

public class JournalEntryTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 24, 8, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Today = new(2026, 11, 24);

    private static JournalEntry NewDraft(int decimals = 0) =>
        JournalEntry.CreateDraft(
            Guid.NewGuid(),
            Guid.NewGuid(),
            Today,
            JournalEntryType.General,
            "سند آزمایشی",
            null,
            "tester",
            Now,
            decimals);

    private static JournalEntry BalancedDraft(decimal amount = 1000m)
    {
        var entry = NewDraft();
        entry.AddLine(new JournalLineDraft(Guid.NewGuid(), amount, 0m));
        entry.AddLine(new JournalLineDraft(Guid.NewGuid(), 0m, amount));
        return entry;
    }

    private static JournalEntry PostedEntry(decimal amount = 1000m)
    {
        var entry = BalancedDraft(amount);
        entry.Post(1, "tester", Now);
        return entry;
    }

    [Fact]
    public void Post_BalancedEntry_AssignsNumberAndState()
    {
        var entry = BalancedDraft();

        entry.Post(7, "tester", Now);

        Assert.Equal(DocumentState.Posted, entry.State);
        Assert.Equal(7, entry.Number);
        Assert.Equal("tester", entry.PostedBy);
        Assert.Equal(Now, entry.PostedAt);
        Assert.True(entry.IsBalanced);
    }

    [Fact]
    public void Post_UnbalancedEntry_IsRejectedAndStaysADraft()
    {
        var entry = NewDraft();
        entry.AddLine(new JournalLineDraft(Guid.NewGuid(), 1000m, 0m));
        entry.AddLine(new JournalLineDraft(Guid.NewGuid(), 0m, 900m));

        var error = Assert.Throws<DomainException>(() => entry.Post(1, "tester", Now));

        Assert.Equal(ErrorCodes.JournalUnbalanced, error.Code);
        Assert.Equal(1000m, Assert.IsType<decimal>(error.Args["debit"]));
        Assert.Equal(900m, Assert.IsType<decimal>(error.Args["credit"]));
        Assert.Equal(DocumentState.Draft, entry.State);
        Assert.Null(entry.Number);
    }

    [Fact]
    public void Post_WithFewerThanTwoLines_IsRejected()
    {
        var entry = NewDraft();
        entry.AddLine(new JournalLineDraft(Guid.NewGuid(), 1000m, 0m));

        var error = Assert.Throws<DomainException>(() => entry.Post(1, "tester", Now));

        Assert.Equal(ErrorCodes.JournalMinLines, error.Code);
    }

    [Fact]
    public void Post_Twice_IsRejected()
    {
        var entry = PostedEntry();

        var error = Assert.Throws<DomainException>(() => entry.Post(2, "tester", Now));

        Assert.Equal(ErrorCodes.JournalInvalidTransition, error.Code);
        Assert.Equal(1, entry.Number);
    }

    [Theory]
    [InlineData(100, 100, ErrorCodes.JournalLineBothSides)]
    [InlineData(0, 0, ErrorCodes.JournalLineZero)]
    [InlineData(-5, 0, ErrorCodes.JournalLineNegative)]
    [InlineData(0, -5, ErrorCodes.JournalLineNegative)]
    public void AddLine_RejectsInvalidAmounts(int debit, int credit, string expectedCode)
    {
        var entry = NewDraft();

        var error = Assert.Throws<DomainException>(
            () => entry.AddLine(new JournalLineDraft(Guid.NewGuid(), debit, credit)));

        Assert.Equal(expectedCode, error.Code);
        Assert.Equal(1, error.Args["line"]);
        Assert.Empty(entry.Lines);
    }

    [Fact]
    public void AddLine_RejectsAMissingAccount()
    {
        var error = Assert.Throws<DomainException>(
            () => NewDraft().AddLine(new JournalLineDraft(Guid.Empty, 10m, 0m)));

        Assert.Equal(ErrorCodes.JournalLineAccountRequired, error.Code);
    }

    [Fact]
    public void AddLine_EnforcesTheBaseCurrencyPrecision()
    {
        var rial = NewDraft(0);
        var twoDecimals = NewDraft(2);

        var error = Assert.Throws<DomainException>(
            () => rial.AddLine(new JournalLineDraft(Guid.NewGuid(), 10.5m, 0m)));
        Assert.Equal(ErrorCodes.JournalLinePrecision, error.Code);

        twoDecimals.AddLine(new JournalLineDraft(Guid.NewGuid(), 10.55m, 0m));
        Assert.Throws<DomainException>(
            () => twoDecimals.AddLine(new JournalLineDraft(Guid.NewGuid(), 10.555m, 0m)));
    }

    [Fact]
    public void AddLine_RejectsAmountsBeyondTheStorageRange()
    {
        var error = Assert.Throws<DomainException>(
            () => NewDraft().AddLine(new JournalLineDraft(Guid.NewGuid(), AmountStorage.MaxAbsAmount + 1m, 0m)));

        Assert.Equal(ErrorCodes.JournalAmountTooLarge, error.Code);
    }

    [Fact]
    public void Lines_AreNumberedInOrder_AndKeepDimensionsAndDetails()
    {
        var entry = NewDraft();
        var costCenter = Guid.NewGuid();
        var project = Guid.NewGuid();
        var branch = Guid.NewGuid();
        var detail = Guid.NewGuid();

        entry.AddLine(new JournalLineDraft(
            Guid.NewGuid(),
            500m,
            0m,
            DetailAccountId: detail,
            Description: "\u064A\u0643",
            CostCenterId: costCenter,
            ProjectId: project,
            BranchId: branch));
        entry.AddLine(new JournalLineDraft(Guid.NewGuid(), 0m, 500m));

        Assert.Equal(new[] { 1, 2 }, entry.Lines.Select(line => line.LineNumber).ToArray());
        Assert.Equal(detail, entry.Lines[0].DetailAccountId);
        Assert.Equal(costCenter, entry.Lines[0].CostCenterId);
        Assert.Equal(project, entry.Lines[0].ProjectId);
        Assert.Equal(branch, entry.Lines[0].BranchId);
        Assert.Equal("\u06CC\u06A9", entry.Lines[0].Description);
        Assert.All(entry.Lines, line => Assert.Equal(entry.Id, line.JournalEntryId));
    }

    [Fact]
    public void Amounts_AreStoredAsExactIntegerMinorUnits()
    {
        var entry = NewDraft(2);
        entry.AddLine(new JournalLineDraft(Guid.NewGuid(), 123456789.12m, 0m));
        entry.AddLine(new JournalLineDraft(Guid.NewGuid(), 0m, 123456789.12m));

        Assert.Equal(12345678912L, entry.Lines[0].DebitMinor);
        Assert.Equal(123456789.12m, entry.Lines[0].Debit);
        Assert.Equal(entry.TotalDebitMinor, entry.TotalCreditMinor);
    }

    [Fact]
    public void CreateDraft_RequiresADescription_AndNormalizesLetters()
    {
        var error = Assert.Throws<DomainException>(() => JournalEntry.CreateDraft(
            Guid.NewGuid(), Guid.NewGuid(), Today, JournalEntryType.General, "   ", null, "tester", Now));
        Assert.Equal(ErrorCodes.JournalDescriptionRequired, error.Code);

        var entry = JournalEntry.CreateDraft(
            Guid.NewGuid(), Guid.NewGuid(), Today, JournalEntryType.General, "\u0643\u0627\u0631", " ref ", "tester", Now);
        Assert.Equal("\u06A9\u0627\u0631", entry.Description);
        Assert.Equal("ref", entry.Reference);
    }

    [Fact]
    public void PostedEntry_CannotBeEdited()
    {
        var entry = PostedEntry();

        var addError = Assert.Throws<DomainException>(
            () => entry.AddLine(new JournalLineDraft(Guid.NewGuid(), 1m, 0m)));
        var headerError = Assert.Throws<DomainException>(() => entry.UpdateHeader(Today, "x", null));

        Assert.Equal(ErrorCodes.JournalNotEditable, addError.Code);
        Assert.Equal(ErrorCodes.JournalNotEditable, headerError.Code);
        Assert.Equal(2, entry.Lines.Count);
    }

    [Fact]
    public void Draft_HeaderCanBeUpdated()
    {
        var entry = NewDraft();
        var tomorrow = Today.AddDays(1);

        entry.UpdateHeader(tomorrow, "شرح جدید", "REF-1");

        Assert.Equal(tomorrow, entry.Date);
        Assert.Equal("شرح جدید", entry.Description);
        Assert.Equal("REF-1", entry.Reference);
    }

    [Fact]
    public void Approve_RequiresABalancedEntry_AndCanBeReturnedToDraft()
    {
        var unbalanced = NewDraft();
        unbalanced.AddLine(new JournalLineDraft(Guid.NewGuid(), 10m, 0m));
        unbalanced.AddLine(new JournalLineDraft(Guid.NewGuid(), 0m, 5m));
        Assert.Equal(
            ErrorCodes.JournalUnbalanced,
            Assert.Throws<DomainException>(() => unbalanced.Approve("manager", Now)).Code);

        var entry = BalancedDraft();
        entry.Approve("manager", Now);
        Assert.Equal(DocumentState.Approved, entry.State);
        Assert.Equal("manager", entry.ApprovedBy);

        entry.ReturnToDraft();
        Assert.Equal(DocumentState.Draft, entry.State);
        Assert.Null(entry.ApprovedBy);

        entry.Approve("manager", Now);
        entry.Post(3, "accountant", Now);
        Assert.Equal(DocumentState.Posted, entry.State);
    }

    [Fact]
    public void ApprovedEntry_CannotBeEdited()
    {
        var entry = BalancedDraft();
        entry.Approve("manager", Now);

        Assert.Throws<DomainException>(() => entry.AddLine(new JournalLineDraft(Guid.NewGuid(), 1m, 0m)));
    }

    [Fact]
    public void Cancel_Draft_RequiresAReason_AndIsTerminal()
    {
        var entry = BalancedDraft();

        Assert.Equal(
            ErrorCodes.JournalCancelReasonRequired,
            Assert.Throws<DomainException>(() => entry.Cancel("tester", " ", Now)).Code);

        entry.Cancel("tester", "ثبت اشتباه", Now);

        Assert.Equal(DocumentState.Cancelled, entry.State);
        Assert.Equal("ثبت اشتباه", entry.CancelReason);
        Assert.Throws<DomainException>(() => entry.Post(1, "tester", Now));
    }

    [Fact]
    public void Cancel_PostedEntry_IsRejected_BecauseItMustBeReversed()
    {
        var entry = PostedEntry();

        var error = Assert.Throws<DomainException>(() => entry.Cancel("tester", "reason", Now));

        Assert.Equal(ErrorCodes.JournalInvalidTransition, error.Code);
        Assert.Equal(DocumentState.Posted, entry.State);
    }

    [Fact]
    public void CreateReversal_SwapsDebitAndCredit_AndLinksBothEntries()
    {
        var original = BalancedDraft(5000m);
        original.Post(1, "tester", Now);
        var reversalYear = Guid.NewGuid();

        var reversal = original.CreateReversal(reversalYear, Today, "برگشت سند", "tester", Now);

        Assert.Equal(JournalEntryType.Reversal, reversal.Type);
        Assert.Equal(original.Id, reversal.ReversalOfId);
        Assert.Equal(reversalYear, reversal.FiscalYearId);
        Assert.Equal(DocumentState.Draft, reversal.State);
        Assert.Equal(original.Lines[0].Debit, reversal.Lines[0].Credit);
        Assert.Equal(original.Lines[1].Credit, reversal.Lines[1].Debit);
        Assert.Equal(original.Lines[0].AccountId, reversal.Lines[0].AccountId);
        Assert.True(reversal.IsBalanced);

        reversal.Post(2, "tester", Now);
        original.MarkReversed(reversal.Id);

        Assert.Equal(DocumentState.Reversed, original.State);
        Assert.Equal(reversal.Id, original.ReversedById);
    }

    [Fact]
    public void CreateReversal_CopiesDetailAndDimensions()
    {
        var detail = Guid.NewGuid();
        var costCenter = Guid.NewGuid();
        var original = NewDraft();
        original.AddLine(new JournalLineDraft(Guid.NewGuid(), 100m, 0m, DetailAccountId: detail, CostCenterId: costCenter));
        original.AddLine(new JournalLineDraft(Guid.NewGuid(), 0m, 100m));
        original.Post(1, "tester", Now);

        var reversal = original.CreateReversal(original.FiscalYearId, Today, "برگشت", "tester", Now);

        Assert.Equal(detail, reversal.Lines[0].DetailAccountId);
        Assert.Equal(costCenter, reversal.Lines[0].CostCenterId);
        Assert.Equal(100m, reversal.Lines[0].Credit);
    }

    [Fact]
    public void CreateReversal_OfADraft_IsRejected()
    {
        var error = Assert.Throws<DomainException>(
            () => BalancedDraft().CreateReversal(Guid.NewGuid(), Today, "x", "tester", Now));

        Assert.Equal(ErrorCodes.JournalOnlyPostedReversible, error.Code);
    }

    [Fact]
    public void ReversedEntry_CannotBeReversedAgain()
    {
        var original = PostedEntry();
        var reversal = original.CreateReversal(original.FiscalYearId, Today, "x", "tester", Now);
        reversal.Post(2, "tester", Now);
        original.MarkReversed(reversal.Id);

        var error = Assert.Throws<DomainException>(
            () => original.CreateReversal(original.FiscalYearId, Today, "again", "tester", Now));

        Assert.Equal(ErrorCodes.JournalOnlyPostedReversible, error.Code);
    }

    [Fact]
    public void LockedEntry_CannotBeReversedCancelledOrPostedAgain_UntilUnlocked()
    {
        var entry = PostedEntry();
        entry.Lock();

        Assert.Equal(DocumentState.Locked, entry.State);
        Assert.Equal(
            ErrorCodes.JournalLocked,
            Assert.Throws<DomainException>(() => entry.CreateReversal(Guid.NewGuid(), Today, "x", "tester", Now)).Code);
        Assert.Equal(
            ErrorCodes.JournalLocked,
            Assert.Throws<DomainException>(() => entry.Cancel("tester", "reason", Now)).Code);
        Assert.Equal(
            ErrorCodes.JournalLocked,
            Assert.Throws<DomainException>(() => entry.Post(5, "tester", Now)).Code);

        entry.Unlock();
        Assert.Equal(DocumentState.Posted, entry.State);
        Assert.Equal(1, entry.Number);
    }

    [Fact]
    public void Unlock_OnANonLockedEntry_IsRejected()
    {
        var error = Assert.Throws<DomainException>(() => PostedEntry().Unlock());

        Assert.Equal(ErrorCodes.JournalInvalidTransition, error.Code);
    }

    [Fact]
    public void Version_IncreasesWithEveryChange()
    {
        var entry = NewDraft();
        var initial = entry.Version;

        entry.AddLine(new JournalLineDraft(Guid.NewGuid(), 1m, 0m));
        entry.AddLine(new JournalLineDraft(Guid.NewGuid(), 0m, 1m));
        entry.Post(1, "tester", Now);

        Assert.Equal(initial + 3, entry.Version);
    }

    [Fact]
    public void ForeignCurrencyLine_MustMatchTheBaseAmount()
    {
        var entry = NewDraft();

        // 20 USD x 50,000 = 1,000,000 rials
        var line = entry.AddLine(new JournalLineDraft(
            Guid.NewGuid(), 1_000_000m, 0m, CurrencyCode: "usd", ForeignAmount: 20m, ExchangeRate: 50_000m));
        Assert.Equal("USD", line.CurrencyCode);
        Assert.Equal(20m, line.ForeignAmount);

        // one rial of rounding difference is tolerated
        entry.AddLine(new JournalLineDraft(
            Guid.NewGuid(), 0m, 1_000_001m, CurrencyCode: "USD", ForeignAmount: 20m, ExchangeRate: 50_000m));

        var mismatch = Assert.Throws<DomainException>(() => entry.AddLine(new JournalLineDraft(
            Guid.NewGuid(), 1_000_500m, 0m, CurrencyCode: "USD", ForeignAmount: 20m, ExchangeRate: 50_000m)));
        Assert.Equal(ErrorCodes.JournalLineForeignInvalid, mismatch.Code);
    }

    [Theory]
    [InlineData("US", 20, 50000)]
    [InlineData("USD", 0, 50000)]
    [InlineData("USD", 20, 0)]
    [InlineData("", 20, 50000)]
    [InlineData("U1D", 20, 50000)]
    public void ForeignCurrencyLine_RejectsIncompleteData(string currency, int foreignAmount, int rate)
    {
        var error = Assert.Throws<DomainException>(() => NewDraft().AddLine(new JournalLineDraft(
            Guid.NewGuid(), 1_000_000m, 0m, CurrencyCode: currency, ForeignAmount: foreignAmount, ExchangeRate: rate)));

        Assert.Equal(ErrorCodes.JournalLineForeignInvalid, error.Code);
    }

    [Fact]
    public void ForeignAmountWithoutACurrency_IsRejected()
    {
        var error = Assert.Throws<DomainException>(() => NewDraft().AddLine(new JournalLineDraft(
            Guid.NewGuid(), 1000m, 0m, ForeignAmount: 1m)));

        Assert.Equal(ErrorCodes.JournalLineForeignInvalid, error.Code);
    }
}

public class DocumentStateMachineTests
{
    [Theory]
    [InlineData(DocumentState.Draft, DocumentState.Approved, true)]
    [InlineData(DocumentState.Draft, DocumentState.Posted, true)]
    [InlineData(DocumentState.Draft, DocumentState.Cancelled, true)]
    [InlineData(DocumentState.Draft, DocumentState.Reversed, false)]
    [InlineData(DocumentState.Draft, DocumentState.Locked, false)]
    [InlineData(DocumentState.Approved, DocumentState.Draft, true)]
    [InlineData(DocumentState.Approved, DocumentState.Posted, true)]
    [InlineData(DocumentState.Approved, DocumentState.Cancelled, true)]
    [InlineData(DocumentState.Posted, DocumentState.Reversed, true)]
    [InlineData(DocumentState.Posted, DocumentState.Locked, true)]
    [InlineData(DocumentState.Posted, DocumentState.Draft, false)]
    [InlineData(DocumentState.Posted, DocumentState.Cancelled, false)]
    [InlineData(DocumentState.Locked, DocumentState.Posted, true)]
    [InlineData(DocumentState.Locked, DocumentState.Draft, false)]
    [InlineData(DocumentState.Reversed, DocumentState.Posted, false)]
    [InlineData(DocumentState.Cancelled, DocumentState.Draft, false)]
    public void OnlyDefinedTransitionsAreAllowed(DocumentState from, DocumentState to, bool allowed)
    {
        Assert.Equal(allowed, DocumentStateMachine.CanTransition(from, to));
    }

    [Theory]
    [InlineData(DocumentState.Draft, false)]
    [InlineData(DocumentState.Approved, false)]
    [InlineData(DocumentState.Cancelled, false)]
    [InlineData(DocumentState.Posted, true)]
    [InlineData(DocumentState.Reversed, true)]
    [InlineData(DocumentState.Locked, true)]
    public void OnlyPostedLikeStatesAffectTheBooks(DocumentState state, bool affectsBooks)
    {
        Assert.Equal(affectsBooks, state.AffectsBooks());
    }
}
