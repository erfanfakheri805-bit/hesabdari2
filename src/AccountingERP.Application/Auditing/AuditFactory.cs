using AccountingERP.Application.Abstractions;
using AccountingERP.Domain.Common;

namespace AccountingERP.Application.Auditing;

internal static class AuditFactory
{
    public static AuditRecord Create(
        IClock clock,
        string user,
        string action,
        string entityType,
        Guid entityId,
        string? oldValue,
        string? newValue) =>
        new(Ids.New(), clock.UtcNow, user, action, entityType, entityId.ToString(), oldValue, newValue);
}
