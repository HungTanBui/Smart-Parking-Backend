using System.Security.Cryptography;
using MediatR;
using SmartParking.Identity.Application.Common.Constants;
using SmartParking.Identity.Application.Common.Exceptions;
using SmartParking.Identity.Application.Common.Interfaces;
using SmartParking.Identity.Application.Interfaces.Auth;
using SmartParking.Identity.Application.Interfaces.Mail;
using SmartParking.Identity.Domain.Constants;
using SmartParking.Identity.Domain.Entities;
using SmartParking.Identity.Domain.Interfaces;

namespace SmartParking.Identity.Application.Features.Auth.Commands.VneidLogin;

public class VneidLoginHandler : IRequestHandler<VneidLoginCommand, VneidLoginResult>
{
    public static readonly TimeSpan EmailCodeLifetime = TimeSpan.FromMinutes(10);
    public static readonly TimeSpan EmailCodeResendCooldown = TimeSpan.FromSeconds(60);
    public const int MaxEmailCodeAttempts = 5;
    public const int MaxEmailCodeSends = 5;
    public const string AttemptsCounter = "attempts";
    public const string SendsCounter = "sends";

    private readonly IVneidClient _vneidClient;
    private readonly IVneidPendingStore _pendingStore;
    private readonly IUserRepository _userRepository;
    private readonly IAuthTokenIssuer _authTokenIssuer;
    private readonly IEmailService _emailService;
    private readonly IUserSessionService _sessionService;
    private readonly TimeProvider _time;
    private readonly IVehicleSyncGateway _vehicleSync;

    /// <summary>
    /// Creates the VNeID login handler.
    /// </summary>
    /// <param name="vneidClient">OpenID Connect client that exchanges the code for a verified identity.</param>
    /// <param name="pendingStore">Store of tickets for citizens who still have to verify an email.</param>
    /// <param name="userRepository">User repository.</param>
    /// <param name="authTokenIssuer">Issues the system access and refresh tokens.</param>
    /// <param name="emailService">Sends the 6-digit email verification code.</param>
    /// <param name="sessionService">Revokes sessions of a taken-over account.</param>
    /// <param name="time">Clock used for code and ticket expiry.</param>
    /// <param name="vehicleSync">Adds the citizen's own VNeID vehicles to the account after sign-in.</param>
    public VneidLoginHandler(
        IVneidClient vneidClient,
        IVneidPendingStore pendingStore,
        IUserRepository userRepository,
        IAuthTokenIssuer authTokenIssuer,
        IEmailService emailService,
        IUserSessionService sessionService,
        TimeProvider time,
        IVehicleSyncGateway vehicleSync)
    {
        _vneidClient = vneidClient;
        _pendingStore = pendingStore;
        _userRepository = userRepository;
        _authTokenIssuer = authTokenIssuer;
        _emailService = emailService;
        _sessionService = sessionService;
        _time = time;
        _vehicleSync = vehicleSync;
    }

    /// <summary>
    /// Signs a citizen in with VNeID. A known citizen gets tokens at once; a new citizen gets a ticket,
    /// then proves an email with a mailed code before the account is created or linked.
    /// </summary>
    /// <param name="request">The VNeID authorization code data, or a ticket with an email and optional code.</param>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>Tokens when signed in, otherwise the ticket, whether a code was sent and when the ticket expires.</returns>
    public async Task<VneidLoginResult> Handle(VneidLoginCommand request, CancellationToken cancellationToken)
    {
        User? user;
        VneidUserInfo info;
        if (!string.IsNullOrWhiteSpace(request.Ticket))
        {
            var pending = await _pendingStore.GetAsync(request.Ticket, cancellationToken)
                ?? throw new BusinessRuleException(ErrorCodes.VneidTicketExpired, ErrorCodes.MSG_VNEID_TICKET_EXPIRED);
            var email = Normalize(request.Email)!;

            if (request.EmailCode == null)
            {
                await SendEmailCodeAsync(request.Ticket, pending, email, cancellationToken);
                return new VneidLoginResult(null, request.Ticket, EmailCodeSent: true, TicketExpiresAt: _time.GetUtcNow() + VneidPendingLogin.Lifetime);
            }

            await VerifyEmailCodeAsync(request.Ticket, pending, email, request.EmailCode, cancellationToken);
            await _pendingStore.RemoveAsync(request.Ticket, cancellationToken);
            info = pending.Info;
            user = await SignUpWithVerifiedEmailAsync(info, email, cancellationToken);
        }
        else
        {
            info = await _vneidClient.ExchangeCodeAsync(
                request.Code!, request.CodeVerifier!, request.RedirectUri!, request.Nonce!, cancellationToken);

            user = await _userRepository.GetByVneidSubjectAsync(info.Subject, cancellationToken);
            if (user is { IsDeleted: true })
            {
                user = null;
            }

            if (user == null)
            {
                // Never match accounts by phone or by an IdP email: profile phones are unverified,
                // so a new citizen always proves an email with a mailed code (or links from the profile page)
                var ticket = await _pendingStore.CreateAsync(info, cancellationToken);
                return new VneidLoginResult(null, ticket, TicketExpiresAt: _time.GetUtcNow() + VneidPendingLogin.Lifetime);
            }
        }

        if (!user.Status)
        {
            throw new ForbiddenException(ErrorCodes.AccountDeactivated, ErrorCodes.MSG_ACCOUNT_DEACTIVATED);
        }

        // Citizen's own vehicles: plates already registered are skipped by the Vehicle service
        if (info.Vehicles is { Count: > 0 } vehicles)
        {
            await _vehicleSync.SyncVneidVehiclesAsync(user.UserId, vehicles, cancellationToken);
        }

        var login = await _authTokenIssuer.IssueAsync(user, request.IpAddress, request.DeviceInfo, cancellationToken);
        return new VneidLoginResult(login, null);
    }

