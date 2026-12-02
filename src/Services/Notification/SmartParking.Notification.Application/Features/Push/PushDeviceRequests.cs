using System.Net;
using System.Net.Sockets;
using FluentValidation;
using MediatR;
using SmartParking.Notification.Application.Common;
using SmartParking.Notification.Application.Common.Interfaces;
using SmartParking.Notification.Application.DTOs;
using SmartParking.Notification.Domain.Entities;
using SmartParking.Notification.Domain.Enums;
using SmartParking.Notification.Domain.Interfaces;

namespace SmartParking.Notification.Application.Features.Push;

/// <summary>
/// Validates push endpoints and key encodings, including SSRF protections for Web Push URLs.
/// </summary>
public static class PushEndpointValidator
{
    /// <summary>Maximum allowed Web Push endpoint URL length.</summary>
    public const int MaxEndpointLength = 2048;

    /// <summary>Maximum allowed FCM registration token length.</summary>
    public const int MaxFcmTokenLength = 1024;

    /// <summary>
    /// Validates that a Web Push endpoint is a well-formed HTTPS URL targeting a non-local, non-private host.
    /// </summary>
    /// <param name="endpoint">Candidate Web Push endpoint URL.</param>
    /// <returns>True when the URL satisfies all SSRF and format checks.</returns>
    public static bool IsValidWebPushEndpoint(string? endpoint)
    {
        if (string.IsNullOrWhiteSpace(endpoint))
        {
            return false;
        }

        var trimmed = endpoint.Trim();
        if (trimmed.Length > MaxEndpointLength ||
            !Uri.IsWellFormedUriString(trimmed, UriKind.Absolute) ||
            !Uri.TryCreate(trimmed, UriKind.Absolute, out var uri))
        {
            return false;
        }

        if (!string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase) ||
            !string.IsNullOrEmpty(uri.UserInfo))
        {
            return false;
        }

        var host = uri.DnsSafeHost;
        if (IsLocalHostname(host))
        {
            return false;
        }

        return !IPAddress.TryParse(host, out var ip) || !IsBlockedIpAddress(ip);
    }

    /// <summary>
    /// Validates that a Web Push key or auth secret is a non-empty base64url string.
    /// </summary>
    /// <param name="value">Candidate base64url string.</param>
    /// <returns>True when valid base64url decoding to at least one byte.</returns>
    public static bool IsValidBase64Url(string? value)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Length > 512)
        {
            return false;
        }

        if (value.Contains('+') || value.Contains('/') || value.Contains(' ') || value.Length % 4 == 1)
        {
            return false;
        }

        var standard = value.Replace('-', '+').Replace('_', '/');
        var mod = standard.Length % 4;
        if (mod > 0)
        {
            standard = standard.PadRight(standard.Length + (4 - mod), '=');
        }

        Span<byte> buffer = stackalloc byte[standard.Length];
        return Convert.TryFromBase64String(standard, buffer, out var written) && written > 0;
    }

    /// <summary>
    /// Validates an FCM registration token.
    /// </summary>
    /// <param name="token">Candidate FCM token.</param>
    /// <returns>True when non-empty and within <see cref="MaxFcmTokenLength"/>.</returns>
    public static bool IsValidFcmToken(string? token) =>
        !string.IsNullOrWhiteSpace(token) && token.Trim().Length <= MaxFcmTokenLength;

    private static bool IsLocalHostname(string host) =>
        string.Equals(host, "localhost", StringComparison.OrdinalIgnoreCase) ||
        host.EndsWith(".localhost", StringComparison.OrdinalIgnoreCase) ||
        host.EndsWith(".local", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Determines whether an IP address belongs to loopback, private, link-local, CGNAT, or multicast ranges.
    /// </summary>
    /// <param name="address">Parsed IP address.</param>
    /// <returns>True if the IP address must be rejected for SSRF safety.</returns>
    public static bool IsBlockedIpAddress(IPAddress address)
    {
        var ip = address.IsIPv4MappedToIPv6 ? address.MapToIPv4() : address;
        if (IPAddress.IsLoopback(ip) || ip.Equals(IPAddress.Any) || ip.Equals(IPAddress.IPv6Any))
        {
            return true;
        }

        var bytes = ip.GetAddressBytes();
        if (ip.AddressFamily == AddressFamily.InterNetwork)
        {
            return bytes[0] == 0
                || bytes[0] == 10
                || bytes[0] >= 224
                || (bytes[0] == 100 && bytes[1] is >= 64 and <= 127)
                || (bytes[0] == 169 && bytes[1] == 254)
                || (bytes[0] == 172 && bytes[1] is >= 16 and <= 31)
                || (bytes[0] == 192 && bytes[1] == 168);
        }

        return ip.IsIPv6LinkLocal
            || ip.IsIPv6Multicast
            || ip.IsIPv6SiteLocal
            || (bytes[0] & 0xFE) == 0xFC;
    }
}

