using Wacloud.Core.Enums;

namespace Wacloud.Core.Models;

public class TicketFilterParams
{
    public TicketStatus? Status { get; set; }
    public TicketPriority? Priority { get; set; }
    public string? Category { get; set; }
    public string? AssignedAgentId { get; set; }
    public bool? OnlyOverdue { get; set; }
    public string? Search { get; set; }
    public int Page { get; set; } = 1;
    public int PageSize { get; set; } = 10;

    public void Normalize()
    {
        Page = Page < 1 ? 1 : Page;
        PageSize = Math.Clamp(PageSize, 1, 100);
    }
}

public class AuditLogFilterParams
{
    public string? EntityType { get; set; }
    public string? Action { get; set; }
    public string? ActorRole { get; set; }
    public string? Search { get; set; }
    public int Page { get; set; } = 1;
    public int PageSize { get; set; } = 20;

    public void Normalize()
    {
        Page = Page < 1 ? 1 : Page;
        PageSize = Math.Clamp(PageSize, 1, 100);
    }
}
