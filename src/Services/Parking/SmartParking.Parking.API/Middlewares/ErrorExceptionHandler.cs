using FluentValidation;
using SmartParking.Parking.Application.Common.Constants;
using SmartParking.Parking.Application.Common.Exceptions;
using SmartParking.Parking.Application.Common.Models.Exceptions;
using SmartParking.Shared.Contracts.Errors;

namespace SmartParking.Parking.API.Middlewares
{
    /// <summary>
    /// Centralized exception handler mapping domain and application exceptions to standard HTTP error responses.
    /// Follows the Identity service pattern using registered dictionary dispatch and decoupled GetStatusCode.
    /// </summary>
    public class ErrorExceptionHandler
    {
        private readonly Dictionary<Type, Func<Exception, ErrorMessage>> ExceptionHandling;

        /// <summary>
        /// Initializes a new instance of the <see cref="ErrorExceptionHandler"/> class and registers handlers for framework and persistence exceptions.
        /// </summary>
        public ErrorExceptionHandler()
        {
            ExceptionHandling = new Dictionary<Type, Func<Exception, ErrorMessage>>
            {
                { typeof(ValidationException), HandleValidationException },
                { typeof(KeyNotFoundException), HandleKeyNotFoundException },
                { typeof(UniqueConstraintViolationException), _ => HandleUniqueConstraintViolationException() }
            };
        }

        /// <summary>
        /// Handles an exception and maps it to an HTTP status code and structured ErrorMessage payload.
        /// </summary>
        /// <param name="exception">The thrown exception to handle.</param>
        /// <returns>A tuple of status code and ErrorMessage.</returns>
        public (int, ErrorMessage) HandleException(Exception exception)
        {
            var errorMessage = exception is IAppError appError
                ? HandleAppError(exception, appError)
                : ExceptionHandling.TryGetValue(exception.GetType(), out var handler)
                    ? handler(exception)
                    : IsDatabaseWriteException(exception)
                        ? HandleDbUpdateException()
                        : HandleGenericException();

            return (GetStatusCode(exception), errorMessage);
        }

        /// <summary>
        /// Determines the HTTP status code for an exception from its type only, never from its message.
        /// Uses 400, 401, 403, 404, and 500.
        /// </summary>
        /// <param name="exception">The exception to inspect.</param>
        /// <returns>The corresponding HTTP status code integer.</returns>
        public static int GetStatusCode(Exception exception)
        {
            return exception switch
            {
                IAppError appError => ErrorKinds.ToStatusCode(appError.Kind),
                ValidationException => StatusCodes.Status400BadRequest,
                UniqueConstraintViolationException => StatusCodes.Status400BadRequest,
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

        private ErrorMessage HandleKeyNotFoundException(Exception exception)
        {
            return new ErrorMessage
            {
                Success = false,
                Message = exception.Message,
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
                ErrorCode = ErrorCodes.CODE_BAD_REQUEST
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
                Message = ParkingLotMessages.CodeExists,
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

        public static string ToCamelCase(string str)
        {
            if (string.IsNullOrEmpty(str) || char.IsLower(str[0]))
                return str;

            return char.ToLowerInvariant(str[0]) + str[1..];
        }
    }
}
