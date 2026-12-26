using Wacloud.Core.Interfaces;
using Wacloud.Core.Models;

namespace Wacloud.Models.ViewModels;

public class PagedAuditLogsViewModel
{
    public PagedResult<AuditLogItemDto> Logs { get; set; } = new();
    public AuditLogFilterParams Filter { get; set; } = new();
}
