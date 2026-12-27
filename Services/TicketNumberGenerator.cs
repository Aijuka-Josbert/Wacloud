using System.Data;
using Microsoft.EntityFrameworkCore;
using Wacloud.Data;

namespace Wacloud.Services;

public class TicketNumberGenerator
{
    private static readonly SemaphoreSlim FallbackLock = new(1, 1);
    private readonly ApplicationDbContext _db;

    public TicketNumberGenerator(ApplicationDbContext db)
    {
        _db = db;
    }

    public async Task<string> GenerateAsync(
        CancellationToken cancellationToken = default)
    {
        var year = DateTime.UtcNow.Year;
        var prefix = $"WAC-{year}-";

        // Production SQL Server path: atomic, lock-free database SEQUENCE prevents concurrent duplicates.
        if (_db.Database.IsSqlServer())
        {
            var nextVal = await GetNextSqlSequenceValueAsync(cancellationToken);
            return $"{prefix}{nextVal:D4}";
        }

        // Non-SQL-Server fallback (e.g., EF Core InMemory in automated tests): synchronized in-process.
        await FallbackLock.WaitAsync(cancellationToken);
        try
        {
            var lastNumber = await _db.Tickets
                .AsNoTracking()
                .Where(t => t.TicketNumber.StartsWith(prefix))
                .OrderByDescending(t => t.TicketNumber)
                .Select(t => t.TicketNumber)
                .FirstOrDefaultAsync(cancellationToken);

            var nextSequence = 1;
            if (lastNumber is not null &&
                int.TryParse(lastNumber.Substring(prefix.Length), out var currentSequence))
            {
                nextSequence = currentSequence + 1;
            }

            return $"{prefix}{nextSequence:D4}";
        }
        finally
        {
            FallbackLock.Release();
        }
    }

    private async Task<int> GetNextSqlSequenceValueAsync(CancellationToken cancellationToken)
    {
        var connection = _db.Database.GetDbConnection();
        var shouldClose = connection.State != ConnectionState.Open;

        if (shouldClose)
        {
            await connection.OpenAsync(cancellationToken);
        }

        try
        {
            await using var command = connection.CreateCommand();
            command.CommandText = "SELECT NEXT VALUE FOR dbo.TicketNumberSequence;";
            var result = await command.ExecuteScalarAsync(cancellationToken);
            return Convert.ToInt32(result);
        }
        finally
        {
            if (shouldClose)
            {
                await connection.CloseAsync();
            }
        }
    }
}