/// <summary>
/// Query to retrieve the public Web Push configuration for client subscription.
/// </summary>
public record GetPushConfigQuery : IRequest<PushConfigDto>;

/// <summary>
/// Query to list active push devices registered for the caller.
/// </summary>
/// <param name="UserId">Caller user identifier.</param>
public record GetPushDevicesQuery(Guid UserId) : IRequest<IReadOnlyList<PushDeviceDto>>;

/// <summary>
/// Registers or refreshes a push subscription/device for the caller.
/// </summary>
/// <param name="UserId">Caller user identifier.</param>
/// <param name="Platform">Push platform ("WebPush" or "Fcm").</param>
/// <param name="EndpointOrToken">Web Push endpoint URL or FCM device token.</param>
/// <param name="P256dh">Base64url-encoded P-256 client public key (required for WebPush).</param>
/// <param name="Auth">Base64url-encoded auth secret (required for WebPush).</param>
/// <param name="DeviceName">Optional human-readable device name.</param>
public record RegisterPushDeviceCommand(
    Guid UserId,
    string Platform,
    string EndpointOrToken,
    string? P256dh,
    string? Auth,
    string? DeviceName) : IRequest<PushDeviceDto>;

/// <summary>
/// Deactivates a registered push device owned by the caller.
/// </summary>
/// <param name="UserId">Caller user identifier.</param>
/// <param name="DeviceId">Push device identifier.</param>
public record DeletePushDeviceCommand(Guid UserId, Guid DeviceId) : IRequest;

/// <summary>
/// Deactivates a registered push device matching the given endpoint URL or token for the caller.
/// </summary>
/// <param name="UserId">Caller user identifier.</param>
/// <param name="EndpointOrToken">Web Push endpoint URL or FCM token.</param>
public record UnregisterPushDeviceCommand(Guid UserId, string EndpointOrToken) : IRequest;

/// <summary>
/// Validates <see cref="RegisterPushDeviceCommand"/>.
/// </summary>
public class RegisterPushDeviceCommandValidator : AbstractValidator<RegisterPushDeviceCommand>
{
    /// <summary>
    /// Configures validation rules for push device registration.
    /// </summary>
    public RegisterPushDeviceCommandValidator()
    {
        RuleFor(x => x.UserId).NotEmpty();
        RuleFor(x => x.Platform)
            .Must(BeKnownPlatform)
            .WithMessage("platform phải là WebPush hoặc Fcm.");
        RuleFor(x => x.DeviceName).MaximumLength(200);

        When(x => string.Equals(x.Platform, nameof(PushPlatform.WebPush), StringComparison.OrdinalIgnoreCase), () =>
        {
            RuleFor(x => x.EndpointOrToken)
                .Must(PushEndpointValidator.IsValidWebPushEndpoint)
                .WithMessage("endpointOrToken phải là URL HTTPS hợp lệ và không trỏ đến mạng nội bộ.");
            RuleFor(x => x.P256dh)
                .Must(PushEndpointValidator.IsValidBase64Url)
                .WithMessage("p256dh phải là chuỗi base64url hợp lệ.");
            RuleFor(x => x.Auth)
                .Must(PushEndpointValidator.IsValidBase64Url)
                .WithMessage("auth phải là chuỗi base64url hợp lệ.");
        });

        When(x => string.Equals(x.Platform, nameof(PushPlatform.Fcm), StringComparison.OrdinalIgnoreCase), () =>
        {
            RuleFor(x => x.EndpointOrToken)
                .Must(PushEndpointValidator.IsValidFcmToken)
                .WithMessage("FCM token không được để trống và tối đa 1024 ký tự.");
        });
    }

    /// <summary>
    /// Checks whether the raw platform string matches a known <see cref="PushPlatform"/> name.
    /// </summary>
    /// <param name="platform">Platform string.</param>
    /// <returns>True when it matches a known platform name.</returns>
    public static bool BeKnownPlatform(string? platform) =>
        platform != null && Enum.GetNames<PushPlatform>().Contains(platform, StringComparer.OrdinalIgnoreCase);
}

/// <summary>
/// Validates <see cref="UnregisterPushDeviceCommand"/>.
/// </summary>
public class UnregisterPushDeviceCommandValidator : AbstractValidator<UnregisterPushDeviceCommand>
{
    /// <summary>
    /// Configures validation rules for unregistering by endpoint or token.
    /// </summary>
    public UnregisterPushDeviceCommandValidator()
    {
        RuleFor(x => x.UserId).NotEmpty();
        RuleFor(x => x.EndpointOrToken).NotEmpty().MaximumLength(PushEndpointValidator.MaxEndpointLength);
    }
}

