using System.IO;

namespace AccountingERP.Presentation.Wpf;

/// <summary>
/// Where user data lives. It is always separate from the application files, so updates and
/// uninstalls never touch accounting data. The ACCOUNTINGERP_DATA environment variable overrides the root.
/// </summary>
internal sealed record AppPaths(string Root, string DatabaseFile, string BackupDirectory, string LogDirectory)
{
    public static AppPaths Resolve()
    {
        var overrideRoot = Environment.GetEnvironmentVariable("ACCOUNTINGERP_DATA");
        var root = !string.IsNullOrWhiteSpace(overrideRoot)
            ? overrideRoot
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AccountingERP");

        return new AppPaths(
            root,
            Path.Combine(root, "Data", "accounting.db"),
            Path.Combine(root, "Backups"),
            Path.Combine(root, "Logs"));
    }

    public void EnsureDirectories()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(DatabaseFile)!);
        Directory.CreateDirectory(BackupDirectory);
        Directory.CreateDirectory(LogDirectory);
    }
}
