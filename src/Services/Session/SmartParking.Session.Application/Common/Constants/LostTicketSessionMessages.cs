namespace SmartParking.Session.Application.Common.Constants;

/// <summary>Messages for lost-ticket document handling.</summary>
public static partial class SessionMessages
{
    /// <summary>Explains that monthly pass users must use their pass code.</summary>
    public const string MonthlyPassLostTicketNotAllowed = "Xe vé tháng không dùng mất vé, vui lòng nhập mã vé tháng trên ứng dụng của khách.";
    /// <summary>Explains upload image and count requirements.</summary>
    public const string LostTicketDocumentUploadInvalid = "Vui lòng tải lên từ 1 đến 3 ảnh JPEG, PNG hoặc WebP hợp lệ, mỗi ảnh tối đa 5 MB.";
    /// <summary>Explains that documents can only be attached to active sessions.</summary>
    public const string LostTicketSessionInactive = "Phiên gửi xe không còn hoạt động nên không thể tải ảnh mất vé.";
    /// <summary>Requires document ids when a lost-ticket reason is provided.</summary>
    public const string LostTicketDocumentIdsRequired = "Vui lòng đính kèm ít nhất một ảnh giấy tờ khi xác nhận mất vé.";
    /// <summary>Explains that provided document ids are invalid for the session.</summary>
    public const string LostTicketDocumentIdsInvalid = "Ảnh giấy tờ không thuộc phiên gửi xe này hoặc đã bị xóa.";
    /// <summary>Explains that the document is unavailable or expired.</summary>
    public const string LostTicketDocumentNotFound = "Không tìm thấy ảnh giấy tờ mất vé hoặc ảnh đã hết hạn.";
    /// <summary>Explains that lost-ticket document storage is not configured.</summary>
    public const string LostTicketDocumentStorageNotConfigured = "Chưa cấu hình nơi lưu ảnh giấy tờ mất vé (Supabase). Vui lòng báo quản trị.";
    /// <summary>Explains that an identity document photo could not be stored.</summary>
    public const string LostTicketDocumentUploadFailed = "Không lưu được ảnh giấy tờ, vui lòng thử lại hoặc báo quản trị.";
    /// <summary>Explains that an identity document photo could not be read back.</summary>
    public const string LostTicketDocumentViewFailed = "Không xem được ảnh giấy tờ, vui lòng thử lại hoặc báo quản trị.";
    /// <summary>Explains that an expired identity document photo could not be removed.</summary>
    public const string LostTicketDocumentDeleteFailed = "Không xóa được ảnh giấy tờ mất vé, vui lòng thử lại.";
}
