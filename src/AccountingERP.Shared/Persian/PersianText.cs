using System.Globalization;
using System.Text;

namespace AccountingERP.Shared.Persian;

/// <summary>
/// Persian/Arabic text helpers: letter and digit normalization, search keys and amount parsing.
/// The canonical stored form uses Persian Yeh/Kaf (U+06CC, U+06A9); Arabic variants (U+064A, U+0643) are normalized.
/// </summary>
public static class PersianText
{
    private const char ArabicYeh = '\u064A';
    private const char AlefMaksura = '\u0649';
    private const char ArabicKaf = '\u0643';
    private const char FarsiYeh = '\u06CC';
    private const char FarsiKaf = '\u06A9';
    private const char Tatweel = '\u0640';
    private const char Zwnj = '\u200C';
    private const char NoBreakSpace = '\u00A0';
    private const char ArabicDecimalSeparator = '\u066B';
    private const char ArabicThousandsSeparator = '\u066C';
    private const char ArabicComma = '\u060C';

    /// <summary>Converts Arabic Yeh/Kaf to Persian, removes tatweel and Arabic diacritics.</summary>
    public static string NormalizeLetters(string? text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return string.Empty;
        }

        var builder = new StringBuilder(text.Length);
        foreach (var ch in text)
        {
            switch (ch)
            {
                case ArabicYeh:
                case AlefMaksura:
                    builder.Append(FarsiYeh);
                    break;
                case ArabicKaf:
                    builder.Append(FarsiKaf);
                    break;
                case Tatweel:
                    break;
                case NoBreakSpace:
                    builder.Append(' ');
                    break;
                default:
                    if (!IsArabicDiacritic(ch))
                    {
                        builder.Append(ch);
                    }

                    break;
            }
        }

        return builder.ToString();
    }

    /// <summary>Converts Persian (U+06F0..) and Arabic-Indic (U+0660..) digits to ASCII digits.</summary>
    public static string ToLatinDigits(string? text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return string.Empty;
        }

        var builder = new StringBuilder(text.Length);
        foreach (var ch in text)
        {
            if (ch >= '\u06F0' && ch <= '\u06F9')
            {
                builder.Append((char)('0' + (ch - '\u06F0')));
            }
            else if (ch >= '\u0660' && ch <= '\u0669')
            {
                builder.Append((char)('0' + (ch - '\u0660')));
            }
            else
            {
                builder.Append(ch);
            }
        }

        return builder.ToString();
    }

    /// <summary>Converts ASCII and Arabic-Indic digits to Persian digits.</summary>
    public static string ToPersianDigits(string? text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return string.Empty;
        }

        var builder = new StringBuilder(text.Length);
        foreach (var ch in text)
        {
            if (ch >= '0' && ch <= '9')
            {
                builder.Append((char)('\u06F0' + (ch - '0')));
            }
            else if (ch >= '\u0660' && ch <= '\u0669')
            {
                builder.Append((char)('\u06F0' + (ch - '\u0660')));
            }
            else
            {
                builder.Append(ch);
            }
        }

        return builder.ToString();
    }

    /// <summary>
    /// Builds a key for partial, forgiving search: normalized letters, ASCII digits, no ZWNJ,
    /// collapsed whitespace, lower-case.
    /// </summary>
    public static string SearchKey(string? text)
    {
        var normalized = ToLatinDigits(NormalizeLetters(text));
        var builder = new StringBuilder(normalized.Length);
        foreach (var ch in normalized)
        {
            if (ch == Zwnj)
            {
                continue;
            }

            if (char.IsWhiteSpace(ch))
            {
                if (builder.Length > 0 && builder[builder.Length - 1] != ' ')
                {
                    builder.Append(' ');
                }

                continue;
            }

            builder.Append(char.ToLowerInvariant(ch));
        }

        return builder.ToString().Trim();
    }

    /// <summary>True when <paramref name="haystack"/> contains <paramref name="needle"/> after normalization.</summary>
    public static bool ContainsNormalized(string? haystack, string? needle)
    {
        var needleKey = SearchKey(needle);
        if (needleKey.Length == 0)
        {
            return true;
        }

        return SearchKey(haystack).Contains(needleKey, StringComparison.Ordinal);
    }

    /// <summary>
    /// Parses an amount typed by a user: Persian/Arabic digits, thousands separators and
    /// the Persian decimal separator are accepted. Exponents and other text are rejected.
    /// </summary>
    public static bool TryParseAmount(string? input, out decimal value)
    {
        value = 0m;
        if (string.IsNullOrWhiteSpace(input))
        {
            return false;
        }

        var text = ToLatinDigits(input).Trim().Replace(ArabicDecimalSeparator, '.');
        text = RemoveChars(text, ArabicThousandsSeparator, ',', ArabicComma, ' ', Zwnj, NoBreakSpace);
        return decimal.TryParse(
            text,
            NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint,
            CultureInfo.InvariantCulture,
            out value);
    }

    private static bool IsArabicDiacritic(char ch) =>
        (ch >= '\u064B' && ch <= '\u065F') || ch == '\u0670';

    private static string RemoveChars(string text, params char[] toRemove)
    {
        var builder = new StringBuilder(text.Length);
        foreach (var ch in text)
        {
            if (Array.IndexOf(toRemove, ch) < 0)
            {
                builder.Append(ch);
            }
        }

        return builder.ToString();
    }
}
