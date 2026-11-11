using MediatR;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using SmartParking.Identity.Application.Common.Constants;
using SmartParking.Identity.Application.Common.Exceptions;
using SmartParking.Identity.Application.Common.Helpers;
using SmartParking.Identity.Application.Common.Interfaces;
using SmartParking.Identity.Application.Features.Users.Queries.GetProfile;
using SmartParking.Identity.Application.Interfaces.Storage;
using SmartParking.Identity.Domain.Entities;
using SmartParking.Identity.Domain.Interfaces;

namespace SmartParking.Identity.Application.Features.Users.Commands.UpdateProfile;

/// <summary>
/// Handler updating user profile data (name, phone, avatar). Staff edits by a Manager are limited to the manager's lots,
/// and the email is never changed here.
/// </summary>
public class UpdateProfileHandler : IRequestHandler<UpdateProfileCommand, UserProfileResult>
{
    private static readonly byte[] JpegSignature = [0xFF, 0xD8, 0xFF];
    private static readonly byte[] PngSignature = [0x89, 0x50, 0x4E, 0x47];
    private static readonly byte[] GifSignature = [0x47, 0x49, 0x46];
    private static readonly byte[] RiffSignature = [0x52, 0x49, 0x46, 0x46];
    private static readonly byte[] WebpSignature = [0x57, 0x45, 0x42, 0x50];

    // Google profile pictures; any other external host could be used for tracking or to point at someone else's file.
    private static readonly HashSet<string> AllowedExternalAvatarHosts = new(StringComparer.OrdinalIgnoreCase)
    {
        "lh3.googleusercontent.com"
    };

    private readonly IUserRepository _userRepository;
    private readonly IStorageService _storageService;
    private readonly IStaffAssignmentGrpcGateway? _staffAssignmentGateway;
    private readonly ILogger<UpdateProfileHandler> _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="UpdateProfileHandler"/> class.
    /// </summary>
    /// <param name="userRepository">Repository for user data persistence.</param>
    /// <param name="storageService">Service managing file storage and avatar blobs.</param>
    /// <param name="staffAssignmentGateway">Gateway to the Parking service, needed when a Manager edits a staff member.</param>
    /// <param name="logger">Optional logger.</param>
    public UpdateProfileHandler(
        IUserRepository userRepository,
        IStorageService storageService,
        IStaffAssignmentGrpcGateway? staffAssignmentGateway = null,
        ILogger<UpdateProfileHandler>? logger = null)
    {
        _userRepository = userRepository;
        _storageService = storageService;
        _staffAssignmentGateway = staffAssignmentGateway;
        _logger = logger ?? NullLogger<UpdateProfileHandler>.Instance;
    }

