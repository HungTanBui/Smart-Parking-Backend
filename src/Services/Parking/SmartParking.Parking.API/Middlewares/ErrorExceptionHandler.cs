using FluentValidation;
using Microsoft.EntityFrameworkCore;
using SmartParking.Parking.Application;
using SmartParking.Parking.Application.Common.Constants;
using SmartParking.Parking.Application.Common.Enums;
using SmartParking.Parking.Application.Common.Exceptions;
using SmartParking.Parking.Application.Common.Models.Exceptions;
using CommonBusinessRuleException = SmartParking.Parking.Application.Common.Exceptions.BusinessRuleException;
using DetailedBusinessRuleException = SmartParking.Parking.Application.Common.Models.Exceptions.BusinessRuleException;

namespace SmartParking.Parking.API.Middlewares
{
    /// <summary>
    /// Error exception handler following Project.CleanArchitecture template.
    /// Strictly produces only project-allowed HTTP status codes: 200, 201, 204, 400, 401, 403, 404, 500.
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

        public static int GetStatusCode(Exception exception)
        {
            return exception switch
            {
                ValidationException => StatusCodes.Status400BadRequest,
                NotImplementedException => StatusCodes.Status400BadRequest,
                NotFoundException => StatusCodes.Status404NotFound,
                ConflictException => StatusCodes.Status400BadRequest,
                ServiceUnavailableException => StatusCodes.Status500InternalServerError,
                UniqueConstraintViolationException => StatusCodes.Status400BadRequest,
                CommonBusinessRuleException => StatusCodes.Status400BadRequest,
                DetailedBusinessRuleException => StatusCodes.Status400BadRequest,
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

            return new ErrorMessage()
            {
                Success = false,
                Message = ParkingLotMessages.ValidationFailed,
                ErrorCode = "VALIDATION_ERROR",
                Errors = errorsDict
            };
        }

        private ErrorMessage HandleNotImplementedException(Exception exception)
        {
            return new ErrorMessage()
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

            return new ErrorMessage()
            {
                Success = false,
                Message = notFoundException.Message,
                ErrorCode = notFoundException.ErrorCode ?? "NOT_FOUND"
            };
        }

        private static ErrorMessage HandleConflictException(Exception exception) =>
            SingleError(exception.Message, ErrorCode.Conflict.ToString());

        private static ErrorMessage HandleServiceUnavailableException(Exception exception) =>
            SingleError(exception.Message, "SERVICE_UNAVAILABLE");

        private static ErrorMessage HandleUniqueConstraintViolationException(Exception exception) =>
            SingleError(ParkingLotMessages.CodeExists, ErrorCode.Conflict.ToString());

        private static ErrorMessage HandleBusinessRuleException(Exception exception) =>
            SingleError(exception.Message, "BUSINESS_RULE_VIOLATION");

        private static ErrorMessage SingleError(string message, string errorCode) => new()
        {
            Success = false,
            Message = message,
            ErrorCode = errorCode
        };

        private ErrorMessage HandleDetailedBusinessRuleException(Exception exception)
        {
            var businessRuleException = exception as DetailedBusinessRuleException;
            ArgumentNullException.ThrowIfNull(businessRuleException);

            return new ErrorMessage()
            {
                Success = false,
                Message = businessRuleException.Message,
                ErrorCode = businessRuleException.ErrorCode ?? "BUSINESS_RULE_VIOLATION"
            };
        }

        private ErrorMessage HandleKeyNotFoundException(Exception exception)
        {
            return new ErrorMessage()
            {
                Success = false,
                Message = exception.Message,
                ErrorCode = "NOT_FOUND"
            };
        }

        private ErrorMessage HandleInvalidOperationException(Exception exception)
        {
            return new ErrorMessage()
            {
                Success = false,
                Message = exception.Message,
                ErrorCode = "INVALID_OPERATION"
            };
        }

        private ErrorMessage HandleDbUpdateException(Exception exception)
        {
            return new ErrorMessage()
            {
                Success = false,
                Message = Resources.CommonErrorMessage,
                ErrorCode = "DATABASE_ERROR"
            };
        }

        private ErrorMessage HandleGenericException(Exception exception)
        {
            return new ErrorMessage()
            {
                Success = false,
                Message = ParkingLotMessages.UnexpectedError,
                ErrorCode = "INTERNAL_ERROR"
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
