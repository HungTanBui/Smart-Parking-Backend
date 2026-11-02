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

    private static int GetStatusCode(Exception exception)
    {
        return exception switch
        {
            ValidationException => StatusCodes.Status400BadRequest,
            NotImplementedException => StatusCodes.Status400BadRequest,
            NotFoundException => StatusCodes.Status404NotFound,
            ConflictException => StatusCodes.Status409Conflict,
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

        var listError = new List<ErrorDetail>();
        var errorsDict = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);

        foreach (var error in validationException.Errors)
        {
            var camelField = ToCamelCase(error.PropertyName);
            listError.Add(new ErrorDetail
            {
                ErrorMessage = error.ErrorMessage,
                ErrorCode = error.ErrorCode,
                ErrorField = camelField,
            });

            if (!errorsDict.TryGetValue(camelField, out var list))
            {
                list = new List<string>();
                errorsDict[camelField] = list;
            }
            list.Add(error.ErrorMessage);
        }

        return new ErrorMessage
        {
            Success = false,
            Message = SessionMessages.ValidationFailed,
            ErrorCode = ErrorCode.ValidationError.ToString(),
            ErrorDetails = listError,
            Errors = errorsDict.ToDictionary(k => k.Key, v => v.Value.ToArray())
        };
    }

    private ErrorMessage HandleNotImplementedException(Exception exception)
    {
        return new ErrorMessage
        {
            Success = false,
            Message = Resources.CommonErrorMessage,
            ErrorCode = "NotImplemented",
            ErrorDetails =
            [
                new ErrorDetail
                {
                    ErrorMessage = Resources.NotImplementedExceptionMessage,
                    ErrorCode = "NotImplemented",
                    ErrorField = string.Empty,
                }
            ]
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
            ErrorCode = notFoundException.ErrorCode ?? ErrorCode.NotFound.ToString(),
            ErrorDetails =
            [
                new ErrorDetail
                {
                    ErrorMessage = notFoundException.ErrorMessage ?? notFoundException.Message,
                    ErrorCode = notFoundException.ErrorCode ?? ErrorCode.NotFound.ToString(),
                    ErrorField = notFoundException.ErrorField ?? string.Empty,
                }
            ]
        };
    }

    private static ErrorMessage HandleConflictException(Exception exception) =>
        SingleError(exception.Message, ErrorCode.Conflict.ToString());

    private static ErrorMessage HandleBadRequestException(Exception exception) =>
        SingleError(exception.Message, ErrorCode.ValidationError.ToString());

    private ErrorMessage HandleKeyNotFoundException(Exception exception)
    {
        return new ErrorMessage
        {
            Success = false,
            Message = exception.Message,
            ErrorCode = ErrorCode.NotFound.ToString(),
            ErrorDetails =
            [
                new ErrorDetail
                {
                    ErrorMessage = exception.Message,
                    ErrorCode = "NotFound",
                    ErrorField = string.Empty,
                }
            ]
        };
    }

    private ErrorMessage HandleInvalidOperationException(Exception exception)
    {
        return new ErrorMessage
        {
            Success = false,
            Message = exception.Message,
            ErrorCode = "InvalidOperation",
            ErrorDetails =
            [
                new ErrorDetail
                {
                    ErrorMessage = exception.Message,
                    ErrorCode = "InvalidOperation",
                    ErrorField = string.Empty,
                }
            ]
        };
    }

    private ErrorMessage HandleDbUpdateException(Exception exception)
    {
        return new ErrorMessage
        {
            Success = false,
            Message = Resources.CommonErrorMessage,
            ErrorCode = ErrorCode.DatabaseError.ToString(),
            ErrorDetails =
            [
                new ErrorDetail
                {
                    ErrorMessage = Resources.DbUpdateExceptionMessage,
                    ErrorCode = "DatabaseUpdateFailed",
                    ErrorField = string.Empty,
                }
            ]
        };
    }

    private ErrorMessage HandleGenericException(Exception exception)
    {
        return new ErrorMessage
        {
            Success = false,
            Message = SessionMessages.InternalServerError,
            ErrorCode = ErrorCode.InternalServerError.ToString(),
            ErrorDetails =
            [
                new ErrorDetail
                {
                    // Raw exception text stays in the logs: it is English and exposes internals.
                    ErrorMessage = SessionMessages.InternalServerError,
                    ErrorCode = "InternalServerError",
                    ErrorField = exception.Source ?? string.Empty,
                }
            ]
        };
    }

    private static ErrorMessage SingleError(string message, string errorCode) => new()
    {
        Success = false,
        Message = message,
        ErrorCode = errorCode,
        ErrorDetails =
        [
            new ErrorDetail
            {
                ErrorMessage = message,
                ErrorCode = errorCode,
                ErrorField = string.Empty,
            }
        ]
    };

    private static string ToCamelCase(string str)
    {
        if (string.IsNullOrEmpty(str) || char.IsLower(str[0]))
            return str;

        return char.ToLowerInvariant(str[0]) + str[1..];
    }
}
