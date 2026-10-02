namespace SmartParking.Application.Common.Enums;

public enum ErrorCode
{
    Success = 0,
    UnknownError = 9999,
    ValidationError = 1001,
    NotFound = 1002,
    Unauthorized = 1003,
    Forbidden = 1004,
    Conflict = 1005,
    BadRequest = 1006
}
