using FluentValidation;
using Microsoft.EntityFrameworkCore;
using SmartParking.Session.Application;
using SmartParking.Session.Application.Common.Constants;
using SmartParking.Session.Application.Common.Enums;
using SmartParking.Session.Application.Common.Exceptions;
using SmartParking.Session.Application.Common.Models.Exceptions;

namespace SmartParking.Session.API.Middlewares;

/// <summary>
/// Error exception handler following Clean Architecture template.
/// Strictly maps all errors to the project-allowed 8 HTTP status codes: 200, 201, 204, 400, 401, 403, 404, 500.
/// </summary>
public class ErrorExceptionHandler
{
    private readonly Dictionary<Type, Func<Exception, ErrorMessage>> _exceptionHandling;

    public ErrorExceptionHandler()
    {
        _exceptionHandling = new Dictionary<Type, Func<Exception, ErrorMessage>>
        {
            { typeof(ValidationException), HandleValidationException },
            { typeof(NotImplementedException), HandleNotImplementedException },
            { typeof(NotFoundException), HandleNotFoundException },
            { typeof(ConflictException), HandleConflictException },
            { typeof(BadRequestException), HandleBadRequestException },
            { typeof(KeyNotFoundException), HandleKeyNotFoundException },
            { typeof(InvalidOperationException), HandleInvalidOperationException },
            { typeof(DbUpdateException), HandleDbUpdateException },
            { typeof(Exception), HandleGenericException }
        };
    }

    public (int, ErrorMessage) HandleException(Exception exception)
    {
        var statusCode = GetStatusCode(exception);
        ErrorMessage errorMessage;

        if (_exceptionHandling.TryGetValue(exception.GetType(), out var handler))
        {
            errorMessage = handler(exception);
        }
        else
        {
            errorMessage = HandleGenericException(exception);
        }

        return (statusCode, errorMessage);
    }

    public static int GetStatusCode(Exception exception)
    {
        return exception switch
        {
            ValidationException => StatusCodes.Status400BadRequest,
            NotImplementedException => StatusCodes.Status400BadRequest,
            NotFoundException => StatusCodes.Status404NotFound,
            ConflictException => StatusCodes.Status400BadRequest,
            BadRequestException => StatusCodes.Status400BadRequest,
            KeyNotFoundException => StatusCodes.Status404NotFound,
            DbUpdateException => StatusCodes.Status400BadRequest,
            _ => StatusCodes.Status500InternalServerError
        };
    }

    private ErrorMessage HandleValidationException(Exception exception)
    {
        var validationException = exception as ValidationException;
        ArgumentNullException.ThrowIfNull(validationException);

        var errorsDict = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase);

        foreach (var group in validationException.Errors.GroupBy(e => ToCamelCase(e.PropertyName)))
        {
            errorsDict[group.Key] = group.Select(e => e.ErrorMessage).ToArray();
        }

        return new ErrorMessage
        {
            Success = false,
            Message = SessionMessages.ValidationFailed,
            ErrorCode = "VALIDATION_ERROR",
            Errors = errorsDict
        };
    }

    private ErrorMessage HandleNotImplementedException(Exception exception)
    {
        return new ErrorMessage
        {
            Success = false,
            Message = Resources.CommonErrorMessage,
            ErrorCode = "NOT_IMPLEMENTED"
        };
    }

    private ErrorMessage HandleNotFoundException(Exception exception)
    {
        var notFoundException = exception as NotFoundException;
        ArgumentNullException.ThrowIfNull(notFoundException);

        return new ErrorMessage
        {
            Success = false,
            Message = notFoundException.Message,
            ErrorCode = notFoundException.ErrorCode ?? "NOT_FOUND"
        };
    }

    private static ErrorMessage HandleConflictException(Exception exception) =>
        SingleError(exception.Message, "CONFLICT");

    private static ErrorMessage HandleBadRequestException(Exception exception) =>
        SingleError(exception.Message, "BAD_REQUEST");

    private ErrorMessage HandleKeyNotFoundException(Exception exception)
    {
        return new ErrorMessage
        {
            Success = false,
            Message = exception.Message,
            ErrorCode = "NOT_FOUND"
        };
    }

    private ErrorMessage HandleInvalidOperationException(Exception exception)
    {
        return new ErrorMessage
        {
            Success = false,
            Message = exception.Message,
            ErrorCode = "INVALID_OPERATION"
        };
    }

    private ErrorMessage HandleDbUpdateException(Exception exception)
    {
        return new ErrorMessage
        {
            Success = false,
            Message = Resources.CommonErrorMessage,
            ErrorCode = "DATABASE_ERROR"
        };
    }

    private ErrorMessage HandleGenericException(Exception exception)
    {
        return new ErrorMessage
        {
            Success = false,
            Message = SessionMessages.InternalServerError,
            ErrorCode = "INTERNAL_ERROR"
        };
    }

    private static ErrorMessage SingleError(string message, string errorCode) => new()
    {
        Success = false,
        Message = message,
        ErrorCode = errorCode
    };

    private static string ToCamelCase(string str)
    {
        if (string.IsNullOrEmpty(str) || char.IsLower(str[0]))
            return str;

        return char.ToLowerInvariant(str[0]) + str[1..];
    }
}
