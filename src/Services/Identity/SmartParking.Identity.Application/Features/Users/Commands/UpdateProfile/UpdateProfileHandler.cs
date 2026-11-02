using MediatR;
using SmartParking.Identity.Application.Common.Constants;
using SmartParking.Identity.Application.Common.Exceptions;
using SmartParking.Identity.Application.Common.Helpers;
using SmartParking.Identity.Application.Features.Users.Queries.GetProfile;
using SmartParking.Identity.Application.Interfaces.Auth;
using SmartParking.Identity.Application.Interfaces.Storage;
using SmartParking.Identity.Domain.Entities;
using SmartParking.Identity.Domain.Interfaces;

namespace SmartParking.Identity.Application.Features.Users.Commands.UpdateProfile;

/// <summary>
/// Handler updating user profile data including names, phone numbers, avatars, and email modifications with session invalidation.
/// </summary>
public class UpdateProfileHandler : IRequestHandler<UpdateProfileCommand, UserProfileResult>
{
    private static readonly byte[] PngSignature = [0x89, 0x50, 0x4E, 0x47];
    private static readonly byte[] GifSignature = [0x47, 0x49, 0x46];
    private static readonly byte[] RiffSignature = [0x52, 0x49, 0x46, 0x46];
    private static readonly byte[] WebpSignature = [0x57, 0x45, 0x42, 0x50];

    private readonly IUserRepository _userRepository;
    private readonly IStorageService _storageService;
    private readonly IUserSessionService? _userSessionService;

    /// <summary>
    /// Initializes a new instance of the <see cref="UpdateProfileHandler"/> class with user repository, storage service, and session service.
    /// </summary>
    /// <param name="userRepository">Repository for user data persistence.</param>
    /// <param name="storageService">Service managing file storage and avatar blobs.</param>
    /// <param name="userSessionService">Optional service for managing active user sessions.</param>
    public UpdateProfileHandler(
        IUserRepository userRepository,
        IStorageService storageService,
        IUserSessionService? userSessionService = null)
    {
        _userRepository = userRepository;
        _storageService = storageService;
        _userSessionService = userSessionService;
    }

    /// <summary>
    /// Handles the update profile command, validating role permissions, uploading or removing avatars, updating profile details, and revoking sessions if email changes.
    /// </summary>
    /// <param name="request">The update profile command containing updated user data.</param>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>The updated user profile result.</returns>
    public async Task<UserProfileResult> Handle(UpdateProfileCommand request, CancellationToken cancellationToken)
    {
        var user = await _userRepository.GetByIdAsync(request.UserId, cancellationToken)
            ?? throw new NotFoundException(ErrorCodes.UserNotFound, AuthMessages.UserNotFound);

        ValidateRequiredRole(user, request.RequiredRole);

        var (newAvatarUrl, shouldRemoveAvatar) = await ResolveAvatarAsync(user, request, cancellationToken);
        var isEmailChanged = await ApplyEmailChangeAsync(user, request.Email, cancellationToken);

        user.UpdateProfile(request.FullName, request.PhoneNumber, newAvatarUrl, shouldRemoveAvatar);

        _userRepository.Update(user);
        await _userRepository.SaveChangesAsync(cancellationToken);

        await RevokeSessionIfEmailChangedAsync(user.UserId, isEmailChanged, cancellationToken);

        return MapToResult(user);
    }

    /// <summary>
    /// Validates that the target user holds the required role when specified.
    /// </summary>
    /// <param name="user">The user entity to inspect.</param>
    /// <param name="requiredRole">The required role name string.</param>
    private static void ValidateRequiredRole(User user, string? requiredRole)
    {
        if (string.IsNullOrWhiteSpace(requiredRole))
        {
            return;
        }

        var userRole = user.Role?.RoleName ?? string.Empty;
        if (!string.Equals(userRole, requiredRole, StringComparison.OrdinalIgnoreCase))
        {
            throw new ForbiddenException(ErrorCodes.Forbidden, UserMessages.OnlyStaffCanBeManaged);
        }
    }

    /// <summary>
    /// Resolves the updated avatar URL and removal flag based on provided binary data or remote URL.
    /// </summary>
    /// <param name="user">The current user entity.</param>
    /// <param name="request">The update profile command.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A tuple containing the optional new avatar URL and the boolean flag indicating removal.</returns>
    private async Task<(string? AvatarUrl, bool ShouldRemove)> ResolveAvatarAsync(
        User user,
        UpdateProfileCommand request,
        CancellationToken cancellationToken)
    {
        if (request.AvatarData != null && request.AvatarData.Length > 0)
        {
            var uploadedUrl = await UploadAvatarBinaryAsync(user, request.AvatarData, cancellationToken);
            return (uploadedUrl, false);
        }

        if (!string.IsNullOrWhiteSpace(request.AvatarUrl))
        {
            var validatedUrl = await ProcessAvatarUrlAsync(user, request.AvatarUrl.Trim(), cancellationToken);
            return (validatedUrl, false);
        }

        if (request.RemoveAvatar && !string.IsNullOrWhiteSpace(user.AvatarUrl))
        {
            await _storageService.DeleteFileByUrlAsync(user.AvatarUrl, cancellationToken);
        }

        return (null, request.RemoveAvatar);
    }

