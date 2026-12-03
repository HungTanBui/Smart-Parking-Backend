using MediatR;

namespace SmartParking.Identity.Application.Features.Auth.Commands.Logout;

public record LogoutCommand(Guid UserId) : IRequest;
