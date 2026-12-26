using System.ComponentModel.DataAnnotations;
using Wacloud.Core.Enums;

namespace Wacloud.Core.Entities;

public class Ticket
{
    public int Id { get; set; }

    public string TicketNumber { get; set; } = string.Empty;

    public string Subject { get; set; } = string.Empty;

    public string Description { get; set; } = string.Empty;

    public string CustomerReference { get; set; } = string.Empty;

    public string CustomerPhone { get; set; } = string.Empty;

    public string Category { get; set; } = string.Empty;

    public TicketPriority Priority { get; set; }
        = TicketPriority.Medium;

    public TicketStatus Status { get; set; }
        = TicketStatus.Open;

    // Customer relationship
    public string CustomerId { get; set; } = string.Empty;

    public ApplicationUser Customer { get; set; } = null!;

    // Agent relationship (nullable until claimed or assigned)
    public string? AssignedAgentId { get; set; }

    public ApplicationUser? AssignedAgent { get; set; }

    // SLA tracking
    public DateTime ResponseDueAtUtc { get; set; }

    public DateTime ResolutionDueAtUtc { get; set; }

    public DateTime? FirstRespondedAtUtc { get; set; }

    public DateTime? ResolvedAtUtc { get; set; }

    public bool IsResponseOverdue { get; set; }

    public bool IsResolutionOverdue { get; set; }

    public bool IsOverdue { get; set; }

    // General tracking
    public DateTime CreatedAtUtc { get; set; }

    public DateTime UpdatedAtUtc { get; set; }

    // SQL Server optimistic concurrency
    [Timestamp]
    public byte[] RowVersion { get; set; } = Array.Empty<byte>();
}