    /// <summary>
    /// Handles the update profile command: checks the role and lot scope, rejects email changes, uploads the new avatar,
    /// saves the user, and only then removes the previous avatar file.
    /// </summary>
    /// <param name="request">The update profile command containing updated user data.</param>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>The updated user profile result.</returns>
    public async Task<UserProfileResult> Handle(UpdateProfileCommand request, CancellationToken cancellationToken)
    {
        var user = await _userRepository.GetByIdAsync(request.UserId, cancellationToken)
            ?? throw new NotFoundException(ErrorCodes.UserNotFound, AuthMessages.UserNotFound);

        ValidateRequiredRole(user, request.RequiredRole);
        await EnsureManagerScopeAsync(user, request.ActingManagerUserId, cancellationToken);
        EnsureEmailUnchanged(user, request.Email);

        var previousAvatarUrl = user.AvatarUrl;
        var (newAvatarUrl, shouldRemoveAvatar) = await ResolveAvatarAsync(user, request, cancellationToken);

        user.UpdateProfile(request.FullName, request.PhoneNumber, newAvatarUrl, shouldRemoveAvatar);

        _userRepository.Update(user);
        await _userRepository.SaveChangesAsync(cancellationToken);

        var avatarReplaced = newAvatarUrl != null &&
            !string.Equals(previousAvatarUrl, newAvatarUrl, StringComparison.OrdinalIgnoreCase);
        if (avatarReplaced || shouldRemoveAvatar)
        {
            await DeleteOwnedAvatarAsync(user.UserId, previousAvatarUrl, cancellationToken);
        }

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
    /// Ensures a Manager only edits staff who currently work at a lot that manager runs.
    /// </summary>
    /// <param name="user">The target staff user.</param>
    /// <param name="actingManagerUserId">The manager making the change, or null for Admin and self edits.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    private async Task EnsureManagerScopeAsync(User user, Guid? actingManagerUserId, CancellationToken cancellationToken)
    {
        if (actingManagerUserId is not { } managerId)
        {
            return;
        }

        if (_staffAssignmentGateway == null)
        {
            // Without the Parking lookup we cannot prove the staff is in scope, so deny rather than allow.
            throw new ServiceUnavailableException(ErrorCodes.ServiceUnavailable, UserMessages.StaffAssignmentLookupFailed);
        }

        var assignments = await _staffAssignmentGateway.GetActiveAssignmentsForStaffAsync(user.UserId, cancellationToken);
        if (!assignments.Any(a => a.LotManagerUserId == managerId))
        {
            throw new ForbiddenException(ErrorCodes.Forbidden, UserMessages.StaffNotInManagedLot);
        }
    }

    /// <summary>
    /// Rejects any email different from the current one; changing email needs proof of the new mailbox.
    /// </summary>
    /// <param name="user">The target user.</param>
    /// <param name="requestedEmail">The email sent by the client, if any.</param>
    private static void EnsureEmailUnchanged(User user, string? requestedEmail)
    {
        if (string.IsNullOrWhiteSpace(requestedEmail) ||
            string.Equals(user.Email, requestedEmail.Trim(), StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        throw new BusinessRuleException(ErrorCodes.EmailChangeNotAllowed, UserMessages.StaffEmailChangeNotAllowed, "email");
    }

    /// <summary>
    /// Resolves the new avatar URL and removal flag. Nothing is deleted here; the old file goes only after the save.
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
            return (ValidateAvatarUrl(request.AvatarUrl.Trim()), false);
        }

        return (null, request.RemoveAvatar && !string.IsNullOrWhiteSpace(user.AvatarUrl));
    }

    /// <summary>
    /// Uploads raw avatar bytes to storage.
    /// </summary>
    /// <param name="user">The user entity receiving the avatar.</param>
    /// <param name="avatarData">The raw image byte array.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The newly generated storage URL.</returns>
    private async Task<string> UploadAvatarBinaryAsync(User user, byte[] avatarData, CancellationToken cancellationToken)
    {
        var extension = DetectImageExtension(avatarData)
            ?? throw new BusinessRuleException(ErrorCodes.ValidationFailed, UserMessages.UnsupportedImageFormat, "avatar");
        var contentType = GetContentType(extension);
        var fileName = $"{user.UserId}_{DateTimeOffset.UtcNow.ToUnixTimeSeconds()}.{extension}";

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
    /// Accepts an avatar URL only over HTTPS and only on our storage or a Google profile picture host.
    /// </summary>
    /// <param name="avatarUrl">The HTTPS avatar URL string.</param>
    /// <returns>The validated avatar URL.</returns>
    private string ValidateAvatarUrl(string avatarUrl)
    {
        if (!Uri.TryCreate(avatarUrl, UriKind.Absolute, out var parsedUri) || parsedUri.Scheme != Uri.UriSchemeHttps)
        {
            throw new BusinessRuleException(ErrorCodes.ValidationFailed, UserMessages.InvalidAvatarUrl);
        }

        var isOwnStorage = _storageService.GetFilePathFromUrl(avatarUrl) != null;
        if (!isOwnStorage && !AllowedExternalAvatarHosts.Contains(parsedUri.Host))
        {
            throw new BusinessRuleException(ErrorCodes.ValidationFailed, UserMessages.InvalidAvatarUrl);
        }

        return avatarUrl;
    }

    /// <summary>
    /// Deletes the previous avatar file when it is in our storage and belongs to this user. A failure is only logged,
    /// because the profile is already saved and an orphan file is harmless.
    /// </summary>
    /// <param name="userId">The owner of the avatar.</param>
    /// <param name="avatarUrl">The previous avatar URL.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    private async Task DeleteOwnedAvatarAsync(Guid userId, string? avatarUrl, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(avatarUrl))
        {
            return;
        }

        var path = _storageService.GetFilePathFromUrl(avatarUrl);
        if (path == null || !IsOwnedAvatarPath(path, userId))
        {
            _logger.LogInformation("Previous avatar of user {UserId} is not a file owned by this user; not deleting it.", userId);
            return;
        }

        try
        {
            await _storageService.DeleteFileByUrlAsync(avatarUrl, cancellationToken);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Could not delete the previous avatar of user {UserId}.", userId);
        }
    }

    /// <summary>
    /// Checks that a storage path follows this user's avatar naming: "{userId}_..." (current uploads) or "{userId}/...".
    /// </summary>
    /// <param name="path">Bucket-relative file path.</param>
    /// <param name="userId">The expected owner.</param>
    /// <returns>True when the file belongs to the user.</returns>
    private static bool IsOwnedAvatarPath(string path, Guid userId)
    {
        var id = userId.ToString();
        return path.StartsWith($"{id}_", StringComparison.OrdinalIgnoreCase) ||
               path.StartsWith($"{id}/", StringComparison.OrdinalIgnoreCase);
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
    /// Detects the image format from its magic bytes.
    /// </summary>
    /// <param name="bytes">Raw image bytes.</param>
    /// <returns>"jpg", "png", "gif" or "webp"; null when the bytes are not a supported image.</returns>
    private static string? DetectImageExtension(byte[] bytes)
    {
        ReadOnlySpan<byte> span = bytes;
        if (span.StartsWith(JpegSignature))
        {
            return "jpg";
        }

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

        return null;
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