    /// <summary>
    /// Uploads raw avatar binary bytes to storage after deleting any existing avatar file.
    /// </summary>
    /// <param name="user">The user entity receiving the avatar.</param>
    /// <param name="avatarData">The raw image byte array.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The newly generated storage URL.</returns>
    private async Task<string> UploadAvatarBinaryAsync(User user, byte[] avatarData, CancellationToken cancellationToken)
    {
        var extension = DetectImageExtension(avatarData);
        var contentType = GetContentType(extension);
        var fileName = $"{user.UserId}_{DateTimeOffset.UtcNow.ToUnixTimeSeconds()}.{extension}";

        if (!string.IsNullOrWhiteSpace(user.AvatarUrl))
        {
            await _storageService.DeleteFileByUrlAsync(user.AvatarUrl, cancellationToken);
        }

        try
        {
            return await _storageService.UploadFileAsync(avatarData, fileName, contentType, cancellationToken);
        }
        catch (Exception ex)
        {
            throw new ServiceUnavailableException(ErrorCodes.StorageUnavailable, UserMessages.ImageStorageFailed, null, ex);
        }
    }

    /// <summary>
    /// Validates an HTTPS avatar URL and removes any previous different avatar from storage.
    /// </summary>
    /// <param name="user">The user entity.</param>
    /// <param name="avatarUrl">The HTTPS avatar URL string.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The validated avatar URL.</returns>
    private async Task<string> ProcessAvatarUrlAsync(User user, string avatarUrl, CancellationToken cancellationToken)
    {
        if (!Uri.TryCreate(avatarUrl, UriKind.Absolute, out var parsedUri) || parsedUri.Scheme != Uri.UriSchemeHttps)
        {
            throw new BusinessRuleException(ErrorCodes.ValidationFailed, UserMessages.InvalidAvatarUrl);
        }

        if (!string.IsNullOrWhiteSpace(user.AvatarUrl) &&
            !string.Equals(user.AvatarUrl, avatarUrl, StringComparison.OrdinalIgnoreCase))
        {
            await _storageService.DeleteFileByUrlAsync(user.AvatarUrl, cancellationToken);
        }

        return avatarUrl;
    }

    /// <summary>
    /// Validates and applies email changes, ensuring unique email constraints.
    /// </summary>
    /// <param name="user">The user entity to update.</param>
    /// <param name="newEmail">The requested new email address.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>True if the email was changed; otherwise false.</returns>
    private async Task<bool> ApplyEmailChangeAsync(User user, string? newEmail, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(newEmail) ||
            string.Equals(user.Email, newEmail, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var normalizedEmail = newEmail.Trim().ToLowerInvariant();
        var existingWithEmail = await _userRepository.GetByEmailAsync(normalizedEmail, cancellationToken);
        if (existingWithEmail != null && existingWithEmail.UserId != user.UserId)
        {
            throw new ConflictException(ErrorCodes.EmailAlreadyInUse, AuthMessages.EmailAlreadyInUse);
        }

        user.UpdateEmail(normalizedEmail);
        return true;
    }

    /// <summary>
    /// Revokes active user sessions when the user email address has been modified.
    /// </summary>
    /// <param name="userId">The unique identifier of the user.</param>
    /// <param name="isEmailChanged">Flag indicating whether the email was changed.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    private async Task RevokeSessionIfEmailChangedAsync(Guid userId, bool isEmailChanged, CancellationToken cancellationToken)
    {
        if (isEmailChanged && _userSessionService != null)
        {
            await _userSessionService.RevokeSessionAsync(userId, cancellationToken);
        }
    }

    /// <summary>
    /// Maps a persisted user entity to a standard UserProfileResult DTO.
    /// </summary>
    /// <param name="user">The user entity to map.</param>
    /// <returns>The populated UserProfileResult.</returns>
    private static UserProfileResult MapToResult(User user)
    {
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

    /// <summary>
    /// Detects file format extension from byte signature magic numbers.
    /// </summary>
    /// <param name="bytes">Raw image bytes.</param>
    /// <returns>Detected extension string ("png", "gif", "webp", or fallback "jpg").</returns>
    private static string DetectImageExtension(byte[] bytes)
    {
        ReadOnlySpan<byte> span = bytes;
        if (span.StartsWith(PngSignature))
        {
            return "png";
        }

        if (span.StartsWith(GifSignature))
        {
            return "gif";
        }

        if (span.Length >= 12 && span.StartsWith(RiffSignature) && span.Slice(8, 4).SequenceEqual(WebpSignature))
        {
            return "webp";
        }

        return "jpg";
    }

    /// <summary>
    /// Maps file extension to standard MIME content type.
    /// </summary>
    /// <param name="extension">Image extension string.</param>
    /// <returns>MIME type string.</returns>
    private static string GetContentType(string extension) => extension.ToLowerInvariant() switch
    {
        "png" => "image/png",
        "gif" => "image/gif",
        "webp" => "image/webp",
        _ => "image/jpeg"
    };
}
