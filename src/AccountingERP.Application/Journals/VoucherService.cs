using AccountingERP.Domain.Common;
using AccountingERP.Domain.Journals;

namespace AccountingERP.Application.Journals;

public enum VoucherKind
{
    Receipt = 1,
    Payment = 2
}

public sealed record VoucherCommand(
    Guid CompanyId,
    VoucherKind Kind,
    DateOnly Date,
    Guid CashOrBankAccountId,
    Guid CounterAccountId,
    Guid? CounterDetailAccountId,
    decimal Amount,
    string Description,
    string User);

/// <summary>
/// Quick receipt and payment vouchers. A receipt debits cash/bank and credits the counter account;
/// a payment debits the counter account and credits cash/bank. The entry is created and posted in one transaction.
/// </summary>
public sealed class VoucherService
{
    private readonly JournalService _journals;

    public VoucherService(JournalService journals)
    {
        _journals = journals;
    }

    public async Task<(Guid Id, long Number)> CreateAsync(VoucherCommand command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (command.Amount <= 0m)
        {
            throw new DomainException(ErrorCodes.VoucherAmountInvalid, "The amount must be greater than zero.");
        }

        var amount = command.Amount;
        JournalLineDraft[] lines;
        if (command.Kind == VoucherKind.Receipt)
        {
            lines = new[]
            {
                new JournalLineDraft(command.CashOrBankAccountId, amount, 0m),
                new JournalLineDraft(command.CounterAccountId, 0m, amount, command.CounterDetailAccountId)
            };
        }
        else
        {
            lines = new[]
            {
                new JournalLineDraft(command.CounterAccountId, amount, 0m, command.CounterDetailAccountId),
                new JournalLineDraft(command.CashOrBankAccountId, 0m, amount)
            };
        }

        return await _journals.CreatePostedAsync(
            new CreateJournalCommand(
                command.CompanyId,
                command.Date,
                JournalEntryType.General,
                command.Description,
                null,
                lines,
                command.User),
            cancellationToken);
    }
}
