using AccountingERP.Application.Abstractions;
using AccountingERP.Domain.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace AccountingERP.Infrastructure.Persistence;

/// <summary>
/// One database transaction per use case. All writes in this process are serialized through a gate,
/// which keeps SQLite free of lock upgrades and makes document-number allocation race-free.
/// (A multi-process or server deployment must replace this with row-level concurrency control.)
/// </summary>
internal sealed class EfUnitOfWork : IUnitOfWork
{
    private static readonly SemaphoreSlim WriteGate = new(1, 1);

    private readonly AccountingDbContext _db;

    public EfUnitOfWork(AccountingDbContext db) => _db = db;

    public async Task<T> ExecuteAsync<T>(Func<CancellationToken, Task<T>> work, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(work);

        await WriteGate.WaitAsync(cancellationToken);
        try
        {
            await using var transaction = await _db.Database.BeginTransactionAsync(cancellationToken);
            try
            {
                var result = await work(cancellationToken);
                await _db.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);
                return result;
            }
            catch (DbUpdateConcurrencyException exception)
            {
                await RollbackQuietlyAsync(transaction);
                _db.ChangeTracker.Clear();
                throw new DomainException(
                    ErrorCodes.ConcurrencyConflict,
                    "The data was modified by someone else: " + exception.Message);
            }
            catch
            {
                await RollbackQuietlyAsync(transaction);
                _db.ChangeTracker.Clear();
                throw;
            }
        }
        finally
        {
            WriteGate.Release();
        }
    }

    public async Task FlushAsync(CancellationToken cancellationToken = default)
    {
        await _db.SaveChangesAsync(cancellationToken);
    }

    private static async Task RollbackQuietlyAsync(IDbContextTransaction transaction)
    {
        try
        {
            await transaction.RollbackAsync(CancellationToken.None);
        }
        catch (Exception)
        {
            // The original exception is the one that matters; a failed rollback leaves the
            // transaction to be discarded when the connection closes.
        }
    }
}
