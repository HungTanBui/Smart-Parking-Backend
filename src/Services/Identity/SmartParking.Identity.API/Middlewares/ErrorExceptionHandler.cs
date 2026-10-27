using FluentValidation;
using Microsoft.EntityFrameworkCore;
using SmartParking.Identity.Application;
using SmartParking.Identity.Application.Common.Models.Exceptions;

namespace SmartParking.Identity.API.Middlewares
{
    /// <summary>
    /// Error exception handler following Project.CleanArchitecture template.
    /// </summary>
    public class ErrorExceptionHandler
    {
        private readonly Dictionary<Type, Func<Exception, ErrorMessage>> ExceptionHandling;

        public ErrorExceptionHandler()
        {
            this.ExceptionHandling = new Dictionary<Type, Func<Exception, ErrorMessage>>
            {
                { typeof(ValidationException), HandleValidationException },
                { typeof(NotImplementedException), HandleNotImplementedException },
                { typeof(NotFoundException), HandleNotFoundException },
                { typeof(KeyNotFoundException), HandleKeyNotFoundException },
                { typeof(InvalidOperationException), HandleInvalidOperationException },
                { typeof(DbUpdateException), HandleDbUpdateException },
                { typeof(Exception), HandleGenericException }
            };
        }

        public (int, ErrorMessage) HandleException(Exception exception)
        {
            var statusCode = GetStatusCode(exception);
            var errorMessage = new ErrorMessage();
            if (this.ExceptionHandling.TryGetValue(exception.GetType(), out var handler))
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
                KeyNotFoundException => StatusCodes.Status404NotFound,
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
                return StatusCodes.Status409Conflict;
            }
            if (msg.Equals(SmartParking.Identity.Application.Common.Constants.AuthMessages.InvalidCredentials, StringComparison.OrdinalIgnoreCase))
            {
                return StatusCodes.Status401Unauthorized;
            }
            if (msg.Equals(SmartParking.Identity.Application.Common.Constants.AuthMessages.EmailNotVerified, StringComparison.OrdinalIgnoreCase) ||
                msg.Equals(SmartParking.Identity.Application.Common.Constants.AuthMessages.AccountDeactivated, StringComparison.OrdinalIgnoreCase))
            {
                return StatusCodes.Status403Forbidden;
            }
            return StatusCodes.Status400BadRequest;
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
                listError.Add(new ErrorDetail()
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

            return new ErrorMessage()
            {
                Success = false,
                Message = "Validation failed.",
                ErrorDetails = listError,
                Errors = errorsDict.ToDictionary(k => k.Key, v => v.Value.ToArray())
            };
        }

        private ErrorMessage HandleNotImplementedException(Exception exception)
        {
            return new ErrorMessage()
            {
                Success = false,
                Message = Resources.CommonErrorMessage,
                ErrorDetails =
                [
                    new ()
                    {
                        ErrorMessage = Resources.NotImplementedExceptionMessage,
                        ErrorCode = "NotImplemented",
                        ErrorField = "",
                    }
                ]
            };
        }

        private ErrorMessage HandleNotFoundException(Exception exception)
        {
            var notFoundException = exception as NotFoundException;
            ArgumentNullException.ThrowIfNull(notFoundException);

            return new ErrorMessage()
            {
                Success = false,
                Message = notFoundException.Message,
                ErrorDetails =
                [
                    new ()
                    {
                        ErrorMessage = notFoundException.ErrorMessage,
                        ErrorCode = notFoundException.ErrorCode,
                        ErrorField = notFoundException.ErrorField,
                    }
                ]
            };
        }

        private ErrorMessage HandleKeyNotFoundException(Exception exception)
        {
            return new ErrorMessage()
            {
                Success = false,
                Message = exception.Message,
                ErrorDetails =
                [
                    new ()
                    {
                        ErrorMessage = exception.Message,
                        ErrorCode = "NotFound",
                        ErrorField = "",
                    }
                ]
            };
        }

        private ErrorMessage HandleInvalidOperationException(Exception exception)
        {
            return new ErrorMessage()
            {
                Success = false,
                Message = exception.Message,
                ErrorDetails =
                [
                    new ()
                    {
                        ErrorMessage = exception.Message,
                        ErrorCode = "InvalidOperation",
                        ErrorField = "",
                    }
                ]
            };
        }

        private ErrorMessage HandleDbUpdateException(Exception exception)
        {
            var dbUpdateException = exception as DbUpdateException;
            ArgumentNullException.ThrowIfNull(dbUpdateException);

            return new ErrorMessage()
            {
                Success = false,
                Message = Resources.CommonErrorMessage,
                ErrorDetails =
                [
                    new ()
                    {
                        ErrorMessage = Resources.DbUpdateExceptionMessage,
                        ErrorCode = "DatabaseUpdateFailed",
                        ErrorField = "",
                    }
                ]
            };
        }

        private ErrorMessage HandleGenericException(Exception exception)
        {
            return new ErrorMessage()
            {
                Success = false,
                Message = "An unexpected error occurred. Please try again later.",
                ErrorDetails =
                [
                    new ()
                    {
                        ErrorMessage = exception.Message,
                        ErrorCode = "InternalServerError",
                        ErrorField = exception.Source,
                    }
                ]
            };
        }

        private static string ToCamelCase(string str)
        {
            if (string.IsNullOrEmpty(str) || char.IsLower(str[0]))
                return str;

            return char.ToLowerInvariant(str[0]) + str[1..];
        }
    }
}
