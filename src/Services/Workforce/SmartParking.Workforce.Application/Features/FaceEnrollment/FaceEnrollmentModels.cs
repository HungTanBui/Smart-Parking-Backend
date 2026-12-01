using SmartParking.Workforce.Application.Features.Shifts;
using SmartParking.Shared.Contracts.Errors;

namespace SmartParking.Workforce.Application.Features.FaceEnrollment;

/// <summary>Extra codes and messages of the face enrollment flow (the shared ones live in ShiftMessages).</summary>
public static class FaceEnrollmentMessages
{
    public const string EnrollmentNotFoundCode = "FACE_ENROLLMENT_NOT_FOUND";
    public const string AlreadyReviewedCode = "FACE_ENROLLMENT_ALREADY_REVIEWED";

    public const string EnrollmentNotFound = "Không tìm thấy đăng ký khuôn mặt.";
    public const string AlreadyReviewed = "Đăng ký khuôn mặt này đã được xử lý.";
    public const string NotConfigured = "Chức năng chấm công bằng khuôn mặt chưa được cấu hình trên máy chủ.";
    public const string ImagesRequired = "Cần từ 2 đến 6 khung hình.";
    public const string ImageRequired = "Thiếu ảnh khuôn mặt.";
    public const string ImageTooLarge = "Mỗi ảnh tối đa 2 MB.";
    public const string ChallengeInvalid = "Hướng quay đầu không hợp lệ (turnLeft hoặc turnRight).";
    public const string RejectReasonRequired = "Vui lòng nhập lý do từ chối (tối đa 500 ký tự).";
    public const string PoseChecked = "Đã kiểm tra tư thế.";
}

/// <summary>The face service is down or not configured – 500 with FACE_SERVICE_UNAVAILABLE.</summary>
public sealed class FaceServiceUnavailableException(string message = ShiftMessages.FaceServiceUnavailable)
    : Exception(message), IAppError
{
    public ErrorKind Kind => ErrorKind.ServerError;

    public string ErrorCode => ShiftMessages.FaceServiceUnavailableCode;

    public string? ErrorField => null;
}

/// <summary>A staff member's own enrollment status (the latest enrollment).</summary>
public sealed record FaceEnrollmentInfoDto(
    Guid Id,
    string Status,
    DateTime CreatedAt,
    DateTime? ReviewedAt,
    string? RejectReason,
    bool HasApprovedTemplate);

/// <summary>An enrollment as the lot manager reviews it, with the decrypted enrollment photo(s).</summary>
/// <param name="Id">The face enrollment identifier.</param>
/// <param name="StaffUserId">The staff member who submitted the photos.</param>
/// <param name="StaffName">The staff member's display name.</param>
/// <param name="CreatedAt">The UTC creation timestamp.</param>
/// <param name="ConsentAt">The UTC consent timestamp.</param>
/// <param name="Photos">The decrypted enrollment photo data URLs.</param>
public sealed record ManagerFaceEnrollmentDto(
    Guid Id,
    Guid StaffUserId,
    string? StaffName,
    DateTime CreatedAt,
    DateTime ConsentAt,
    IReadOnlyList<string> Photos);

/// <summary>Pose check answer passed through to the capture screen.</summary>
public sealed record FacePoseDto(
    bool FaceFound,
    string? Issue,
    double? Yaw,
    bool Frontal,
    FacePoseBoxDto? Box,
    int ImageWidth,
    int ImageHeight);

public sealed record FacePoseBoxDto(double X, double Y, double Width, double Height);

/// <summary>Validation helpers shared by the face use cases.</summary>
public static class FaceImageRules
{
    public const int MaxImageBytes = 2 * 1024 * 1024;

    public static bool IsValidChallenge(string? challenge) =>
        challenge is null or "turnLeft" or "turnRight";

    /// <summary>A data URL or plain base64 whose decoded size is at most 2 MB (estimated from the length).</summary>
    public static bool IsSmallEnough(string? image)
    {
        if (string.IsNullOrWhiteSpace(image))
        {
            return false;
        }

        var comma = image.IndexOf(',');
        var payload = image.StartsWith("data:", StringComparison.OrdinalIgnoreCase) && comma >= 0
            ? image.AsSpan(comma + 1)
            : image.AsSpan();
        return payload.Length / 4L * 3L <= MaxImageBytes;
    }
}
