using MediatR;
using SmartParking.Identity.Application.Common.Helpers;
using SmartParking.Identity.Application.Features.Users.Queries.GetProfile;
using SmartParking.Identity.Application.Interfaces.Storage;
using SmartParking.Identity.Domain.Interfaces;

namespace SmartParking.Identity.Application.Features.Users.Commands.UpdateProfile;

public class UpdateProfileHandler : IRequestHandler<UpdateProfileCommand, UserProfileResult>
{
    private readonly IUserRepository _userRepository;
    private readonly ICloudinaryService _cloudinaryService;

    public UpdateProfileHandler(
        IUserRepository userRepository,
        ICloudinaryService cloudinaryService)
    {
        _userRepository = userRepository;
        _cloudinaryService = cloudinaryService;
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
            // 1. Nếu có ảnh cũ trên Cloudinary -> gọi Cloudinary Destroy
            if (!string.IsNullOrWhiteSpace(user.AvatarUrl))
            {
                await _cloudinaryService.DeleteImageByUrlAsync(user.AvatarUrl, cancellationToken);
            }

            // 2. Upload AvatarData (blob) lên Cloudinary -> lấy avatarUrl mới
            var fileName = $"avatar_{user.UserId}_{DateTimeOffset.UtcNow.ToUnixTimeSeconds()}";
            newAvatarUrl = await _cloudinaryService.UploadImageAsync(
                request.AvatarData,
                fileName,
                "smartparking/avatars",
                cancellationToken);
            shouldRemoveAvatar = false;
        }
        else if (shouldRemoveAvatar && !string.IsNullOrWhiteSpace(user.AvatarUrl))
        {
            // Người dùng muốn xóa avatar hiện tại -> gọi Cloudinary Destroy
            await _cloudinaryService.DeleteImageByUrlAsync(user.AvatarUrl, cancellationToken);
        }

        // 3. Lưu thông tin và cập nhật/xóa avatarUrl trong DB
        user.UpdateProfile(request.FullName, request.PhoneNumber, newAvatarUrl, shouldRemoveAvatar);

        _userRepository.Update(user);
        await _userRepository.SaveChangesAsync(cancellationToken);

        // 4. Trả về thông tin UserProfileData kèm avatarUrl mới
        var maskedEmail = EmailMasker.Mask(user.Email);
        var roleName = user.Role?.RoleName ?? "User";

        return new UserProfileResult(
            user.UserId,
            maskedEmail,
            user.FullName,
            user.PhoneNumber,
            roleName,
            user.AvatarUrl
        );
    }
}
