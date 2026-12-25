using Microsoft.EntityFrameworkCore;
using Wacloud.Data;

namespace Wacloud.Services;

public class TicketNumberGenerator
{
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

        var lastNumber = await _db.Tickets
            .Where(t => t.TicketNumber.StartsWith(prefix))
            .OrderByDescending(t => t.TicketNumber)
            .Select(t => t.TicketNumber)
            .FirstOrDefaultAsync(cancellationToken);

        var nextSequence = 1;

        if (lastNumber is not null)
        {
            var sequencePart = lastNumber.Substring(prefix.Length);

            if (int.TryParse(sequencePart, out var currentSequence))
            {
                nextSequence = currentSequence + 1;
            }
        }

        return $"{prefix}{nextSequence:D4}";
    }
}