/// <summary>
/// Handles push configuration, device registration, listing, deletion, and unregistration.
/// </summary>
public class PushDeviceHandlers :
    IRequestHandler<GetPushConfigQuery, PushConfigDto>,
    IRequestHandler<GetPushDevicesQuery, IReadOnlyList<PushDeviceDto>>,
    IRequestHandler<RegisterPushDeviceCommand, PushDeviceDto>,
    IRequestHandler<DeletePushDeviceCommand>,
    IRequestHandler<UnregisterPushDeviceCommand>
{
    private readonly INotificationRepository _repository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IPushConfigProvider _configProvider;
    private readonly TimeProvider _clock;

    /// <summary>
    /// Initializes a new instance of <see cref="PushDeviceHandlers"/>.
    /// </summary>
    /// <param name="repository">Notification repository.</param>
    /// <param name="unitOfWork">Unit of work.</param>
    /// <param name="configProvider">Public Web Push configuration provider.</param>
    /// <param name="clock">System clock.</param>
    public PushDeviceHandlers(
        INotificationRepository repository,
        IUnitOfWork unitOfWork,
        IPushConfigProvider configProvider,
        TimeProvider clock)
    {
        _repository = repository;
        _unitOfWork = unitOfWork;
        _configProvider = configProvider;
        _clock = clock;
    }

    /// <summary>
    /// Returns the public Web Push configuration.
    /// </summary>
    /// <param name="request">Query instance.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Public Web Push configuration DTO.</returns>
    public Task<PushConfigDto> Handle(GetPushConfigQuery request, CancellationToken cancellationToken) =>
        Task.FromResult(_configProvider.GetConfig());

    /// <summary>
    /// Returns active push devices owned by the caller.
    /// </summary>
    /// <param name="request">Query containing the caller user id.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Active push devices.</returns>
    // TODO: Add paging or a per-user active device limit instead of returning an unbounded list.
    public async Task<IReadOnlyList<PushDeviceDto>> Handle(GetPushDevicesQuery request, CancellationToken cancellationToken)
    {
        var devices = await _repository.GetActivePushDevicesAsync(request.UserId, cancellationToken);
        return devices.Select(PushDeviceDto.From).ToList();
    }

    /// <summary>
    /// Registers a new push device or refreshes an existing one matching (UserId, TokenHash).
    /// </summary>
    /// <param name="request">Registration command.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The created or updated push device DTO.</returns>
    public async Task<PushDeviceDto> Handle(RegisterPushDeviceCommand request, CancellationToken cancellationToken)
    {
        var platform = Enum.Parse<PushPlatform>(request.Platform, ignoreCase: true);
        var endpointOrToken = request.EndpointOrToken.Trim();
        var tokenHash = UserPushDevice.ComputeHash(endpointOrToken);
        var now = _clock.GetUtcNow().UtcDateTime;

        var existing = await _repository.FindPushDeviceByHashAsync(request.UserId, tokenHash, cancellationToken);
        if (existing is not null)
        {
            existing.Refresh(endpointOrToken, request.P256dh, request.Auth, request.DeviceName, now);
            await _unitOfWork.SaveChangesAsync(cancellationToken);
            return PushDeviceDto.From(existing);
        }

        var device = UserPushDevice.Create(
            request.UserId,
            platform,
            endpointOrToken,
            request.P256dh,
            request.Auth,
            request.DeviceName,
            now);
        _repository.AddPushDevice(device);
        await _unitOfWork.SaveChangesAsync(cancellationToken);
        return PushDeviceDto.From(device);
    }

    /// <summary>
    /// Deactivates a push device if owned by the caller; otherwise throws <see cref="NotFoundException"/>.
    /// </summary>
    /// <param name="request">Delete command.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    public async Task Handle(DeletePushDeviceCommand request, CancellationToken cancellationToken)
    {
        var device = await _repository.GetPushDeviceAsync(request.DeviceId, request.UserId, cancellationToken);
        if (device is null)
        {
            throw new NotFoundException(NotificationMessages.PushDeviceNotFound, NotificationErrorCodes.PushDeviceNotFound);
        }

        device.Deactivate(_clock.GetUtcNow().UtcDateTime);
        await _unitOfWork.SaveChangesAsync(cancellationToken);
    }

    /// <summary>
    /// Deactivates a push device matching the given endpoint or token for the caller if present.
    /// </summary>
    /// <param name="request">Unregister command.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    public async Task Handle(UnregisterPushDeviceCommand request, CancellationToken cancellationToken)
    {
        var tokenHash = UserPushDevice.ComputeHash(request.EndpointOrToken);
        var device = await _repository.FindPushDeviceByHashAsync(request.UserId, tokenHash, cancellationToken);
        if (device is not null && device.IsActive)
        {
            device.Deactivate(_clock.GetUtcNow().UtcDateTime);
            await _unitOfWork.SaveChangesAsync(cancellationToken);
        }
    }
}
