namespace Wacloud.Core.Models;

public enum ServiceStatus
{
    Ok,
    Created,
    BadRequest,
    Forbidden,
    NotFound,
    Conflict
}

public class ServiceResult
{
    public bool Succeeded => Status is ServiceStatus.Ok or ServiceStatus.Created;
    public ServiceStatus Status { get; init; }
    public string? Message { get; init; }

    public static ServiceResult Ok(string? message = null) =>
        new() { Status = ServiceStatus.Ok, Message = message };

    public static ServiceResult Created(string? message = null) =>
        new() { Status = ServiceStatus.Created, Message = message };

    public static ServiceResult BadRequest(string message) =>
        new() { Status = ServiceStatus.BadRequest, Message = message };

    public static ServiceResult Forbidden(string message = "Access denied.") =>
        new() { Status = ServiceStatus.Forbidden, Message = message };

    public static ServiceResult NotFound(string message = "Resource not found.") =>
        new() { Status = ServiceStatus.NotFound, Message = message };

    public static ServiceResult Conflict(string message) =>
        new() { Status = ServiceStatus.Conflict, Message = message };
}

public class ServiceResult<T> : ServiceResult
{
    public T? Data { get; init; }

    public static ServiceResult<T> Ok(T data, string? message = null) =>
        new() { Status = ServiceStatus.Ok, Data = data, Message = message };

    public static ServiceResult<T> Created(T data, string? message = null) =>
        new() { Status = ServiceStatus.Created, Data = data, Message = message };

    public new static ServiceResult<T> BadRequest(string message) =>
        new() { Status = ServiceStatus.BadRequest, Message = message };

    public new static ServiceResult<T> Forbidden(string message = "Access denied.") =>
        new() { Status = ServiceStatus.Forbidden, Message = message };

    public new static ServiceResult<T> NotFound(string message = "Resource not found.") =>
        new() { Status = ServiceStatus.NotFound, Message = message };

    public new static ServiceResult<T> Conflict(string message) =>
        new() { Status = ServiceStatus.Conflict, Message = message };
}
