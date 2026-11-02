using FluentValidation;
using Microsoft.EntityFrameworkCore;
using SmartParking.Vehicle.Application;
using SmartParking.Vehicle.Application.Common.Constants;
using SmartParking.Vehicle.Application.Common.Exceptions;
using SmartParking.Vehicle.Application.Common.Models.Exceptions;
using CaNotFoundException = SmartParking.Vehicle.Application.Common.Models.Exceptions.NotFoundException;
using DomainNotFoundException = SmartParking.Vehicle.Application.Common.Exceptions.NotFoundException;

namespace SmartParking.Vehicle.API.Middlewares
{
    /// <summary>
    /// Error exception handler following Project.CleanArchitecture template.
    /// Strictly maps exceptions to the 8 allowed HTTP status codes: 200, 201, 204, 400, 401, 403, 404, 500.
    /// </summary>
    public class ErrorExceptionHandler
    {
        private readonly Dictionary<Type, Func<Exception, ErrorMessage>> ExceptionHandling;

        public ErrorExceptionHandler()
        {
            this.ExceptionHandling = new Dictionary<Type, Func<Exception, ErrorMessage>>
            {
                { typeof(ValidationException), HandleValidationException },
                { typeof(BusinessRuleException), HandleVehicleDomainException },
                { typeof(DomainNotFoundException), HandleVehicleDomainException },
                { typeof(ConflictException), HandleVehicleDomainException },
                { typeof(DuplicatePlateNumberException), HandleDuplicatePlateException },
                { typeof(UnprocessableException), HandleVehicleDomainException },
                { typeof(ServiceUnavailableException), HandleVehicleDomainException },
                { typeof(NotImplementedException), HandleNotImplementedException },
                { typeof(CaNotFoundException), HandleNotFoundException },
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
                BusinessRuleException => StatusCodes.Status400BadRequest,
                DomainNotFoundException => StatusCodes.Status404NotFound,
                ConflictException => StatusCodes.Status400BadRequest,
                DuplicatePlateNumberException => StatusCodes.Status400BadRequest,
                UnprocessableException => StatusCodes.Status400BadRequest,
                ServiceUnavailableException => StatusCodes.Status500InternalServerError,
                NotImplementedException => StatusCodes.Status400BadRequest,
                CaNotFoundException => StatusCodes.Status404NotFound,
                KeyNotFoundException => StatusCodes.Status404NotFound,
                DbUpdateException => StatusCodes.Status400BadRequest,
                _ => StatusCodes.Status500InternalServerError
            };
        }

        private ErrorMessage HandleDuplicatePlateException(Exception exception)
        {
            return new ErrorMessage()
            {
                Success = false,
                Message = VehicleMessages.PlateRegisteredByAnotherAccount,
                ErrorCode = "CONFLICT",
                Errors = new Dictionary<string, string[]>
                {
                    ["licensePlate"] = [VehicleMessages.PlateRegisteredByAnotherAccount]
                }
            };
        }

        private ErrorMessage HandleVehicleDomainException(Exception exception)
        {
            return new ErrorMessage()
            {
                Success = false,
                Message = exception.Message,
                ErrorCode = exception.GetType().Name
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

            var firstMessage = validationException.Errors.FirstOrDefault()?.ErrorMessage ?? VehicleMessages.ValidationFailed;

            return new ErrorMessage()
            {
                Success = false,
                Message = firstMessage,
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
            var notFoundException = exception as CaNotFoundException;
            ArgumentNullException.ThrowIfNull(notFoundException);

            return new ErrorMessage()
            {
                Success = false,
                Message = notFoundException.Message,
                ErrorCode = notFoundException.ErrorCode ?? "NOT_FOUND"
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
                Message = VehicleMessages.UnexpectedError,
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
