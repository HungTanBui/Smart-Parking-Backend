using System.Security.Cryptography;
using MediatR;
using SmartParking.Identity.Application.Common.Constants;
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

    public VneidLoginHandler(
        IVneidClient vneidClient,
        IVneidPendingStore pendingStore,
        IUserRepository userRepository,
        IAuthTokenIssuer authTokenIssuer,
        IEmailService emailService,
        IUserSessionService sessionService,
        TimeProvider time)
    {
        _vneidClient = vneidClient;
        _pendingStore = pendingStore;
        _userRepository = userRepository;
        _authTokenIssuer = authTokenIssuer;
        _emailService = emailService;
        _sessionService = sessionService;
        _time = time;
    }

    public async Task<VneidLoginResult> Handle(VneidLoginCommand request, CancellationToken cancellationToken)
    {
        User? user;
        if (!string.IsNullOrWhiteSpace(request.Ticket))
        {
            var pending = await _pendingStore.GetAsync(request.Ticket, cancellationToken)
                ?? throw new InvalidOperationException(AuthMessages.VneidTicketExpired);
            var email = Normalize(request.Email)!;

            if (request.EmailCode == null)
            {
                await SendEmailCodeAsync(request.Ticket, pending, email, cancellationToken);
                return new VneidLoginResult(null, request.Ticket, EmailCodeSent: true, TicketExpiresAt: _time.GetUtcNow() + VneidPendingLogin.Lifetime);
            }

            await VerifyEmailCodeAsync(request.Ticket, pending, email, request.EmailCode, cancellationToken);
            await _pendingStore.RemoveAsync(request.Ticket, cancellationToken);
            user = await SignUpWithVerifiedEmailAsync(pending.Info, email, cancellationToken);
        }
        else
        {
            var info = await _vneidClient.ExchangeCodeAsync(
                request.Code!, request.CodeVerifier!, request.RedirectUri!, request.Nonce!, cancellationToken);

            user = await _userRepository.GetByVneidSubjectAsync(info.Subject, cancellationToken);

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
            throw new InvalidOperationException(AuthMessages.AccountDeactivated);
        }

        var login = await _authTokenIssuer.IssueAsync(user, request.IpAddress, request.DeviceInfo, cancellationToken);
        return new VneidLoginResult(login, null);
    }

    private async Task SendEmailCodeAsync(string ticket, VneidPendingLogin pending, string email, CancellationToken cancellationToken)
    {
        // Limits are per ticket, whatever the email, and checked atomically so parallel requests cannot share one slot
        var now = _time.GetUtcNow();
        if (!await _pendingStore.TryStartCooldownAsync(ticket, EmailCodeResendCooldown, cancellationToken))
        {
            var left = pending.CodeSentAt is { } sentAt ? EmailCodeResendCooldown - (now - sentAt) : EmailCodeResendCooldown;
            var wait = Math.Max(1, (int)Math.Ceiling(left.TotalSeconds));
            throw new InvalidOperationException(string.Format(AuthMessages.VneidEmailCodeResendWait, wait));
        }

        if (await _pendingStore.IncrementAsync(ticket, SendsCounter, cancellationToken) > MaxEmailCodeSends)
        {
            await _pendingStore.RemoveAsync(ticket, cancellationToken);
            throw new InvalidOperationException(AuthMessages.VneidEmailCodeTooManySends);
        }

        var code = RandomNumberGenerator.GetInt32(0, 1_000_000).ToString("D6");
        await _emailService.SendVerificationEmailAsync(email, pending.Info.FullName, code, cancellationToken);
        // Each code restarts the ticket so a user acting in time is never cut off (WCAG 2.2.1)
        await _pendingStore.ExtendAsync(ticket, pending with
        {
            Email = email,
            EmailCode = code,
            CodeExpiresAt = now + EmailCodeLifetime,
            CodeSentAt = now
        }, cancellationToken);
    }

    private async Task VerifyEmailCodeAsync(string ticket, VneidPendingLogin pending, string email, string code, CancellationToken cancellationToken)
    {
        // Count the attempt before comparing: a verified email can take over the account that owns it,
        // and a read-then-write counter would let parallel guesses through
        var attempts = await _pendingStore.IncrementAsync(ticket, AttemptsCounter, cancellationToken);
        if (attempts > MaxEmailCodeAttempts)
        {
            await _pendingStore.RemoveAsync(ticket, cancellationToken);
            throw new InvalidOperationException(AuthMessages.VneidEmailCodeTooManyAttempts);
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
            throw new InvalidOperationException(AuthMessages.VneidEmailCodeTooManyAttempts);
        }
        throw new InvalidOperationException(AuthMessages.VneidEmailCodeInvalid);
    }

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

    private async Task LinkAsync(User user, VneidUserInfo info, CancellationToken cancellationToken)
    {
        if (!user.Status)
        {
            throw new InvalidOperationException(AuthMessages.AccountDeactivated);
        }

        if (user.VneidSubject != null && user.VneidSubject != info.Subject)
        {
            throw new InvalidOperationException(AuthMessages.VneidAlreadyLinked);
        }

        user.LinkVneid(info.Subject);
        user.UpdateProfile(null, string.IsNullOrWhiteSpace(user.PhoneNumber) ? Phone(info) : null);
        _userRepository.Update(user);
        await _userRepository.SaveChangesAsync(cancellationToken);
    }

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

    private static string? Phone(VneidUserInfo info) =>
        string.IsNullOrWhiteSpace(info.PhoneNumber) ? null : info.PhoneNumber.Trim();

    private static string? Normalize(string? email) =>
        string.IsNullOrWhiteSpace(email) ? null : email.Trim().ToLowerInvariant();
}
