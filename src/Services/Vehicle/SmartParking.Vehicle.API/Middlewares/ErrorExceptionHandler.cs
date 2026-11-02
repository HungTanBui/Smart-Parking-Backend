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

        private static int GetStatusCode(Exception exception)
        {
            return exception switch
            {
                ValidationException => StatusCodes.Status400BadRequest,
                BusinessRuleException => StatusCodes.Status400BadRequest,
                DomainNotFoundException => StatusCodes.Status404NotFound,
                ConflictException => StatusCodes.Status409Conflict,
                DuplicatePlateNumberException => StatusCodes.Status409Conflict,
                UnprocessableException => StatusCodes.Status422UnprocessableEntity,
                ServiceUnavailableException => StatusCodes.Status503ServiceUnavailable,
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
                ErrorDetails =
                [
                    new ()
                    {
                        ErrorMessage = VehicleMessages.PlateRegisteredByAnotherAccount,
                        ErrorCode = nameof(DuplicatePlateNumberException),
                        ErrorField = "licensePlate",
                    }
                ]
            };
        }

        private ErrorMessage HandleVehicleDomainException(Exception exception)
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
                        ErrorCode = exception.GetType().Name,
                        ErrorField = "",
                    }
                ]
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

            var firstMessage = validationException.Errors.FirstOrDefault()?.ErrorMessage ?? VehicleMessages.ValidationFailed;

            return new ErrorMessage()
            {
                Success = false,
                Message = firstMessage,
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
            var notFoundException = exception as CaNotFoundException;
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
                Message = VehicleMessages.UnexpectedError,
                ErrorDetails =
                [
                    new ()
                    {
                        // Raw exception text stays in the logs: it is English and exposes internals.
                        ErrorMessage = VehicleMessages.UnexpectedError,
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
