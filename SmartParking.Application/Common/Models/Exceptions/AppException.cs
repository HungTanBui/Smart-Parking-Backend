using System.Net;
using SmartParking.Application.Common.Enums;

namespace SmartParking.Application.Common.Models.Exceptions;

public class AppException : Exception
{
    public HttpStatusCode StatusCode { get; }
    public ErrorCode ErrorCode { get; }

    public AppException(
        string message,
        HttpStatusCode statusCode = HttpStatusCode.BadRequest,
        ErrorCode errorCode = ErrorCode.BadRequest) : base(message)
    {
        StatusCode = statusCode;
        ErrorCode = errorCode;
    }
}
