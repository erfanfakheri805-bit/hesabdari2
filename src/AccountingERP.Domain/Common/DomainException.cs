namespace AccountingERP.Domain.Common;

/// <summary>
/// A violated business rule. <see cref="Exception.Message"/> is a technical English text for logs only;
/// users see the Persian message that the Application layer builds from <see cref="Code"/> and <see cref="Args"/>.
/// </summary>
public sealed class DomainException : Exception
{
    public DomainException(string code, string message, params (string Name, object? Value)[] args)
        : base(message)
    {
        Code = code;
        var arguments = new Dictionary<string, object?>(StringComparer.Ordinal);
        foreach (var (name, value) in args)
        {
            arguments[name] = value;
        }

        Args = arguments;
    }

    public string Code { get; }

    public IReadOnlyDictionary<string, object?> Args { get; }
}