    /// <summary>
    /// Mails a new 6-digit code for the ticket, enforcing the resend wait and the per-ticket send cap.
    /// </summary>
    /// <param name="ticket">Pending login ticket.</param>
    /// <param name="pending">Pending login data.</param>
    /// <param name="email">Normalized email that will receive the code.</param>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    private async Task SendEmailCodeAsync(string ticket, VneidPendingLogin pending, string email, CancellationToken cancellationToken)
    {
        // Limits are per ticket, whatever the email, and checked atomically so parallel requests cannot share one slot
        var now = _time.GetUtcNow();
        if (!await _pendingStore.TryStartCooldownAsync(ticket, EmailCodeResendCooldown, cancellationToken))
        {
            var left = pending.CodeSentAt is { } sentAt ? EmailCodeResendCooldown - (now - sentAt) : EmailCodeResendCooldown;
            var wait = Math.Max(1, (int)Math.Ceiling(left.TotalSeconds));
            throw new TooManyRequestsException(ErrorCodes.VerificationCodeResendTooSoon, string.Format(AuthMessages.VneidEmailCodeResendWait, wait));
        }

        if (await _pendingStore.IncrementAsync(ticket, SendsCounter, cancellationToken) > MaxEmailCodeSends)
        {
            await _pendingStore.RemoveAsync(ticket, cancellationToken);
            throw new TooManyRequestsException(ErrorCodes.VerificationCodeTooManySends, AuthMessages.VneidEmailCodeTooManySends);
        }

        var code = RandomNumberGenerator.GetInt32(0, 1_000_000).ToString("D6");
        try
        {
            await _emailService.SendVerificationEmailAsync(email, pending.Info.FullName, code, cancellationToken);
        }
        catch (Exception ex) when (ex is not IdentityException
            && (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested))
        {
            throw new ServiceUnavailableException(
                ErrorCodes.VerificationCodeFailedToSend,
                "Không thể gửi mã xác thực tới email lúc này. Vui lòng thử lại sau.",
                null,
                ex);
        }
        // Each code restarts the ticket so a user acting in time is never cut off (WCAG 2.2.1)
        await _pendingStore.ExtendAsync(ticket, pending with
        {
            Email = email,
            EmailCode = code,
            CodeExpiresAt = now + EmailCodeLifetime,
            CodeSentAt = now
        }, cancellationToken);
    }

    /// <summary>
    /// Checks the mailed code; the attempt is counted before comparing, and the ticket is dropped after too many wrong codes.
    /// </summary>
    /// <param name="ticket">Pending login ticket.</param>
    /// <param name="pending">Pending login data holding the expected code.</param>
    /// <param name="email">Normalized email the code was sent to.</param>
    /// <param name="code">Code typed by the user.</param>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    private async Task VerifyEmailCodeAsync(string ticket, VneidPendingLogin pending, string email, string code, CancellationToken cancellationToken)
    {
        // Count the attempt before comparing: a verified email can take over the account that owns it,
        // and a read-then-write counter would let parallel guesses through
        var attempts = await _pendingStore.IncrementAsync(ticket, AttemptsCounter, cancellationToken);
        if (attempts > MaxEmailCodeAttempts)
        {
            await _pendingStore.RemoveAsync(ticket, cancellationToken);
            throw new TooManyRequestsException(ErrorCodes.VerificationCodeTooManyAttempts, AuthMessages.VneidEmailCodeTooManyAttempts);
        }

        var valid = pending.Email == email
            && pending.EmailCode != null
            && pending.CodeExpiresAt > _time.GetUtcNow()
            && CryptographicOperations.FixedTimeEquals(
                System.Text.Encoding.ASCII.GetBytes(pending.EmailCode), System.Text.Encoding.ASCII.GetBytes(code));
        if (valid) return;

        if (attempts == MaxEmailCodeAttempts)
        {
            await _pendingStore.RemoveAsync(ticket, cancellationToken);
            throw new TooManyRequestsException(ErrorCodes.VerificationCodeTooManyAttempts, AuthMessages.VneidEmailCodeTooManyAttempts);
        }
        throw new BusinessRuleException(ErrorCodes.VerificationCodeInvalidOrExpired, AuthMessages.VneidEmailCodeInvalid);
    }

