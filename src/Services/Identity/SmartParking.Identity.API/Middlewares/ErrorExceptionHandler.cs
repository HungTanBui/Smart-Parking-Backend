using FluentValidation;
using Microsoft.EntityFrameworkCore;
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
                { typeof(KeyNotFoundException), HandleKeyNotFoundException },
                { typeof(DbUpdateException), HandleDbUpdateException }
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
                    : HandleGenericException(exception);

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
                DbUpdateException => StatusCodes.Status400BadRequest,
                KeyNotFoundException => StatusCodes.Status404NotFound,
                // Business errors are typed, so anything else (an untyped InvalidOperationException included) is a server fault
                _ => StatusCodes.Status500InternalServerError
            };
        }

        private static ErrorMessage HandleAppError(Exception exception, IAppError appError)
        {
            return new ErrorMessage
            {
                Success = false,
                Message = exception.Message,
                ErrorCode = appError.ErrorCode,
                ErrorDetails =
                [
                    new ErrorDetail
                    {
                        ErrorMessage = exception.Message,
                        ErrorCode = appError.ErrorCode,
                        ErrorField = appError.ErrorField ?? string.Empty
                    }
                ]
            };
        }

        private ErrorMessage HandleValidationException(Exception exception)
        {
            var validationException = (ValidationException)exception;
            var listError = new List<ErrorDetail>();
            var errorsDict = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);

            foreach (var error in validationException.Errors)
            {
                var camelField = ToCamelCase(error.PropertyName);
                listError.Add(new ErrorDetail
                {
                    ErrorMessage = error.ErrorMessage,
                    ErrorCode = ErrorCodes.ValidationFailed,
                    ErrorField = camelField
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
                Message = CommonMessages.ValidationFailed,
                ErrorCode = ErrorCodes.ValidationFailed,
                ErrorDetails = listError,
                Errors = errorsDict.ToDictionary(k => k.Key, v => v.Value.ToArray())
            };
        }

        private ErrorMessage HandleKeyNotFoundException(Exception exception)
        {
            return new ErrorMessage
            {
                Success = false,
                Message = exception.Message,
                ErrorCode = ErrorCodes.NotFound,
                ErrorDetails =
                [
                    new ErrorDetail
                    {
                        ErrorMessage = exception.Message,
                        ErrorCode = ErrorCodes.NotFound,
                        ErrorField = string.Empty
                    }
                ]
            };
        }

        private ErrorMessage HandleDbUpdateException(Exception exception)
        {
            return new ErrorMessage
            {
                Success = false,
                Message = CommonMessages.DatabaseOperationFailed,
                ErrorCode = ErrorCodes.Conflict,
                ErrorDetails =
                [
                    new ErrorDetail
                    {
                        ErrorMessage = CommonMessages.DatabaseOperationFailed,
                        ErrorCode = ErrorCodes.Conflict,
                        ErrorField = string.Empty
                    }
                ]
            };
        }

        private ErrorMessage HandleGenericException(Exception exception)
        {
            return new ErrorMessage
            {
                Success = false,
                Message = CommonMessages.UnexpectedError,
                ErrorCode = ErrorCodes.UnexpectedError,
                ErrorDetails =
                [
                    new ErrorDetail
                    {
                        ErrorMessage = CommonMessages.UnexpectedError,
                        ErrorCode = ErrorCodes.UnexpectedError,
                        ErrorField = exception.Source ?? string.Empty
                    }
                ]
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
