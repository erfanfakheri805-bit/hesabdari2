using System.Globalization;
using AccountingERP.Application.Abstractions;
using AccountingERP.Application.Auditing;
using AccountingERP.Domain.Common;
using AccountingERP.Domain.FiscalYears;
using AccountingERP.Shared.Calendar;

namespace AccountingERP.Application.FiscalYears;

public sealed class FiscalYearService
{
    private readonly IUnitOfWork _unitOfWork;
    private readonly IFiscalYearRepository _fiscalYears;
    private readonly IAuditLog _audit;
    private readonly IClock _clock;

    public FiscalYearService(
        IUnitOfWork unitOfWork,
        IFiscalYearRepository fiscalYears,
        IAuditLog audit,
        IClock clock)
    {
        _unitOfWork = unitOfWork;
        _fiscalYears = fiscalYears;
        _audit = audit;
        _clock = clock;
    }

    /// <summary>Creates a draft fiscal year of 12 Jalali months starting on <paramref name="firstDay"/>.</summary>
    public Task<Guid> CreateAsync(
        Guid companyId,
        JalaliDate firstDay,
        string user,
        CancellationToken cancellationToken = default) =>
        _unitOfWork.ExecuteAsync(async ct =>
        {
            var fiscalYear = FiscalYear.CreateStartingAt(companyId, firstDay);
            if (await _fiscalYears.OverlapsAsync(companyId, fiscalYear.StartDate, fiscalYear.EndDate, ct))
            {
                throw new DomainException(ErrorCodes.FiscalOverlap, "The fiscal year overlaps an existing one.");
            }

            await _fiscalYears.AddAsync(fiscalYear, ct);
            await _audit.AppendAsync(
                AuditFactory.Create(_clock, user, "fiscalyear.create", nameof(FiscalYear), fiscalYear.Id, null, Describe(fiscalYear)),
                ct);
            return fiscalYear.Id;
        }, cancellationToken);

    public Task OpenAsync(Guid id, string user, CancellationToken cancellationToken = default) =>
        ChangeAsync(id, user, "fiscalyear.open", fiscalYear => fiscalYear.Open(), cancellationToken);

    public Task CloseAsync(Guid id, string user, CancellationToken cancellationToken = default) =>
        ChangeAsync(id, user, "fiscalyear.close", fiscalYear => fiscalYear.Close(), cancellationToken);

    public Task ReopenAsync(Guid id, string user, CancellationToken cancellationToken = default) =>
        ChangeAsync(id, user, "fiscalyear.reopen", fiscalYear => fiscalYear.Reopen(), cancellationToken);

    public Task LockAsync(Guid id, string user, CancellationToken cancellationToken = default) =>
        ChangeAsync(id, user, "fiscalyear.lock", fiscalYear => fiscalYear.Lock(), cancellationToken);

    public Task UnlockAsync(Guid id, string user, CancellationToken cancellationToken = default) =>
        ChangeAsync(id, user, "fiscalyear.unlock", fiscalYear => fiscalYear.Unlock(), cancellationToken);

    public Task LockPeriodAsync(Guid id, int periodNumber, string user, CancellationToken cancellationToken = default) =>
        ChangeAsync(id, user, "fiscalyear.period_lock", fiscalYear => fiscalYear.LockPeriod(periodNumber), cancellationToken);

    public Task UnlockPeriodAsync(Guid id, int periodNumber, string user, CancellationToken cancellationToken = default) =>
        ChangeAsync(id, user, "fiscalyear.period_unlock", fiscalYear => fiscalYear.UnlockPeriod(periodNumber), cancellationToken);

    private async Task ChangeAsync(
        Guid id,
        string user,
        string action,
        Action<FiscalYear> change,
        CancellationToken cancellationToken)
    {
        await _unitOfWork.ExecuteAsync<bool>(async ct =>
        {
            var fiscalYear = await _fiscalYears.GetAsync(id, ct)
                ?? throw new DomainException(ErrorCodes.FiscalNotFound, "Fiscal year not found.");
            var before = Describe(fiscalYear);
            change(fiscalYear);
            await _audit.AppendAsync(
                AuditFactory.Create(_clock, user, action, nameof(FiscalYear), fiscalYear.Id, before, Describe(fiscalYear)),
                ct);
            return true;
        }, cancellationToken);
    }

    private static string Describe(FiscalYear fiscalYear)
    {
        var locked = string.Join(
            ",",
            fiscalYear.Periods
                .Where(period => period.Status == FiscalPeriodStatus.Locked)
                .Select(period => period.Number.ToString(CultureInfo.InvariantCulture)));
        return string.Create(
            CultureInfo.InvariantCulture,
            $"status={fiscalYear.Status};start={fiscalYear.StartDate:yyyy-MM-dd};end={fiscalYear.EndDate:yyyy-MM-dd};lockedPeriods=[{locked}]");
    }
}
