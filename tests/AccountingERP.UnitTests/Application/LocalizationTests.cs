using System.Reflection;
using AccountingERP.Application.Localization;
using AccountingERP.Domain.Accounts;
using AccountingERP.Domain.Common;
using AccountingERP.Domain.FiscalYears;
using AccountingERP.Domain.Journals;
using AccountingERP.Shared.Finance;

namespace AccountingERP.UnitTests.Application;

public class LocalizationTests
{
    private static IEnumerable<string> AllErrorCodes() =>
        typeof(ErrorCodes)
            .GetFields(BindingFlags.Public | BindingFlags.Static)
            .Where(field => field.IsLiteral && field.FieldType == typeof(string))
            .Select(field => (string)field.GetRawConstantValue()!);

    private static bool HasPersianLetters(string text) => text.Any(ch => ch >= '\u0600' && ch <= '\u06FF');

    private static void AssertAllLabelled<T>(Func<T, string> label)
        where T : struct, Enum
    {
        foreach (var value in Enum.GetValues<T>())
        {
            var text = label(value);
            Assert.True(HasPersianLetters(text), typeof(T).Name + "." + value + " has no Persian label");
            Assert.NotEqual(value.ToString(), text);
        }
    }

    [Fact]
    public void EveryErrorCode_HasAPersianMessage_WithoutLeakedPlaceholders()
    {
        foreach (var code in AllErrorCodes())
        {
            Assert.True(FaMessages.Has(code), "Missing Persian message for " + code);
            var text = FaMessages.Format(code);
            Assert.True(HasPersianLetters(text), code);
            Assert.DoesNotContain("{", text);
            Assert.DoesNotContain("}", text);
        }
    }

    [Fact]
    public void ThereAreNoMessagesForUnknownCodes()
    {
        Assert.Empty(FaMessages.Codes.Except(AllErrorCodes()));
    }

    [Fact]
    public void EveryEnumValue_HasAPersianLabel()
    {
        AssertAllLabelled<DocumentState>(FaLabels.Of);
        AssertAllLabelled<JournalEntryType>(FaLabels.Of);
        AssertAllLabelled<AccountLevel>(FaLabels.Of);
        AssertAllLabelled<AccountNature>(FaLabels.Of);
        AssertAllLabelled<BalanceSide>(FaLabels.Of);
        AssertAllLabelled<FiscalYearStatus>(FaLabels.Of);
        AssertAllLabelled<FiscalPeriodStatus>(FaLabels.Of);
    }

    [Fact]
    public void DomainErrors_AreTranslatedWithPersianDigitsAndSeparators()
    {
        var error = new DomainException(
            ErrorCodes.JournalUnbalanced,
            "technical text",
            ("debit", 1000m),
            ("credit", 900m));

        var result = ErrorTranslator.Translate(error);

        Assert.False(result.IsUnexpected);
        Assert.Equal(ErrorCodes.JournalUnbalanced, result.Code);
        Assert.Contains("\u06F1\u066C\u06F0\u06F0\u06F0", result.Message);
        Assert.Contains("\u06F9\u06F0\u06F0", result.Message);
        Assert.DoesNotContain("technical", result.Message);
    }

    [Fact]
    public void Amounts_FollowTheConfiguredDisplayUnit()
    {
        var error = new DomainException(ErrorCodes.JournalUnbalanced, "x", ("debit", 1000m), ("credit", 900m));

        var toman = ErrorTranslator.Translate(error, CurrencyDisplayUnit.Toman).Message;

        Assert.Contains("\u06F1\u06F0\u06F0", toman);
        Assert.DoesNotContain("\u06F1\u066C\u06F0\u06F0\u06F0", toman);
    }

    [Fact]
    public void Dates_AreShownInTheJalaliCalendar()
    {
        var error = new DomainException(ErrorCodes.FiscalNoYearForDate, "x", ("date", new DateOnly(2026, 11, 24)));

        var message = ErrorTranslator.Translate(error).Message;

        Assert.Contains("\u06F1\u06F4\u06F0\u06F5/\u06F0\u06F9/\u06F0\u06F3", message);
    }

    [Fact]
    public void States_AreShownWithTheirPersianNames()
    {
        var error = new DomainException(
            ErrorCodes.JournalInvalidTransition,
            "x",
            ("from", DocumentState.Posted),
            ("to", DocumentState.Draft));

        var message = ErrorTranslator.Translate(error).Message;

        Assert.Contains(FaLabels.Of(DocumentState.Posted), message);
        Assert.Contains(FaLabels.Of(DocumentState.Draft), message);
    }

    [Fact]
    public void UnexpectedErrors_NeverLeakTechnicalDetails()
    {
        var result = ErrorTranslator.Translate(new InvalidOperationException("secret path C:\\data\\accounting.db"));

        Assert.True(result.IsUnexpected);
        Assert.Equal(ErrorCodes.Unexpected, result.Code);
        Assert.DoesNotContain("secret", result.Message);
        Assert.DoesNotContain("accounting.db", result.Message);
        Assert.True(HasPersianLetters(result.Message));
    }

    [Fact]
    public void Cancellation_HasItsOwnMessage()
    {
        var result = ErrorTranslator.Translate(new OperationCanceledException());

        Assert.False(result.IsUnexpected);
        Assert.Equal(ErrorCodes.OperationCancelled, result.Code);
    }

    [Fact]
    public void UnknownCodes_FallBackToTheGenericMessage()
    {
        Assert.Equal(FaMessages.Format(ErrorCodes.Unexpected), FaMessages.Format("no.such.code"));
    }
}
