using System.Globalization;
using AccountingERP.Application.Abstractions;
using AccountingERP.Application.Auditing;
using AccountingERP.Domain.Common;
using AccountingERP.Domain.Settings;
using AccountingERP.Shared.Persian;

namespace AccountingERP.Application.Settings;

public static class SettingKeys
{
    public const string VatRate = "vat.rate";
    public const string AllowNegativeStock = "stock.allow_negative";
    public const string Address = "company.address";
    public const string Phone = "company.phone";
    public const string EconomicCode = "company.economic_code";
    public const string NationalId = "company.national_id";
    public const string PostalCode = "company.postal_code";
    public const string InvoiceFooter = "invoice.footer";
}

/// <summary>The business settings of one company. The VAT rate is a setting because the rate changes by law and must never be hard-coded.</summary>
public sealed record BusinessSettings(
    decimal VatRatePercent,
    bool AllowNegativeStock,
    string? Address,
    string? Phone,
    string? EconomicCode,
    string? NationalId,
    string? PostalCode,
    string? InvoiceFooter)
{
    /// <summary>The rate of the permanent VAT law (10 percent). Check the rate in force each year and change it in the settings.</summary>
    public const decimal DefaultVatRatePercent = 10m;

    public static BusinessSettings Default { get; } = new(DefaultVatRatePercent, false, null, null, null, null, null, null);
}

public sealed class SettingsService
{
    private readonly IUnitOfWork _unitOfWork;
    private readonly ISettingsRepository _settings;
    private readonly IAuditLog _audit;
    private readonly IClock _clock;

    public SettingsService(IUnitOfWork unitOfWork, ISettingsRepository settings, IAuditLog audit, IClock clock)
    {
        _unitOfWork = unitOfWork;
        _settings = settings;
        _audit = audit;
        _clock = clock;
    }

    public async Task<BusinessSettings> GetAsync(Guid companyId, CancellationToken cancellationToken = default)
    {
        var all = await _settings.GetAllAsync(companyId, cancellationToken);
        return Read(all);
    }

    public Task SaveAsync(Guid companyId, BusinessSettings settings, string user, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(settings);
        if (settings.VatRatePercent < 0m || settings.VatRatePercent > 100m || decimal.Round(settings.VatRatePercent, 2) != settings.VatRatePercent)
        {
            throw new DomainException(ErrorCodes.SettingsVatInvalid, "The VAT rate must be between 0 and 100.");
        }

        return _unitOfWork.ExecuteAsync<bool>(async ct =>
        {
            var all = await _settings.GetAllAsync(companyId, ct);
            var before = string.Join(";", all.Values.OrderBy(s => s.Key, StringComparer.Ordinal).Select(s => s.Key + "=" + s.Value));

            async Task Put(string key, string value)
            {
                if (all.TryGetValue(key, out var existing))
                {
                    if (existing.Value != value)
                    {
                        existing.Change(value);
                    }
                }
                else
                {
                    await _settings.AddAsync(CompanySetting.Create(companyId, key, value), ct);
                }
            }

            await Put(SettingKeys.VatRate, settings.VatRatePercent.ToString("0.##", CultureInfo.InvariantCulture));
            await Put(SettingKeys.AllowNegativeStock, settings.AllowNegativeStock ? "1" : "0");
            await Put(SettingKeys.Address, Clean(settings.Address, 500));
            await Put(SettingKeys.Phone, Clean(settings.Phone, 60));
            await Put(SettingKeys.EconomicCode, Clean(PersianText.ToLatinDigits(settings.EconomicCode), 30));
            await Put(SettingKeys.NationalId, Clean(PersianText.ToLatinDigits(settings.NationalId), 30));
            await Put(SettingKeys.PostalCode, Clean(PersianText.ToLatinDigits(settings.PostalCode), 30));
            await Put(SettingKeys.InvoiceFooter, Clean(settings.InvoiceFooter, 500));

            await _audit.AppendAsync(
                AuditFactory.Create(_clock, user, "settings.save", nameof(CompanySetting), companyId, before, "vat=" + settings.VatRatePercent.ToString("0.##", CultureInfo.InvariantCulture)),
                ct);
            return true;
        }, cancellationToken);
    }

    private static BusinessSettings Read(IReadOnlyDictionary<string, CompanySetting> all)
    {
        string? Get(string key) => all.TryGetValue(key, out var setting) && setting.Value.Length > 0 ? setting.Value : null;

        var vat = BusinessSettings.DefaultVatRatePercent;
        if (Get(SettingKeys.VatRate) is { } text && decimal.TryParse(text, NumberStyles.Number, CultureInfo.InvariantCulture, out var parsed) && parsed >= 0m && parsed <= 100m)
        {
            vat = parsed;
        }

        return new BusinessSettings(
            vat,
            Get(SettingKeys.AllowNegativeStock) == "1",
            Get(SettingKeys.Address),
            Get(SettingKeys.Phone),
            Get(SettingKeys.EconomicCode),
            Get(SettingKeys.NationalId),
            Get(SettingKeys.PostalCode),
            Get(SettingKeys.InvoiceFooter));
    }

    private static string Clean(string? text, int max)
    {
        var cleaned = PersianText.NormalizeLetters(text).Trim();
        return cleaned.Length > max ? cleaned.Substring(0, max) : cleaned;
    }
}
