using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using AccountingERP.Shared.Help;

namespace AccountingERP.Presentation.Wpf.Services;

/// <summary>Loads the help pages that are embedded in the program (the files of the Help folder).</summary>
public static class HelpLibrary
{
    private static IReadOnlyList<HelpTopic>? _topics;

    public static IReadOnlyList<HelpTopic> Topics => _topics ??= Load();

    private static IReadOnlyList<HelpTopic> Load()
    {
        var assembly = typeof(HelpLibrary).Assembly;
        var topics = new List<HelpTopic>();
        foreach (var name in assembly.GetManifestResourceNames())
        {
            if (!name.StartsWith("Help.", StringComparison.Ordinal) || !name.EndsWith(".txt", StringComparison.Ordinal))
            {
                continue;
            }

            using var stream = assembly.GetManifestResourceStream(name);
            if (stream is null)
            {
                continue;
            }

            using var reader = new StreamReader(stream, Encoding.UTF8);
            var key = name.Substring(5, name.Length - 5 - 4);
            var topic = HelpParser.ParseTopic(key, reader.ReadToEnd());
            if (topic is not null)
            {
                topics.Add(topic);
            }
        }

        return topics.OrderBy(topic => topic.Order).ThenBy(topic => topic.Title, StringComparer.Ordinal).ToList();
    }
}
