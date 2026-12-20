using System.Globalization;
using AccountingERP.Application.Abstractions;
using AccountingERP.Domain.Common;
using Microsoft.Data.Sqlite;

namespace AccountingERP.Infrastructure.Persistence;

public sealed record BackupOptions(string DatabasePath, string BackupDirectory);

/// <summary>
/// Backups through SQLite's online backup API: a consistent copy of the live database that never blocks work,
/// verified with an integrity check before it is accepted. Restore is staged and applied at the next start,
/// when nothing has the database open; the current data is always saved first and never overwritten silently.
/// </summary>
public sealed class SqliteBackupService : IBackupService
{
    public const string PendingRestoreFileName = "restore-pending.db";

    private readonly BackupOptions _options;

    public SqliteBackupService(BackupOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        _options = options;
    }

    public string BackupDirectory => _options.BackupDirectory;

    public async Task<BackupInfo> CreateAsync(string label, CancellationToken cancellationToken = default)
    {
        Directory.CreateDirectory(_options.BackupDirectory);
        var path = NextFreePath(label);
        try
        {
            await CopyDatabaseAsync(_options.DatabasePath, path, cancellationToken);
            if (!await VerifyAsync(path, cancellationToken))
            {
                throw new DomainException(ErrorCodes.BackupFailed, "The backup copy failed its integrity check.");
            }
        }
        catch
        {
            TryDelete(path);
            throw;
        }

        var file = new FileInfo(path);
        return new BackupInfo(path, file.Name, file.Length, new DateTimeOffset(file.LastWriteTimeUtc, TimeSpan.Zero));
    }

    public async Task<bool> VerifyAsync(string backupPath, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(backupPath) || !File.Exists(backupPath))
        {
            return false;
        }

        try
        {
            var connectionString = new SqliteConnectionStringBuilder
            {
                DataSource = backupPath,
                Mode = SqliteOpenMode.ReadOnly,
                Pooling = false
            }.ToString();
            await using var connection = new SqliteConnection(connectionString);
            await connection.OpenAsync(cancellationToken);

            await using var integrity = connection.CreateCommand();
            integrity.CommandText = "PRAGMA integrity_check;";
            var result = Convert.ToString(await integrity.ExecuteScalarAsync(cancellationToken), CultureInfo.InvariantCulture);
            if (!string.Equals(result, "ok", StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            await using var tables = connection.CreateCommand();
            tables.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name IN ('Accounts', 'FiscalYears', 'JournalEntries');";
            var count = Convert.ToInt64(await tables.ExecuteScalarAsync(cancellationToken), CultureInfo.InvariantCulture);
            return count == 3;
        }
        catch (SqliteException)
        {
            return false;
        }
    }

    public IReadOnlyList<BackupInfo> List()
    {
        if (!Directory.Exists(_options.BackupDirectory))
        {
            return Array.Empty<BackupInfo>();
        }

        return new DirectoryInfo(_options.BackupDirectory)
            .EnumerateFiles("*.db")
            .OrderByDescending(file => file.LastWriteTimeUtc)
            .Select(file => new BackupInfo(file.FullName, file.Name, file.Length, new DateTimeOffset(file.LastWriteTimeUtc, TimeSpan.Zero)))
            .ToList();
    }

    public async Task PrepareRestoreAsync(string backupPath, CancellationToken cancellationToken = default)
    {
        if (!await VerifyAsync(backupPath, cancellationToken))
        {
            throw new DomainException(ErrorCodes.BackupInvalid, "The selected file is not a sound backup of this application.");
        }

        var pending = PendingPath(_options);
        Directory.CreateDirectory(Path.GetDirectoryName(pending)!);
        File.Copy(backupPath, pending, overwrite: true);
    }

    /// <summary>
    /// Runs at start-up, before the database is opened. If a restore is staged it saves the current data
    /// (or, if that fails, moves it aside) and puts the backup in place. Returns true when a restore happened.
    /// </summary>
    public static async Task<bool> ApplyPendingRestoreAsync(BackupOptions options, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(options);
        var pending = PendingPath(options);
        if (!File.Exists(pending))
        {
            return false;
        }

        SqliteConnection.ClearAllPools();
        var service = new SqliteBackupService(options);
        if (!await service.VerifyAsync(pending, cancellationToken))
        {
            File.Move(pending, pending + ".invalid", overwrite: true);
            throw new DomainException(ErrorCodes.RestoreFailed, "The staged backup is not valid.");
        }

        if (File.Exists(options.DatabasePath))
        {
            var savedSafely = true;
            try
            {
                await service.CreateAsync("before-restore", cancellationToken);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception)
            {
                savedSafely = false;
            }

            if (savedSafely)
            {
                DeleteDatabaseFiles(options.DatabasePath);
            }
            else
            {
                MoveAside(options);
            }
        }

        File.Move(pending, options.DatabasePath, overwrite: true);
        return true;
    }

    private static string PendingPath(BackupOptions options) =>
        Path.Combine(Path.GetDirectoryName(Path.GetFullPath(options.DatabasePath))!, PendingRestoreFileName);

    private static async Task CopyDatabaseAsync(string sourcePath, string destinationPath, CancellationToken cancellationToken)
    {
        var sourceString = new SqliteConnectionStringBuilder
        {
            DataSource = sourcePath,
            Mode = SqliteOpenMode.ReadWrite,
            Pooling = false
        }.ToString();
        var destinationString = new SqliteConnectionStringBuilder
        {
            DataSource = destinationPath,
            Mode = SqliteOpenMode.ReadWriteCreate,
            Pooling = false
        }.ToString();

        await using var source = new SqliteConnection(sourceString);
        await using var destination = new SqliteConnection(destinationString);
        await source.OpenAsync(cancellationToken);
        await destination.OpenAsync(cancellationToken);
        await Task.Run(() => source.BackupDatabase(destination), cancellationToken);

        // a single self-contained file: no -wal / -shm companions next to the backup
        await using var command = destination.CreateCommand();
        command.CommandText = "PRAGMA journal_mode = DELETE;";
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private string NextFreePath(string label)
    {
        var safeLabel = new string(label.Select(ch => char.IsLetterOrDigit(ch) || ch == '-' ? ch : '-').ToArray());
        if (safeLabel.Length == 0)
        {
            safeLabel = "backup";
        }

        var stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
        var baseName = safeLabel + "-" + stamp;
        var path = Path.Combine(_options.BackupDirectory, baseName + ".db");
        for (var attempt = 2; File.Exists(path); attempt++)
        {
            path = Path.Combine(_options.BackupDirectory, baseName + "-" + attempt.ToString(CultureInfo.InvariantCulture) + ".db");
        }

        return path;
    }

    private static void DeleteDatabaseFiles(string databasePath)
    {
        foreach (var suffix in new[] { string.Empty, "-wal", "-shm" })
        {
            var file = databasePath + suffix;
            if (File.Exists(file))
            {
                File.Delete(file);
            }
        }
    }

    private static void MoveAside(BackupOptions options)
    {
        Directory.CreateDirectory(options.BackupDirectory);
        var stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
        foreach (var suffix in new[] { string.Empty, "-wal", "-shm" })
        {
            var file = options.DatabasePath + suffix;
            if (File.Exists(file))
            {
                File.Move(file, Path.Combine(options.BackupDirectory, "unreadable-" + stamp + ".db" + suffix), overwrite: true);
            }
        }
    }

    private static void TryDelete(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch (IOException)
        {
            // best effort: a leftover partial file is harmless and is never mistaken for a backup (it fails verification)
        }
    }
}
