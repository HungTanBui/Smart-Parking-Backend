using System.Security.Cryptography;
using MediatR;
using Microsoft.Extensions.Logging;
using SmartParking.Payment.Application.Common.Constants;
using SmartParking.Payment.Application.Common.Exceptions;
using SmartParking.Payment.Application.Common.Interfaces;
using SmartParking.Payment.Application.DTOs;
using SmartParking.Payment.Domain.Interfaces;

namespace SmartParking.Payment.Application.Features.Wallet.Commands.ForgotWalletPin;

/// <summary>
/// Xử lý yêu cầu gửi mã OTP để đặt lại mã PIN ví qua Email hoặc SMS.
/// </summary>
public class ForgotWalletPinCommandHandler : IRequestHandler<ForgotWalletPinCommand, ForgotWalletPinResponseDto>
{
    private readonly IWalletRepository _walletRepository;
    private readonly IWalletOtpService _otpService;
    private readonly IWalletEmailService _emailService;
    private readonly IWalletSmsService _smsService;
    private readonly IUserContactGateway _userContactGateway;
    private readonly ILogger<ForgotWalletPinCommandHandler> _logger;

    public ForgotWalletPinCommandHandler(
        IWalletRepository walletRepository,
        IWalletOtpService otpService,
        IWalletEmailService emailService,
        IWalletSmsService smsService,
        IUserContactGateway userContactGateway,
        ILogger<ForgotWalletPinCommandHandler> logger)
    {
        _walletRepository = walletRepository;
        _otpService = otpService;
        _emailService = emailService;
        _smsService = smsService;
        _userContactGateway = userContactGateway;
        _logger = logger;
    }

    /// <summary>
    /// Generates and sends a one-time password (OTP) via email or SMS to reset the user's wallet PIN.
    /// </summary>
    /// <param name="request">The command specifying the user identifier and delivery channel.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The delivery channel, masked destination contact, and OTP expiration duration.</returns>
    public async Task<ForgotWalletPinResponseDto> Handle(ForgotWalletPinCommand request, CancellationToken cancellationToken)
    {
        var wallet = await _walletRepository.GetByUserIdAsync(request.UserId, cancellationToken);
        if (wallet == null)
        {
            throw new NotFoundException(PaymentMessages.WalletNotFound, ErrorCodes.CODE_WALLET_NOT_FOUND);
        }

        var isEmail = request.Channel.Equals("Email", StringComparison.OrdinalIgnoreCase);
        var isSms = request.Channel.Equals("Sms", StringComparison.OrdinalIgnoreCase);

        if (!isEmail && !isSms)
        {
            throw new BadRequestException(PaymentMessages.OtpChannelNotSupported, ErrorCodes.CODE_OTP_CHANNEL_NOT_SUPPORTED);
        }

        string targetContact = string.Empty;
        string fullName = request.UserFullNameFromToken ?? "Quý khách";

        // The OTP resets the PIN, so it may only go to contact data owned by the account, never to a client value.
        var accountContact = await _userContactGateway.GetUserContactAsync(request.UserId, cancellationToken);

        if (isEmail)
        {
            if (accountContact != null && !string.IsNullOrWhiteSpace(accountContact.Email))
            {
                targetContact = accountContact.Email.Trim().ToLowerInvariant();
                fullName = string.IsNullOrWhiteSpace(accountContact.FullName) ? fullName : accountContact.FullName;
            }
            else if (!string.IsNullOrWhiteSpace(request.UserEmailFromToken))
            {
                targetContact = request.UserEmailFromToken.Trim().ToLowerInvariant();
            }

            if (string.IsNullOrWhiteSpace(targetContact))
            {
                throw new BadRequestException(PaymentMessages.NoContactInfoFound, ErrorCodes.CODE_NO_CONTACT_INFO);
            }
        }
        else // Sms
        {
            if (accountContact != null && !string.IsNullOrWhiteSpace(accountContact.PhoneNumber))
            {
                targetContact = accountContact.PhoneNumber.Trim();
                fullName = string.IsNullOrWhiteSpace(accountContact.FullName) ? fullName : accountContact.FullName;
            }

            if (string.IsNullOrWhiteSpace(targetContact))
            {
                throw new BadRequestException(PaymentMessages.NoContactInfoFound, ErrorCodes.CODE_NO_CONTACT_INFO);
            }
        }

        // Tạo mã OTP ngẫu nhiên 6 chữ số
        var otpCode = RandomNumberGenerator.GetInt32(100000, 1000000).ToString();
        var expiry = TimeSpan.FromMinutes(10);

        await _otpService.SaveOtpAsync(request.UserId, otpCode, expiry, cancellationToken);

        var channelName = isEmail ? "Email" : "Sms";
        var maskedContact = MaskContact(targetContact, isEmail);

        if (isEmail)
        {
            await _emailService.SendPinResetOtpEmailAsync(targetContact, fullName, otpCode, cancellationToken);
        }
        else
        {
            await _smsService.SendPinResetOtpSmsAsync(targetContact, otpCode, cancellationToken);
        }

        _logger.LogInformation(
            "Đã phát sinh mã OTP đặt lại mã PIN cho người dùng {UserId} qua kênh {Channel} ({MaskedContact})",
            request.UserId, channelName, maskedContact);

        return new ForgotWalletPinResponseDto(
            Channel: channelName,
            SentTo: maskedContact,
            ExpiresInSeconds: (int)expiry.TotalSeconds);
    }

    private static string MaskContact(string contact, bool isEmail)
    {
        if (string.IsNullOrWhiteSpace(contact)) return string.Empty;

        if (isEmail)
        {
            var parts = contact.Split('@');
            if (parts.Length != 2) return contact;
            var name = parts[0];
            var domain = parts[1];

            if (name.Length <= 2)
            {
                return $"{name[0]}*@{domain}";
            }

            return $"{name[0]}***{name[^1]}@{domain}";
        }

        // Phone: 0987654321 -> 09****4321
        if (contact.Length <= 4) return contact;
        var prefix = contact[..2];
        var suffix = contact[^4..];
        return $"{prefix}****{suffix}";
    }
}

