using FluentValidation;
using SmartParking.Identity.Application.Common.Constants;
using SmartParking.Identity.Application.Common.Models.Exceptions;
using SmartParking.Shared.Contracts.Errors;

namespace SmartParking.Identity.API.Middlewares
{
    /// <summary>
    /// Centralized exception handler mapping domain and application exceptions to standard HTTP error responses.
    /// </summary>
    public class ErrorExceptionHandler
    {
        private readonly Dictionary<Type, Func<Exception, ErrorMessage>> ExceptionHandling;

        /// <summary>
        /// Initializes a new instance of the <see cref="ErrorExceptionHandler"/> class and registers the handlers
        /// for framework exceptions; typed exceptions (<see cref="IAppError"/>) are handled first.
        /// </summary>
        public ErrorExceptionHandler()
        {
            ExceptionHandling = new Dictionary<Type, Func<Exception, ErrorMessage>>
            {
                { typeof(ValidationException), HandleValidationException },
                { typeof(KeyNotFoundException), HandleKeyNotFoundException }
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
        /// The team uses only 400, 401, 403, 404 and 500 for errors; errorCode tells cases apart.
        /// </summary>
        /// <param name="exception">The exception to inspect.</param>
        /// <returns>The corresponding HTTP status code integer.</returns>
        public static int GetStatusCode(Exception exception)
        {
            return exception switch
            {
                IAppError appError => ErrorKinds.ToStatusCode(appError.Kind),
                ValidationException => StatusCodes.Status400BadRequest,
                _ when IsDatabaseWriteException(exception) => StatusCodes.Status400BadRequest,
                KeyNotFoundException => StatusCodes.Status404NotFound,
                // Business errors are typed, so anything else (an untyped InvalidOperationException included) is a server fault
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

        /// <summary>
        /// Builds the validation error response by grouping FluentValidation failures by camel-cased property name.
        /// </summary>
        /// <param name="exception">The <see cref="ValidationException"/> thrown during request validation.</param>
        /// <returns>An <see cref="ErrorMessage"/> containing field-level validation error details.</returns>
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
                ErrorCode = ErrorCodes.ValidationFailed,
                Errors = errorsDict
            };
        }

        private ErrorMessage HandleKeyNotFoundException(Exception exception)
        {
            return new ErrorMessage
            {
                Success = false,
                Message = exception.Message,
                ErrorCode = ErrorCodes.NotFound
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
                ErrorCode = ErrorCodes.Conflict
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
                ErrorCode = ErrorCodes.UnexpectedError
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
