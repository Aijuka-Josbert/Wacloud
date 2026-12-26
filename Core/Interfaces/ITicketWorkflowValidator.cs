using Wacloud.Core.Enums;

namespace Wacloud.Core.Interfaces;

public interface ITicketWorkflowValidator
{
    bool CanAgentTransition(TicketStatus currentStatus, TicketStatus targetStatus);
    bool CanAdminClose(TicketStatus currentStatus);
    bool CanAdminReopen(TicketStatus currentStatus);
    IReadOnlyList<TicketStatus> GetAllowedAgentTransitions(TicketStatus currentStatus);
}
