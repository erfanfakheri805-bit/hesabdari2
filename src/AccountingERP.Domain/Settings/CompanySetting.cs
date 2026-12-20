using AccountingERP.Domain.Common;

namespace AccountingERP.Domain.Settings;

/// <summary>One business setting of a company (key and text value), for example the VAT rate.</summary>
public sealed class CompanySetting
{
    private CompanySetting()
    {
        Key = string.Empty;
        Value = string.Empty;
    }

    public Guid Id { get; private set; }

    public Guid CompanyId { get; private set; }

    public string Key { get; private set; }

    public string Value { get; private set; }

    public long Version { get; private set; }

    public static CompanySetting Create(Guid companyId, string key, string value) =>
        new() { Id = Ids.New(), CompanyId = companyId, Key = key, Value = value, Version = 1 };

    public void Change(string value)
    {
        Value = value;
        Version++;
    }
}
