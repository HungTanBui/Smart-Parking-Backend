using FluentValidation;
using Microsoft.EntityFrameworkCore;
using SmartParking.Parking.Application;
using SmartParking.Parking.Application.Common.Constants;
using SmartParking.Parking.Application.Common.Enums;
using SmartParking.Parking.Application.Common.Exceptions;
using SmartParking.Parking.Application.Common.Models.Exceptions;
// Two BusinessRuleException types: the plain one (lot management, HTTP 400) and the detailed one with
// errorCode / errorField (ETA, HTTP 422).
using CommonBusinessRuleException = SmartParking.Parking.Application.Common.Exceptions.BusinessRuleException;
using DetailedBusinessRuleException = SmartParking.Parking.Application.Common.Models.Exceptions.BusinessRuleException;

namespace SmartParking.Parking.API.Middlewares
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
                { typeof(ConflictException), HandleConflictException },
                { typeof(ServiceUnavailableException), HandleServiceUnavailableException },
                { typeof(UniqueConstraintViolationException), HandleUniqueConstraintViolationException },
                { typeof(CommonBusinessRuleException), HandleBusinessRuleException },
                { typeof(DetailedBusinessRuleException), HandleDetailedBusinessRuleException },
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
                ConflictException => StatusCodes.Status409Conflict,
                ServiceUnavailableException => StatusCodes.Status503ServiceUnavailable,
                UniqueConstraintViolationException => StatusCodes.Status409Conflict,
                CommonBusinessRuleException => StatusCodes.Status400BadRequest,
                DetailedBusinessRuleException => StatusCodes.Status422UnprocessableEntity,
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
                Message = ParkingLotMessages.ValidationFailed,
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

        private static ErrorMessage HandleConflictException(Exception exception) =>
            SingleError(exception.Message, ErrorCode.Conflict.ToString());

        private static ErrorMessage HandleServiceUnavailableException(Exception exception) =>
            SingleError(exception.Message, "ServiceUnavailable");

        private static ErrorMessage HandleUniqueConstraintViolationException(Exception exception) =>
            SingleError(ParkingLotMessages.CodeExists, ErrorCode.Conflict.ToString());

        private static ErrorMessage HandleBusinessRuleException(Exception exception) =>
            SingleError(exception.Message, "BusinessRule");

        private static ErrorMessage SingleError(string message, string errorCode) => new()
        {
            Success = false,
            Message = message,
            ErrorCode = errorCode,
            ErrorDetails =
            [
                new ()
                {
                    ErrorMessage = message,
                    ErrorCode = errorCode,
                    ErrorField = "",
                }
            ]
        };

        private ErrorMessage HandleDetailedBusinessRuleException(Exception exception)
        {
            var businessRuleException = exception as DetailedBusinessRuleException;
            ArgumentNullException.ThrowIfNull(businessRuleException);

            return new ErrorMessage()
            {
                Success = false,
                Message = businessRuleException.Message,
                ErrorDetails =
                [
                    new ()
                    {
                        ErrorMessage = businessRuleException.ErrorMessage,
                        ErrorCode = businessRuleException.ErrorCode,
                        ErrorField = businessRuleException.ErrorField,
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
                Message = ParkingLotMessages.UnexpectedError,
                ErrorDetails =
                [
                    new ()
                    {
                        // Raw exception text stays in the logs: it is English and exposes internals.
                        ErrorMessage = ParkingLotMessages.UnexpectedError,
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
