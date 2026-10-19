namespace SmartParking.Identity.Application.Common.Enums
{
    /// <summary>
    /// Error codes enumeration following Project.CleanArchitecture template.
    /// </summary>
    public enum ErrorCode
    {
        None = 0,
        ValidationError = 1,
        NotFound = 2,
        Unauthorized = 3,
        Forbidden = 4,
        Conflict = 5,
        DatabaseError = 6,
        InternalServerError = 7,
        UsernameIsRequired = 8,
        PasswordIsRequired = 9
    }
}