    /// <summary>
    /// Finishes a first VNeID login once the email is verified: reuses the citizen's account, links the account
    /// that owns the email, or creates a new one.
    /// </summary>
    /// <param name="info">Verified VNeID identity.</param>
    /// <param name="email">Email proven by the mailed code.</param>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>The user to sign in.</returns>
    private async Task<User> SignUpWithVerifiedEmailAsync(VneidUserInfo info, string email, CancellationToken cancellationToken)
    {
        // The same citizen may have finished in another tab meanwhile
        var user = await _userRepository.GetByVneidSubjectAsync(info.Subject, cancellationToken);
        if (user != null) return user;

        // The mailed code proved ownership of the email, so its account may be linked
        user = await _userRepository.GetByEmailAsync(email, cancellationToken);
        if (user == null)
        {
            return await CreateUserAsync(info, email, cancellationToken);
        }

        var takenOverUnverified = !user.IsEmailVerified;
        if (takenOverUnverified)
        {
            // Whoever registered this email first never proved it: drop their password so they cannot sign in to the citizen's account
            user.RemovePassword();
            user.MarkEmailAsVerified();
        }

        await LinkAsync(user, info, cancellationToken);
        if (takenOverUnverified)
        {
            await _sessionService.RevokeSessionAsync(user.UserId, cancellationToken);
        }
        return user;
    }

    /// <summary>
    /// Links the VNeID identity to an existing account and fills its phone number when empty.
    /// </summary>
    /// <param name="user">Account to link.</param>
    /// <param name="info">Verified VNeID identity.</param>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    private async Task LinkAsync(User user, VneidUserInfo info, CancellationToken cancellationToken)
    {
        if (!user.Status)
        {
            throw new ForbiddenException(ErrorCodes.AccountDeactivated, ErrorCodes.MSG_ACCOUNT_DEACTIVATED);
        }

        if (user.VneidSubject != null && user.VneidSubject != info.Subject)
        {
            throw new ConflictException(ErrorCodes.VneidAlreadyLinked, ErrorCodes.MSG_VNEID_ALREADY_LINKED);
        }

        user.LinkVneid(info.Subject);
        user.UpdateProfile(null, string.IsNullOrWhiteSpace(user.PhoneNumber) ? Phone(info) : null);
        _userRepository.Update(user);
        await _userRepository.SaveChangesAsync(cancellationToken);
    }

    /// <summary>
    /// Creates a customer account from a VNeID identity and a verified email.
    /// </summary>
    /// <param name="info">Verified VNeID identity.</param>
    /// <param name="email">Verified email of the new account.</param>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>The new user, reloaded with its role.</returns>
    private async Task<User> CreateUserAsync(VneidUserInfo info, string email, CancellationToken cancellationToken)
    {
        var user = User.CreateFromVneid(
            email: email,
            fullName: info.FullName.Trim(),
            phoneNumber: Phone(info),
            vneidSubject: info.Subject,
            roleId: Roles.UserId,
            emailVerified: true);

        await _userRepository.AddAsync(user, cancellationToken);
        await _userRepository.SaveChangesAsync(cancellationToken);

        // Reload to populate the Role navigation for the token
        return await _userRepository.GetByIdAsync(user.UserId, cancellationToken) ?? user;
    }

    /// <summary>
    /// Gets the trimmed phone number from a VNeID identity.
    /// </summary>
    /// <param name="info">Verified VNeID identity.</param>
    /// <returns>The phone number, or null when VNeID gave none.</returns>
    private static string? Phone(VneidUserInfo info) =>
        string.IsNullOrWhiteSpace(info.PhoneNumber) ? null : info.PhoneNumber.Trim();

    /// <summary>
    /// Trims and lower-cases an email.
    /// </summary>
    /// <param name="email">Email typed by the user.</param>
    /// <returns>The normalized email, or null when it is empty.</returns>
    private static string? Normalize(string? email) =>
        string.IsNullOrWhiteSpace(email) ? null : email.Trim().ToLowerInvariant();
}
