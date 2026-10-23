using MediatR;
using SmartParking.Identity.Application.Common.Constants;
using SmartParking.Identity.Application.Interfaces.Auth;
using SmartParking.Identity.Domain.Constants;
using SmartParking.Identity.Domain.Entities;
using SmartParking.Identity.Domain.Interfaces;

namespace SmartParking.Identity.Application.Features.Auth.Commands.VneidLogin;

public class VneidLoginHandler : IRequestHandler<VneidLoginCommand, VneidLoginResult>
{
    private readonly IVneidClient _vneidClient;
    private readonly IVneidPendingStore _pendingStore;
    private readonly IUserRepository _userRepository;
    private readonly IAuthTokenIssuer _authTokenIssuer;

    public VneidLoginHandler(
        IVneidClient vneidClient,
        IVneidPendingStore pendingStore,
        IUserRepository userRepository,
        IAuthTokenIssuer authTokenIssuer)
    {
        _vneidClient = vneidClient;
        _pendingStore = pendingStore;
        _userRepository = userRepository;
        _authTokenIssuer = authTokenIssuer;
    }

    public async Task<VneidLoginResult> Handle(VneidLoginCommand request, CancellationToken cancellationToken)
    {
        var fromTicket = !string.IsNullOrWhiteSpace(request.Ticket);
        var info = fromTicket
            ? await _pendingStore.TakeAsync(request.Ticket!, cancellationToken)
                ?? throw new InvalidOperationException(AuthMessages.VneidTicketExpired)
            : await _vneidClient.ExchangeCodeAsync(
                request.Code!, request.CodeVerifier!, request.RedirectUri!, request.Nonce!, cancellationToken);

        var vneidEmail = Normalize(info.Email);
        var phone = string.IsNullOrWhiteSpace(info.PhoneNumber) ? null : info.PhoneNumber.Trim();

        // Identify by VNeID "sub" first
        var user = await _userRepository.GetByVneidSubjectAsync(info.Subject, cancellationToken);

        if (user == null)
        {
            // Link only on contact data VNeID itself vouches for; a typed email proves nothing
            user = vneidEmail != null ? await _userRepository.GetByEmailAsync(vneidEmail, cancellationToken) : null;
            if (user == null && phone != null)
            {
                user = await _userRepository.GetByPhoneNumberAsync(phone, cancellationToken);
            }

            if (user != null)
            {
                if (!user.Status)
                {
                    throw new InvalidOperationException(AuthMessages.AccountDeactivated);
                }

                if (user.VneidSubject != null)
                {
                    throw new InvalidOperationException(AuthMessages.VneidAlreadyLinked);
                }

                user.LinkVneid(info.Subject);
                user.UpdateProfile(null, string.IsNullOrWhiteSpace(user.PhoneNumber) ? phone : null);
                _userRepository.Update(user);
                await _userRepository.SaveChangesAsync(cancellationToken);
            }
            else
            {
                var email = vneidEmail ?? (fromTicket ? Normalize(request.Email) : null);
                if (email == null)
                {
                    var ticket = await _pendingStore.SaveAsync(info, cancellationToken);
                    return new VneidLoginResult(null, ticket);
                }

                if (await _userRepository.ExistsByEmailAsync(email, cancellationToken))
                {
                    throw new InvalidOperationException(AuthMessages.VneidEmailTaken);
                }

                user = User.CreateFromVneid(
                    email: email,
                    fullName: info.FullName.Trim(),
                    phoneNumber: phone,
                    vneidSubject: info.Subject,
                    roleId: Roles.UserId,
                    emailVerified: vneidEmail != null);

                await _userRepository.AddAsync(user, cancellationToken);
                await _userRepository.SaveChangesAsync(cancellationToken);

                // Reload to populate the Role navigation for the token
                user = await _userRepository.GetByIdAsync(user.UserId, cancellationToken) ?? user;
            }
        }

        if (!user.Status)
        {
            throw new InvalidOperationException(AuthMessages.AccountDeactivated);
        }

        var login = await _authTokenIssuer.IssueAsync(user, request.IpAddress, request.DeviceInfo, cancellationToken);
        return new VneidLoginResult(login, null);
    }

    private static string? Normalize(string? email) =>
        string.IsNullOrWhiteSpace(email) ? null : email.Trim().ToLowerInvariant();
}
