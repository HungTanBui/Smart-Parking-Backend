using System.Net;
using SmartParking.Application.Common.Enums;

namespace SmartParking.Application.Common.Models.Exceptions;

public class NotFoundException : AppException
{
    public NotFoundException(string message = ErrorMessage.NotFound)
        : base(message, HttpStatusCode.NotFound, ErrorCode.NotFound)
    {
    }

    public NotFoundException(string entityName, object key)
        : base($"Entity \"{entityName}\" ({key}) was not found.", HttpStatusCode.NotFound, ErrorCode.NotFound)
    {
    }
}
