using FluentValidation;
using Microsoft.EntityFrameworkCore;
using SmartParking.Shared.Contracts.Errors;
using SmartParking.Vehicle.Application;
using SmartParking.Vehicle.Application.Common.Constants;
using SmartParking.Vehicle.Application.Common.Exceptions;
using SmartParking.Vehicle.Application.Common.Models.Exceptions;

namespace SmartParking.Vehicle.API.Middlewares
{
    /// <summary>
    /// Maps exceptions to an HTTP status and an error body. The status comes only from the exception type:
    /// typed exceptions (<see cref="IAppError"/>) carry their kind and errorCode, and anything untyped is a 500.
    /// The team uses only 400, 401, 403, 404 and 500 for errors; errorCode tells cases apart.
    /// </summary>
    public class ErrorExceptionHandler
    {
        /// <summary>
        /// Handles an exception and maps it to an HTTP status code and structured ErrorMessage payload.
        /// </summary>
        /// <param name="exception">The thrown exception to handle.</param>
        /// <returns>A tuple of status code and ErrorMessage.</returns>
        public (int, ErrorMessage) HandleException(Exception exception)
        {
            return exception switch
            {
                IAppError appError => (ErrorKinds.ToStatusCode(appError.Kind),
                    SingleError(exception.Message, appError.ErrorCode, appError.ErrorField)),
                ValidationException validation => (StatusCodes.Status400BadRequest, HandleValidationException(validation)),
                // Persistence raises this when an active plate is already registered and no handler translated it
                DuplicatePlateNumberException => (StatusCodes.Status400BadRequest,
                    SingleError(VehicleMessages.PlateRegisteredByAnotherAccount, ErrorCodes.PlateInUse, "licensePlate")),
                DbUpdateException => (StatusCodes.Status400BadRequest,
                    SingleError(Resources.DbUpdateExceptionMessage, CommonErrorCodes.BadRequest)),
                KeyNotFoundException => (StatusCodes.Status404NotFound,
                    SingleError(exception.Message, CommonErrorCodes.NotFound)),
                _ => (StatusCodes.Status500InternalServerError,
                    SingleError(VehicleMessages.UnexpectedError, CommonErrorCodes.UnexpectedError))
            };
        }

        private static ErrorMessage HandleValidationException(ValidationException validationException)
        {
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
                ErrorCode = CommonErrorCodes.ValidationError,
                Errors = errorsDict
            };
        }

        private static ErrorMessage SingleError(string message, string errorCode, string? errorField = null) => new()
        {
            Success = false,
            Message = message,
            ErrorCode = errorCode,
            Errors = string.IsNullOrEmpty(errorField) ? null : new Dictionary<string, string[]>
            {
                [ToCamelCase(errorField)] = [message]
            }
        };

        private static string ToCamelCase(string str)
        {
            if (string.IsNullOrEmpty(str) || char.IsLower(str[0]))
                return str;

            return char.ToLowerInvariant(str[0]) + str[1..];
        }
    }
}
