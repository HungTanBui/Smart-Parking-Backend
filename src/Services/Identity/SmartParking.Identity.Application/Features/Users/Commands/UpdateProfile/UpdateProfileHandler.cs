using MediatR;
using SmartParking.Identity.Application.Common.Helpers;
using SmartParking.Identity.Application.Features.Users.Queries.GetProfile;
using SmartParking.Identity.Application.Interfaces.Storage;
using SmartParking.Identity.Domain.Interfaces;

namespace SmartParking.Identity.Application.Features.Users.Commands.UpdateProfile;

public class UpdateProfileHandler : IRequestHandler<UpdateProfileCommand, UserProfileResult>
{
    private readonly IUserRepository _userRepository;
    private readonly IStorageService _storageService;

    public UpdateProfileHandler(
        IUserRepository userRepository,
        IStorageService storageService)
    {
        _userRepository = userRepository;
        _storageService = storageService;
    }

    public async Task<UserProfileResult> Handle(UpdateProfileCommand request, CancellationToken cancellationToken)
    {
        var user = await _userRepository.GetByIdAsync(request.UserId, cancellationToken);
        if (user == null)
        {
            throw new KeyNotFoundException("Không tìm thấy người dùng trong hệ thống (User not found).");
        }

        string? newAvatarUrl = null;
        var shouldRemoveAvatar = request.RemoveAvatar;

        if (request.AvatarData != null && request.AvatarData.Length > 0)
        {
            // 1. Nếu người dùng đã có ảnh đại diện ban đầu -> Xóa ảnh cũ trên Storage để tránh chiếm dung lượng
            if (!string.IsNullOrWhiteSpace(user.AvatarUrl))
            {
                await _storageService.DeleteFileByUrlAsync(user.AvatarUrl, cancellationToken);
            }

            // 2. Nhận diện định dạng ảnh và tải file mới lên Storage
            var extension = DetectImageExtension(request.AvatarData);
            var contentType = GetContentType(extension);
            var fileName = $"{user.UserId}_{DateTimeOffset.UtcNow.ToUnixTimeSeconds()}.{extension}";

            newAvatarUrl = await _storageService.UploadFileAsync(
                request.AvatarData,
                fileName,
                contentType,
                cancellationToken);

            shouldRemoveAvatar = false;
        }
        else if (!string.IsNullOrWhiteSpace(request.AvatarUrl))
        {
            // Trường hợp cập nhật link ảnh trực tiếp (VD: link ảnh từ OAuth/Google)
            if (!string.IsNullOrWhiteSpace(user.AvatarUrl) &&
                !string.Equals(user.AvatarUrl, request.AvatarUrl, StringComparison.OrdinalIgnoreCase))
            {
                await _storageService.DeleteFileByUrlAsync(user.AvatarUrl, cancellationToken);
            }

            newAvatarUrl = request.AvatarUrl;
            shouldRemoveAvatar = false;
        }
        else if (shouldRemoveAvatar && !string.IsNullOrWhiteSpace(user.AvatarUrl))
        {
            // Người dùng yêu cầu gỡ bỏ ảnh đại diện -> Xóa ảnh trên Storage
            await _storageService.DeleteFileByUrlAsync(user.AvatarUrl, cancellationToken);
        }

        // 3. Cập nhật thông tin và URL ảnh mới vào Database
        if (!string.IsNullOrWhiteSpace(request.Email) &&
            !string.Equals(user.Email, request.Email, StringComparison.OrdinalIgnoreCase))
        {
            var existingWithEmail = await _userRepository.GetByEmailAsync(request.Email.Trim().ToLowerInvariant(), cancellationToken);
            if (existingWithEmail != null && existingWithEmail.UserId != user.UserId)
            {
                throw new InvalidOperationException("Email này đã được sử dụng bởi người dùng khác trong hệ thống.");
            }
            user.UpdateEmail(request.Email);
        }

        user.UpdateProfile(request.FullName, request.PhoneNumber, newAvatarUrl, shouldRemoveAvatar);

        _userRepository.Update(user);
        await _userRepository.SaveChangesAsync(cancellationToken);

        // 4. Trả về kết quả Profile đã cập nhật
        var maskedEmail = EmailMasker.Mask(user.Email);
        var roleName = user.Role?.RoleName ?? "User";

        return new UserProfileResult(
            user.UserId,
            maskedEmail,
            user.FullName,
            user.PhoneNumber,
            roleName,
            user.AvatarUrl,
            user.PasswordLastChanged,
            user.IsVneidVerified
        );
    }

    private static string DetectImageExtension(byte[] bytes)
    {
        if (bytes.Length >= 3 && bytes[0] == 0xFF && bytes[1] == 0xD8 && bytes[2] == 0xFF)
            return "jpg";
        if (bytes.Length >= 8 && bytes[0] == 0x89 && bytes[1] == 0x50 && bytes[2] == 0x4E && bytes[3] == 0x47)
            return "png";
        if (bytes.Length >= 6 && bytes[0] == 0x47 && bytes[1] == 0x49 && bytes[2] == 0x46)
            return "gif";
        if (bytes.Length >= 12 && bytes[0] == 0x52 && bytes[1] == 0x49 && bytes[2] == 0x46 && bytes[3] == 0x46 &&
            bytes[8] == 0x57 && bytes[9] == 0x45 && bytes[10] == 0x42 && bytes[11] == 0x50)
            return "webp";

        return "jpg";
    }

    private static string GetContentType(string extension) => extension.ToLowerInvariant() switch
    {
        "png" => "image/png",
        "gif" => "image/gif",
        "webp" => "image/webp",
        _ => "image/jpeg"
    };
}
