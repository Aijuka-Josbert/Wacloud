using Microsoft.AspNetCore.Mvc;
using Wacloud.Core.Models;

namespace Wacloud.Controllers.Api;

[ApiController]
public abstract class ApiControllerBase : ControllerBase
{
    protected IActionResult FromResult<T>(ServiceResult<T> result, string? createdAction = null, object? routeValues = null)
    {
        return result.Status switch
        {
            ServiceStatus.Ok => Ok(new { message = result.Message, data = result.Data }),
            ServiceStatus.Created when createdAction is not null =>
                CreatedAtAction(createdAction, routeValues, new { message = result.Message, data = result.Data }),
            ServiceStatus.Created =>
                StatusCode(StatusCodes.Status201Created, new { message = result.Message, data = result.Data }),
            ServiceStatus.BadRequest => Problem(
                title: "Bad Request",
                detail: result.Message,
                statusCode: StatusCodes.Status400BadRequest),
            ServiceStatus.Forbidden => Problem(
                title: "Forbidden",
                detail: result.Message,
                statusCode: StatusCodes.Status403Forbidden),
            ServiceStatus.NotFound => Problem(
                title: "Not Found",
                detail: result.Message,
                statusCode: StatusCodes.Status404NotFound),
            ServiceStatus.Conflict => Problem(
                title: "Conflict",
                detail: result.Message,
                statusCode: StatusCodes.Status409Conflict),
            _ => Problem(
                title: "Error",
                detail: result.Message,
                statusCode: StatusCodes.Status500InternalServerError)
        };
    }

    protected IActionResult FromResult(ServiceResult result)
    {
        return result.Status switch
        {
            ServiceStatus.Ok => Ok(new { message = result.Message }),
            ServiceStatus.BadRequest => Problem(
                title: "Bad Request",
                detail: result.Message,
                statusCode: StatusCodes.Status400BadRequest),
            ServiceStatus.Forbidden => Problem(
                title: "Forbidden",
                detail: result.Message,
                statusCode: StatusCodes.Status403Forbidden),
            ServiceStatus.NotFound => Problem(
                title: "Not Found",
                detail: result.Message,
                statusCode: StatusCodes.Status404NotFound),
            ServiceStatus.Conflict => Problem(
                title: "Conflict",
                detail: result.Message,
                statusCode: StatusCodes.Status409Conflict),
            _ => Problem(
                title: "Error",
                detail: result.Message,
                statusCode: StatusCodes.Status500InternalServerError)
        };
    }
}
