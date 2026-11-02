using FluentValidation;
using Microsoft.EntityFrameworkCore;
using SmartParking.Parking.Application;
using SmartParking.Parking.Application.Common.Constants;
using SmartParking.Parking.Application.Common.Exceptions;
using SmartParking.Parking.Application.Common.Models.Exceptions;
using SmartParking.Shared.Contracts.Errors;

namespace SmartParking.Parking.API.Middlewares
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
                // Persistence raises this when a unique index is hit; it is the same conflict as a duplicate code
                UniqueConstraintViolationException => (StatusCodes.Status400BadRequest,
                    SingleError(ParkingLotMessages.CodeExists, CommonErrorCodes.Conflict)),
                DbUpdateException => (StatusCodes.Status400BadRequest,
                    SingleError(Resources.DbUpdateExceptionMessage, CommonErrorCodes.BadRequest)),
                KeyNotFoundException => (StatusCodes.Status404NotFound,
                    SingleError(exception.Message, CommonErrorCodes.NotFound)),
                _ => (StatusCodes.Status500InternalServerError,
                    SingleError(ParkingLotMessages.UnexpectedError, CommonErrorCodes.UnexpectedError))
            };
        }

        private static ErrorMessage HandleValidationException(ValidationException validationException)
        {
            var errorsDict = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase);

            foreach (var group in validationException.Errors.GroupBy(e => ToCamelCase(e.PropertyName)))
            {
                errorsDict[group.Key] = group.Select(e => e.ErrorMessage).ToArray();
            }

            return new ErrorMessage()
            {
                Success = false,
                Message = ParkingLotMessages.ValidationFailed,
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
