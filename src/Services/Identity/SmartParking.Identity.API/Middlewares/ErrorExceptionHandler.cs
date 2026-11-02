using FluentValidation;
using Microsoft.EntityFrameworkCore;
using SmartParking.Identity.Application.Common.Constants;
using SmartParking.Identity.Application.Common.Exceptions;
using SmartParking.Identity.Application.Common.Models.Exceptions;

namespace SmartParking.Identity.API.Middlewares
{
    /// <summary>
    /// Centralized exception handler mapping domain and application exceptions to standard HTTP error responses.
    /// Only the 8 project-allowed HTTP status codes are produced: 200, 201, 204, 400, 401, 403, 404, 500.
    /// </summary>
    public class ErrorExceptionHandler
    {
        private readonly Dictionary<Type, Func<Exception, ErrorMessage>> ExceptionHandling;

        /// <summary>
        /// Initializes a new instance of the <see cref="ErrorExceptionHandler"/> class and registers exception mapping delegates.
        /// </summary>
        public ErrorExceptionHandler()
        {
            ExceptionHandling = new Dictionary<Type, Func<Exception, ErrorMessage>>
            {
                { typeof(ValidationException), HandleValidationException },
                { typeof(NotImplementedException), HandleNotImplementedException },
                { typeof(Application.Common.Exceptions.NotFoundException), HandleIdentityException },
                { typeof(Application.Common.Models.Exceptions.NotFoundException), HandleLegacyNotFoundException },
                { typeof(ConflictException), HandleIdentityException },
                { typeof(UnauthorizedException), HandleIdentityException },
                { typeof(ForbiddenException), HandleIdentityException },
                { typeof(BusinessRuleException), HandleIdentityException },
                { typeof(TooManyRequestsException), HandleIdentityException },
                { typeof(ServiceUnavailableException), HandleIdentityException },
                { typeof(KeyNotFoundException), HandleKeyNotFoundException },
                { typeof(InvalidOperationException), HandleInvalidOperationException },
                { typeof(DbUpdateException), HandleDbUpdateException },
                { typeof(Exception), HandleGenericException }
            };
        }

        /// <summary>
        /// Handles an exception and maps it to an HTTP status code and structured ErrorMessage payload.
        /// </summary>
        /// <param name="exception">The thrown exception to handle.</param>
        /// <returns>A tuple of status code and ErrorMessage.</returns>
        public (int, ErrorMessage) HandleException(Exception exception)
        {
            var statusCode = GetStatusCode(exception);
            ErrorMessage errorMessage;

            if (exception is IdentityException idEx)
            {
                errorMessage = HandleIdentityException(idEx);
            }
            else if (ExceptionHandling.TryGetValue(exception.GetType(), out var handler))
            {
                errorMessage = handler(exception);
            }
            else
            {
                errorMessage = HandleGenericException(exception);
            }

            return (statusCode, errorMessage);
        }

        /// <summary>
        /// Determines the appropriate HTTP status code for a given exception type, restricted strictly to allowed 8 codes.
        /// </summary>
        /// <param name="exception">The exception to inspect.</param>
        /// <returns>The corresponding HTTP status code integer.</returns>
        public static int GetStatusCode(Exception exception)
        {
            return exception switch
            {
                ValidationException => StatusCodes.Status400BadRequest,
                UnauthorizedException => StatusCodes.Status401Unauthorized,
                ForbiddenException => StatusCodes.Status403Forbidden,
                Application.Common.Models.Exceptions.NotFoundException => StatusCodes.Status404NotFound,
                KeyNotFoundException => StatusCodes.Status404NotFound,
                ConflictException => StatusCodes.Status400BadRequest,
                TooManyRequestsException => StatusCodes.Status400BadRequest,
                ServiceUnavailableException => StatusCodes.Status500InternalServerError,
                BusinessRuleException => StatusCodes.Status400BadRequest,
                NotImplementedException => StatusCodes.Status400BadRequest,
                DbUpdateException => StatusCodes.Status400BadRequest,
                InvalidOperationException invEx => GetInvalidOperationStatusCode(invEx),
                _ => StatusCodes.Status500InternalServerError
            };
        }

