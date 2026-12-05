using System.Runtime.ExceptionServices;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using UniPlan.Application.Abstractions;
using UniPlan.Application.Common;

namespace UniPlan.Infrastructure.Persistence;

public sealed class UnitOfWork(UniPlanDbContext db) : IUnitOfWork
{
    public async Task SaveChangesAsync(CancellationToken ct = default)
    {
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw new ConflictException("CONCURRENT_UPDATE", "The data was changed by someone else. Reload and try again.");
        }
        catch (DbUpdateException ex) when (ex.InnerException is SqlException sql)
        {
            throw sql.Number switch
            {
                2601 or 2627 => new ConflictException("DUPLICATE", DuplicateMessage(sql.Message)),
                547 => new BusinessRuleException("CONSTRAINT_VIOLATION", "The change breaks a data rule (for example capacity or a linked record)."),
                _ => ex
            };
        }
    }

    public async Task<T> ExecuteInTransactionAsync<T>(Func<CancellationToken, Task<T>> work, CancellationToken ct = default)
    {
        // Already inside a transaction: join it.
        if (db.Database.CurrentTransaction is not null) return await work(ct);

        var strategy = db.Database.CreateExecutionStrategy();
        AppException? expected = null;
        var outcome = await strategy.ExecuteAsync(async token =>
        {
            // A retried attempt must not see entities from the failed one.
            db.ChangeTracker.Clear();
            await using var tx = await db.Database.BeginTransactionAsync(token);
            try
            {
                var result = await work(token);
                await tx.CommitAsync(token);
                return result;
            }
            catch (AppException ex)
            {
                // Business-rule failure: the transaction rolls back when disposed. The error is rethrown below,
                // outside EF Core's execution strategy (keeps the debugger from stopping inside framework code).
                expected = ex;
                return default!;
            }
        }, ct);

        if (expected is not null)
        {
            db.ChangeTracker.Clear();
            ExceptionDispatchInfo.Capture(expected).Throw();
        }
        return outcome;
    }

    private static string DuplicateMessage(string sqlMessage) => sqlMessage.Contains("UX_Registrations_ActivePerCourse")
        ? "You are already registered in this course."
        : "A record with the same unique value already exists.";
}
