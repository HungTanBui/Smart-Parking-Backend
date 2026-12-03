using FluentValidation;
using MediatR;
using SmartParking.Identity.Application.Common.Constants;
using SmartParking.Identity.Application.Common.Exceptions;
using SmartParking.Identity.Application.Common.Interfaces;
using SmartParking.Identity.Application.Interfaces.Auth;
using SmartParking.Identity.Domain.Interfaces;

namespace SmartParking.Identity.Application.Features.Users.Commands.LinkVneid;

/// <summary>Links VNeID to the signed-in account (Profile → "Liên kết VNeID").</summary>
public record LinkVneidCommand(Guid UserId, string Code, string CodeVerifier, string RedirectUri, string Nonce) : IRequest;

public class LinkVneidCommandValidator : AbstractValidator<LinkVneidCommand>
{
    /// <summary>
    /// Defines the rules: code, PKCE verifier, redirect URI and nonce are required.
    /// </summary>
    public LinkVneidCommandValidator()
    {
        RuleFor(x => x.Code).NotEmpty().WithMessage(AuthMessages.VneidCodeRequired);
        RuleFor(x => x.CodeVerifier).NotEmpty().WithMessage(AuthMessages.VneidCodeRequired);
        RuleFor(x => x.RedirectUri).NotEmpty().WithMessage(AuthMessages.VneidCodeRequired);
        RuleFor(x => x.Nonce).NotEmpty().WithMessage(AuthMessages.VneidCodeRequired);
    }
}

public class LinkVneidHandler : IRequestHandler<LinkVneidCommand>
{
    private readonly IVneidClient _vneidClient;
    private readonly IUserRepository _userRepository;
    private readonly IVehicleSyncGateway _vehicleSync;

    /// <summary>
    /// Creates the handler that links VNeID to the signed-in account.
    /// </summary>
    /// <param name="vneidClient">OpenID Connect client that exchanges the code for a verified identity.</param>
    /// <param name="userRepository">User repository.</param>
    /// <param name="vehicleSync">Adds the citizen's own VNeID vehicles to the account after linking.</param>
    public LinkVneidHandler(IVneidClient vneidClient, IUserRepository userRepository, IVehicleSyncGateway vehicleSync)
    {
        _vneidClient = vneidClient;
        _userRepository = userRepository;
        _vehicleSync = vehicleSync;
    }

    /// <summary>
    /// Links VNeID to the signed-in account; fails when this citizen or this account is already linked elsewhere.
    /// </summary>
    /// <param name="request">Signed-in user ID and the VNeID authorization code data.</param>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    public async Task Handle(LinkVneidCommand request, CancellationToken cancellationToken)
    {
        var user = await _userRepository.GetByIdAsync(request.UserId, cancellationToken)
            ?? throw new NotFoundException(ErrorCodes.UserNotFound, ErrorCodes.MSG_USER_NOT_FOUND);

        var info = await _vneidClient.ExchangeCodeAsync(
            request.Code, request.CodeVerifier, request.RedirectUri, request.Nonce, cancellationToken);

        if (user.VneidSubject == info.Subject)
        {
            return;
        }

        var owner = await _userRepository.GetByVneidSubjectAsync(info.Subject, cancellationToken);
        if (owner is { IsDeleted: false } || user.VneidSubject != null)
        {
            throw new ConflictException(ErrorCodes.VneidAlreadyLinked, ErrorCodes.MSG_VNEID_ALREADY_LINKED);
        }

        user.LinkVneid(info.Subject);
        user.UpdateProfile(null, string.IsNullOrWhiteSpace(user.PhoneNumber) ? info.PhoneNumber : null);
        _userRepository.Update(user);
        await _userRepository.SaveChangesAsync(cancellationToken);

        if (info.Vehicles is { Count: > 0 } vehicles)
        {
            await _vehicleSync.SyncVneidVehiclesAsync(user.UserId, vehicles, cancellationToken);
        }
    }
}
