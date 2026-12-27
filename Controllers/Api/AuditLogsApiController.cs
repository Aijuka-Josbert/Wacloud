using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Wacloud.Core.Interfaces;
using Wacloud.Core.Models;

namespace Wacloud.Controllers.Api;

/// <summary>
/// Read-only Admin access to the immutable system audit log.
/// </summary>
[Route("api/audit-logs")]
[Produces("application/json")]
[EnableRateLimiting("ApiPolicy")]
[Authorize(AuthenticationSchemes = $"{JwtBearerDefaults.AuthenticationScheme},Identity.Application", Policy = "AdminOnly")]
public class AuditLogsApiController : ApiControllerBase
{
    private readonly IAuditService _auditService;

    public AuditLogsApiController(IAuditService auditService)
    {
        _auditService = auditService;
    }

    /// <summary>
    /// Retrieves paginated, filtered immutable audit log entries (Admin only).
    /// </summary>
    [HttpGet]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> GetAuditLogs(
        [FromQuery] AuditLogFilterParams filter,
        CancellationToken cancellationToken)
    {
        var result = await _auditService.GetAuditLogsAsync(filter, cancellationToken);
        return Ok(result);
    }
}
