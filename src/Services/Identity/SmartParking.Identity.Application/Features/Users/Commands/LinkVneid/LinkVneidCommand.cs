using FluentValidation;
using MediatR;
using SmartParking.Identity.Application.Common.Constants;
using SmartParking.Identity.Application.Interfaces.Auth;
using SmartParking.Identity.Domain.Interfaces;

namespace SmartParking.Identity.Application.Features.Users.Commands.LinkVneid;

/// <summary>Links VNeID to the signed-in account (Profile → "Liên kết VNeID").</summary>
public record LinkVneidCommand(Guid UserId, string Code, string CodeVerifier, string RedirectUri, string Nonce) : IRequest;

public class LinkVneidCommandValidator : AbstractValidator<LinkVneidCommand>
{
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

    public LinkVneidHandler(IVneidClient vneidClient, IUserRepository userRepository)
    {
        _vneidClient = vneidClient;
        _userRepository = userRepository;
    }

    public async Task Handle(LinkVneidCommand request, CancellationToken cancellationToken)
    {
        var user = await _userRepository.GetByIdAsync(request.UserId, cancellationToken)
            ?? throw new KeyNotFoundException(AuthMessages.UserNotFound);

        var info = await _vneidClient.ExchangeCodeAsync(
            request.Code, request.CodeVerifier, request.RedirectUri, request.Nonce, cancellationToken);

        if (user.VneidSubject == info.Subject)
        {
            return;
        }

        var owner = await _userRepository.GetByVneidSubjectAsync(info.Subject, cancellationToken);
        if (owner != null || user.VneidSubject != null)
        {
            throw new InvalidOperationException(AuthMessages.VneidAlreadyLinked);
        }

        user.LinkVneid(info.Subject);
        user.UpdateProfile(null, string.IsNullOrWhiteSpace(user.PhoneNumber) ? info.PhoneNumber : null);
        _userRepository.Update(user);
        await _userRepository.SaveChangesAsync(cancellationToken);
    }
}
