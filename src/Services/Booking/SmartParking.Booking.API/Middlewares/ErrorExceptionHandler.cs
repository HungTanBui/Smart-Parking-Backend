using FluentValidation;
using SmartParking.Booking.Application.Common.Constants;
using SmartParking.Booking.Application.Common.Exceptions;
using SmartParking.Booking.Application.Common.Models.Exceptions;
using SmartParking.Shared.Contracts.Errors;

namespace SmartParking.Booking.API.Middlewares;

/// <summary>
/// Centralized exception handler mapping domain and application exceptions to standard HTTP error responses.
/// </summary>
public class ErrorExceptionHandler
{
    private readonly Dictionary<Type, Func<Exception, ErrorMessage>> _exceptionHandling;

    /// <summary>
    /// Initializes a new instance of <see cref="ErrorExceptionHandler"/>.
    /// </summary>
    public ErrorExceptionHandler()
    {
        _exceptionHandling = new Dictionary<Type, Func<Exception, ErrorMessage>>
        {
            { typeof(ValidationException), HandleValidationException },
            { typeof(NotFoundException), HandleNotFoundException },
            { typeof(KeyNotFoundException), HandleKeyNotFoundException },
            { typeof(UniqueConstraintViolationException), _ => HandleUniqueConstraintViolationException() }
        };
    }

    /// <summary>
    /// Handles an exception and maps it to an HTTP status code and structured ErrorMessage payload.
    /// </summary>
    /// <param name="exception">The thrown exception.</param>
    /// <returns>A tuple of status code and ErrorMessage.</returns>
    public (int, ErrorMessage) HandleException(Exception exception)
    {
        var errorMessage = exception is IAppError appError
            ? HandleAppError(exception, appError)
            : _exceptionHandling.TryGetValue(exception.GetType(), out var handler)
                ? handler(exception)
                : IsDatabaseWriteException(exception)
                    ? HandleDbUpdateException()
                    : HandleGenericException();

        return (GetStatusCode(exception), errorMessage);
    }

    /// <summary>
    /// Determines the HTTP status code for an exception from its type only.
    /// </summary>
    /// <param name="exception">The exception.</param>
    /// <returns>Status code integer.</returns>
    public static int GetStatusCode(Exception exception)
    {
        return exception switch
        {
            IAppError appError => ErrorKinds.ToStatusCode(appError.Kind),
            ValidationException => StatusCodes.Status400BadRequest,
            UniqueConstraintViolationException => StatusCodes.Status409Conflict,
            _ when IsDatabaseWriteException(exception) => StatusCodes.Status400BadRequest,
            KeyNotFoundException => StatusCodes.Status404NotFound,
            _ => StatusCodes.Status500InternalServerError
        };
    }

    private static bool IsDatabaseWriteException(Exception exception) =>
        exception.GetType().Name is "DbUpdateException" or "DbUpdateConcurrencyException";

    private static ErrorMessage HandleAppError(Exception exception, IAppError appError)
    {
        return new ErrorMessage
        {
            Success = false,
            Message = exception.Message,
            ErrorCode = appError.ErrorCode,
            Data = (exception as ConflictException)?.Details,
            Errors = string.IsNullOrEmpty(appError.ErrorField) ? null : new Dictionary<string, string[]>
            {
                [ToCamelCase(appError.ErrorField)] = [exception.Message]
            }
        };
    }

    private ErrorMessage HandleValidationException(Exception exception)
    {
        var validationException = (ValidationException)exception;
        var errorsDict = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase);

        foreach (var group in validationException.Errors.GroupBy(e => ToCamelCase(e.PropertyName)))
        {
            errorsDict[group.Key] = group.Select(e => e.ErrorMessage).ToArray();
        }

        return new ErrorMessage
        {
            Success = false,
            Message = ErrorCodes.MSG_VALIDATION_FAILED,
            ErrorCode = ErrorCodes.CODE_VALIDATION_FAILED,
            Errors = errorsDict
        };
    }

    private ErrorMessage HandleNotFoundException(Exception exception)
    {
        return new ErrorMessage
        {
            Success = false,
            Message = exception.Message,
            ErrorCode = ErrorCodes.CODE_NOT_FOUND
        };
    }

    private ErrorMessage HandleKeyNotFoundException(Exception exception)
    {
        return new ErrorMessage
        {
            Success = false,
            Message = string.IsNullOrWhiteSpace(exception.Message) ? ErrorCodes.MSG_RESERVATION_NOT_FOUND : exception.Message,
            ErrorCode = ErrorCodes.CODE_NOT_FOUND
        };
    }

    /// <summary>
    /// Builds the error for a failed database write.
    /// </summary>
    /// <returns>The error message.</returns>
    private ErrorMessage HandleDbUpdateException()
    {
        return new ErrorMessage
        {
            Success = false,
            Message = ErrorCodes.MSG_DATABASE_OPERATION_FAILED,
            ErrorCode = ErrorCodes.CODE_CONFLICT
        };
    }

    /// <summary>
    /// Builds the error for a duplicate value.
    /// </summary>
    /// <returns>The error message.</returns>
    private ErrorMessage HandleUniqueConstraintViolationException()
    {
        return new ErrorMessage
        {
            Success = false,
            Message = "Dữ liệu bị trùng lặp trong hệ thống.",
            ErrorCode = ErrorCodes.CODE_CONFLICT
        };
    }

    /// <summary>
    /// Builds the error for an unexpected exception.
    /// </summary>
    /// <returns>The error message.</returns>
    private ErrorMessage HandleGenericException()
    {
        return new ErrorMessage
        {
            Success = false,
            Message = ErrorCodes.MSG_UNEXPECTED_ERROR,
            ErrorCode = ErrorCodes.CODE_UNEXPECTED_ERROR
        };
    }

    private static string ToCamelCase(string str)
    {
        if (string.IsNullOrEmpty(str) || char.IsLower(str[0]))
            return str;

        return char.ToLowerInvariant(str[0]) + str[1..];
    }
}
