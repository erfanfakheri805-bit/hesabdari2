using System.Globalization;
using System.Text;
using AccountingERP.Shared.Persian;

namespace AccountingERP.Shared.Help;

/// <summary>One page of the built-in help (a text file of the application).</summary>
public sealed record HelpTopic(string Key, string Group, string Title, int Order, string Body);

/// <summary>One visual block of a help page.</summary>
public sealed record HelpBlock(string Kind, string Number, string Text);

public static class HelpBlockKinds
{
    public const string Paragraph = "Paragraph";
    public const string Sub = "Sub";
    public const string Bullet = "Bullet";
    public const string Step = "Step";
    public const string Note = "Note";
}

/// <summary>
/// Reads the help files. A file starts with header lines (<c>title:</c>, <c>group:</c>, <c>order:</c>), then a line with three dashes,
/// then the text: <c>## </c> a sub-heading, <c>- </c> a bullet, <c>1. </c> a numbered step, <c>&gt; </c> a highlighted note, a blank line ends a paragraph.
/// </summary>
public static class HelpParser
{
    public static HelpTopic? ParseTopic(string key, string text)
    {
        var normalized = (text ?? string.Empty).Replace("\r\n", "\n").TrimStart('\uFEFF');
        var split = normalized.IndexOf("\n---\n", StringComparison.Ordinal);
        if (split < 0)
        {
            return null;
        }

        var title = key;
        var group = "سایر";
        var order = 999;
        foreach (var line in normalized.Substring(0, split).Split('\n'))
        {
            var colon = line.IndexOf(':');
            if (colon <= 0)
            {
                continue;
            }

            var name = line.Substring(0, colon).Trim();
            var value = line.Substring(colon + 1).Trim();
            if (name == "title")
            {
                title = value;
            }
            else if (name == "group")
            {
                group = value;
            }
            else if (name == "order" && int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed))
            {
                order = parsed;
            }
        }

        return new HelpTopic(key, group, title, order, normalized.Substring(split + 5).Trim());
    }

    public static IReadOnlyList<HelpBlock> ParseBody(string body)
    {
        var blocks = new List<HelpBlock>();
        var paragraph = new StringBuilder();
        var note = new StringBuilder();

        void FlushParagraph()
        {
            if (paragraph.Length > 0)
            {
                blocks.Add(new HelpBlock(HelpBlockKinds.Paragraph, string.Empty, paragraph.ToString().Trim()));
                paragraph.Clear();
            }
        }

        void FlushNote()
        {
            if (note.Length > 0)
            {
                blocks.Add(new HelpBlock(HelpBlockKinds.Note, string.Empty, note.ToString().Trim()));
                note.Clear();
            }
        }

        foreach (var raw in (body ?? string.Empty).Replace("\r\n", "\n").Split('\n'))
        {
            var line = raw.Trim();
            if (line.Length == 0)
            {
                FlushParagraph();
                FlushNote();
                continue;
            }

            if (line.StartsWith("## ", StringComparison.Ordinal))
            {
                FlushParagraph();
                FlushNote();
                blocks.Add(new HelpBlock(HelpBlockKinds.Sub, string.Empty, line.Substring(3).Trim()));
                continue;
            }

            if (line.StartsWith("> ", StringComparison.Ordinal))
            {
                FlushParagraph();
                if (note.Length > 0)
                {
                    note.Append(' ');
                }

                note.Append(line.Substring(2).Trim());
                continue;
            }

            if (line.StartsWith("- ", StringComparison.Ordinal))
            {
                FlushParagraph();
                FlushNote();
                blocks.Add(new HelpBlock(HelpBlockKinds.Bullet, string.Empty, line.Substring(2).Trim()));
                continue;
            }

            var dot = line.IndexOf(". ", StringComparison.Ordinal);
            if (dot > 0 && dot <= 2 && line.Substring(0, dot).All(char.IsAsciiDigit))
            {
                FlushParagraph();
                FlushNote();
                blocks.Add(new HelpBlock(HelpBlockKinds.Step, PersianText.ToPersianDigits(line.Substring(0, dot)), line.Substring(dot + 2).Trim()));
                continue;
            }

            FlushNote();
            if (paragraph.Length > 0)
            {
                paragraph.Append(' ');
            }

            paragraph.Append(line);
        }

        FlushParagraph();
        FlushNote();
        return blocks;
    }
}