        private static int GetInvalidOperationStatusCode(InvalidOperationException ex)
        {
            var msg = ex.Message;
            if (msg.Contains("already in use", StringComparison.OrdinalIgnoreCase) ||
                msg.Contains("already exists", StringComparison.OrdinalIgnoreCase))
            {
                return StatusCodes.Status400BadRequest;
            }
            if (msg.Equals(AuthMessages.InvalidCredentials, StringComparison.OrdinalIgnoreCase))
            {
                return StatusCodes.Status401Unauthorized;
            }
            if (msg.Equals(AuthMessages.EmailNotVerified, StringComparison.OrdinalIgnoreCase) ||
                msg.Equals(AuthMessages.AccountDeactivated, StringComparison.OrdinalIgnoreCase) ||
                msg.Contains("SELF_DELETION_FORBIDDEN", StringComparison.OrdinalIgnoreCase) ||
                msg.Contains("SELF_DEACTIVATION_FORBIDDEN", StringComparison.OrdinalIgnoreCase) ||
                msg.Contains("SELF_DEMOTION_FORBIDDEN", StringComparison.OrdinalIgnoreCase) ||
                msg.Contains("cannot delete your own", StringComparison.OrdinalIgnoreCase) ||
                msg.Contains("cannot deactivate your own", StringComparison.OrdinalIgnoreCase) ||
                msg.Contains("cannot demote your own", StringComparison.OrdinalIgnoreCase))
            {
                return StatusCodes.Status403Forbidden;
            }
            return StatusCodes.Status400BadRequest;
        }

        private ErrorMessage HandleIdentityException(Exception exception)
        {
            var idEx = (IdentityException)exception;
            return new ErrorMessage
            {
                Success = false,
                Message = idEx.Message,
                ErrorCode = idEx.ErrorCode,
                Errors = string.IsNullOrEmpty(idEx.ErrorField) ? null : new Dictionary<string, string[]>
                {
                    [ToCamelCase(idEx.ErrorField)] = [idEx.Message]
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
                Message = CommonMessages.ValidationFailed,
                ErrorCode = ErrorCodes.ValidationFailed,
                Errors = errorsDict
            };
        }

        private ErrorMessage HandleNotImplementedException(Exception exception)
        {
            return new ErrorMessage
            {
                Success = false,
                Message = CommonMessages.NotImplemented,
                ErrorCode = ErrorCodes.UnexpectedError
            };
        }

        private ErrorMessage HandleLegacyNotFoundException(Exception exception)
        {
            var notFoundEx = (Application.Common.Models.Exceptions.NotFoundException)exception;
            var code = notFoundEx.ErrorCode ?? ErrorCodes.NotFound;
            return new ErrorMessage
            {
                Success = false,
                Message = notFoundEx.Message,
                ErrorCode = code,
                Errors = string.IsNullOrEmpty(notFoundEx.ErrorField) ? null : new Dictionary<string, string[]>
                {
                    [ToCamelCase(notFoundEx.ErrorField)] = [notFoundEx.Message]
                }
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

        private ErrorMessage HandleInvalidOperationException(Exception exception)
        {
            var statusCode = GetInvalidOperationStatusCode((InvalidOperationException)exception);
            var errorCode = statusCode switch
            {
                StatusCodes.Status401Unauthorized => ErrorCodes.InvalidCredentials,
                StatusCodes.Status403Forbidden => ErrorCodes.Forbidden,
                _ => ErrorCodes.BadRequest
            };

            return new ErrorMessage
            {
                Success = false,
                Message = exception.Message,
                ErrorCode = errorCode
            };
        }

        private ErrorMessage HandleDbUpdateException(Exception exception)
        {
            return new ErrorMessage
            {
                Success = false,
                Message = CommonMessages.DatabaseOperationFailed,
                ErrorCode = ErrorCodes.Conflict
            };
        }

        private ErrorMessage HandleGenericException(Exception exception)
        {
            return new ErrorMessage
            {
                Success = false,
                Message = CommonMessages.UnexpectedError,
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
