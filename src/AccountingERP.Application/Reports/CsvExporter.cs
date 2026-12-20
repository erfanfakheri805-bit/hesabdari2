using System.Globalization;
using System.Text;

namespace AccountingERP.Application.Reports;

/// <summary>
/// Builds CSV text that Excel opens correctly (save it as UTF-8 with a byte-order mark).
/// Fields are quoted when needed, and text that a spreadsheet could run as a formula is neutralized.
/// </summary>
public static class CsvExporter
{
    public static string ToCsv(IReadOnlyList<string> header, IEnumerable<IReadOnlyList<string>> rows)
    {
        ArgumentNullException.ThrowIfNull(header);
        ArgumentNullException.ThrowIfNull(rows);
        var builder = new StringBuilder();
        AppendRow(builder, header);
        foreach (var row in rows)
        {
            AppendRow(builder, row);
        }

        return builder.ToString();
    }

    private static void AppendRow(StringBuilder builder, IReadOnlyList<string> fields)
    {
        for (var index = 0; index < fields.Count; index++)
        {
            if (index > 0)
            {
                builder.Append(',');
            }

            builder.Append(Escape(fields[index]));
        }

        builder.Append("\r\n");
    }

    private static string Escape(string? field)
    {
        var text = field ?? string.Empty;
        if (text.Length > 0 && "=+-@".IndexOf(text[0]) >= 0 && !IsNumber(text))
        {
            text = "'" + text;
        }

        if (text.IndexOfAny(new[] { ',', '"', '\r', '\n' }) >= 0)
        {
            text = "\"" + text.Replace("\"", "\"\"") + "\"";
        }

        return text;
    }

    private static bool IsNumber(string text) =>
        decimal.TryParse(text, NumberStyles.Number, CultureInfo.InvariantCulture, out _);
}
