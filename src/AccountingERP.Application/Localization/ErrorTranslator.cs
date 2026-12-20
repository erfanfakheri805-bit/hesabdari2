using AccountingERP.Domain.Common;
using AccountingERP.Shared.Finance;

namespace AccountingERP.Application.Localization;

/// <summary>What the user sees when an operation fails. Technical details never reach the user; they go to the log.</summary>
public sealed record UserFacingError(string Code, string Message, bool IsUnexpected);

public static class ErrorTranslator
{
    /// <summary>
    /// Turns any exception into a Persian message. Business-rule violations (<see cref="DomainException"/>)
    /// get a specific message; everything else gets the generic message and must be logged by the caller.
    /// </summary>
    public static UserFacingError Translate(Exception exception, CurrencyDisplayUnit? unit = null)
    {
        ArgumentNullException.ThrowIfNull(exception);
        switch (exception)
        {
            case DomainException domain:
                return new UserFacingError(domain.Code, FaMessages.Format(domain.Code, domain.Args, unit), false);
            case OperationCanceledException:
                return new UserFacingError(
                    ErrorCodes.OperationCancelled,
                    FaMessages.Format(ErrorCodes.OperationCancelled, null, unit),
                    false);
            default:
                return new UserFacingError(
                    ErrorCodes.Unexpected,
                    FaMessages.Format(ErrorCodes.Unexpected, null, unit),
                    true);
        }
    }
}
