using System.Globalization;
using AccountingERP.Application.Abstractions;
using AccountingERP.Application.Auditing;
using AccountingERP.Domain.Accounts;
using AccountingERP.Domain.Common;
using AccountingERP.Domain.Companies;
using AccountingERP.Domain.FiscalYears;

namespace AccountingERP.Application.Companies;

/// <summary>The company and fiscal year the user is working in.</summary>
public sealed record CurrentContext(
    Guid CompanyId,
    string CompanyName,
    Guid FiscalYearId,
    string FiscalYearTitle,
    DateOnly FiscalYearStart,
    DateOnly FiscalYearEnd,
    FiscalYearStatus FiscalYearStatus);

public sealed class CompanyService
{
    public const int FirstSupportedYear = 1380;
    public const int LastSupportedYear = 1500;

    private readonly IUnitOfWork _unitOfWork;
    private readonly ICompanyRepository _companies;
    private readonly IFiscalYearRepository _fiscalYears;
    private readonly IAccountRepository _accounts;
    private readonly IAuditLog _audit;
    private readonly IClock _clock;

    public CompanyService(
        IUnitOfWork unitOfWork,
        ICompanyRepository companies,
        IFiscalYearRepository fiscalYears,
        IAccountRepository accounts,
        IAuditLog audit,
        IClock clock)
    {
        _unitOfWork = unitOfWork;
        _companies = companies;
        _fiscalYears = fiscalYears;
        _accounts = accounts;
        _audit = audit;
        _clock = clock;
    }

    /// <summary>The company of this database with its open (or latest) fiscal year, or null before the first setup.</summary>
    public async Task<CurrentContext?> GetCurrentAsync(CancellationToken cancellationToken = default)
    {
        var company = await _companies.GetFirstAsync(cancellationToken);
        if (company is null)
        {
            return null;
        }

        var years = await _fiscalYears.ListByCompanyAsync(company.Id, cancellationToken);
        var year = years.FirstOrDefault(candidate => candidate.Status == FiscalYearStatus.Open)
            ?? years.OrderByDescending(candidate => candidate.StartDate).FirstOrDefault()
            ?? throw new DomainException(ErrorCodes.FiscalNotFound, "The company has no fiscal year.");
        return ToContext(company, year);
    }

    /// <summary>First-run setup: the company, an open fiscal year and the standard chart of accounts, all in one transaction.</summary>
    public Task<CurrentContext> CreateAsync(
        string name,
        int jalaliYear,
        string user,
        CancellationToken cancellationToken = default) =>
        _unitOfWork.ExecuteAsync(async ct =>
        {
            if (jalaliYear < FirstSupportedYear || jalaliYear > LastSupportedYear)
            {
                throw new DomainException(
                    ErrorCodes.SetupYearInvalid,
                    "The fiscal year is outside the supported range.",
                    ("min", FirstSupportedYear),
                    ("max", LastSupportedYear));
            }

            if (await _companies.AnyAsync(ct))
            {
                throw new DomainException(ErrorCodes.CompanyAlreadyExists, "This database already has a company.");
            }

            var company = Company.Create(name, _clock.UtcNow);
            var year = FiscalYear.CreateForJalaliYear(company.Id, jalaliYear);
            year.Open();
            await _companies.AddAsync(company, ct);
            await _fiscalYears.AddAsync(year, ct);

            var created = new Dictionary<string, Account>(StringComparer.Ordinal);
            foreach (var item in ChartTemplates.SmallBusiness)
            {
                var account = item.ParentCode is null
                    ? Account.CreateGroup(company.Id, item.Code, item.Title, item.Nature!.Value)
                    : Account.CreateChild(created[item.ParentCode], item.Code, item.Title, item.NormalBalance, item.RequiresDetail);
                created[item.Code] = account;
                await _accounts.AddAsync(account, ct);
            }

            await _audit.AppendAsync(
                AuditFactory.Create(
                    _clock,
                    user,
                    "company.setup",
                    nameof(Company),
                    company.Id,
                    null,
                    string.Create(CultureInfo.InvariantCulture, $"name={company.Name};fiscalYear={year.Title};accounts={created.Count}")),
                ct);
            return ToContext(company, year);
        }, cancellationToken);

    private static CurrentContext ToContext(Company company, FiscalYear year) =>
        new(company.Id, company.Name, year.Id, year.Title, year.StartDate, year.EndDate, year.Status);
}
