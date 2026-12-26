using Wacloud.Core.Enums;
using Wacloud.Core.Interfaces;

namespace Wacloud.Services;

public class TicketWorkflowValidator : ITicketWorkflowValidator
{
    public bool CanAgentTransition(TicketStatus currentStatus, TicketStatus targetStatus)
    {
        if (currentStatus == targetStatus)
            return false;

        return currentStatus switch
        {
            TicketStatus.InProgress =>
                targetStatus is TicketStatus.Pending
                    or TicketStatus.Escalated
                    or TicketStatus.Resolved,

            TicketStatus.Pending =>
                targetStatus is TicketStatus.InProgress
                    or TicketStatus.Escalated
                    or TicketStatus.Resolved,

            TicketStatus.Escalated =>
                targetStatus is TicketStatus.InProgress
                    or TicketStatus.Pending
                    or TicketStatus.Resolved,

            _ => false
        };
    }

    public bool CanAdminClose(TicketStatus currentStatus) =>
        currentStatus == TicketStatus.Resolved;

    public bool CanAdminReopen(TicketStatus currentStatus) =>
        currentStatus == TicketStatus.Closed;

    public IReadOnlyList<TicketStatus> GetAllowedAgentTransitions(TicketStatus currentStatus) =>
        currentStatus switch
        {
            TicketStatus.InProgress => new[]
            {
                TicketStatus.Pending,
                TicketStatus.Escalated,
                TicketStatus.Resolved
            },
            TicketStatus.Pending => new[]
            {
                TicketStatus.InProgress,
                TicketStatus.Escalated,
                TicketStatus.Resolved
            },
            TicketStatus.Escalated => new[]
            {
                TicketStatus.InProgress,
                TicketStatus.Pending,
                TicketStatus.Resolved
            },
            _ => Array.Empty<TicketStatus>()
        };
}
