using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using MediatR;
using Microsoft.AspNetCore.Mvc;
using SmartParking.Parking.Application.Common.Constants;
using SmartParking.Parking.API.Authorization;
using SmartParking.Parking.Application.Common.Security;

namespace SmartParking.Parking.API.Controllers.Base
{
    /// <summary>
    /// Base API Controller following Clean Architecture template.
    /// </summary>
    [ApiController]
    public abstract class ApiControllerBase : ControllerBase
    {
        private ISender? _sender;
        protected ISender Sender => _sender ??= HttpContext.RequestServices.GetRequiredService<ISender>();

        protected ApiControllerBase()
        {
        }

        protected ApiControllerBase(ISender sender)
        {
            _sender = sender;
        }

        protected bool IsAdmin() =>
            User.Identity?.IsAuthenticated == true && User.IsInRole(AuthorizationPolicies.AdminRole);

        /// <summary>
        /// True on /api/v1/manager/... routes. The ManagerOnly policy and <see cref="ManagedLotAccessFilter"/> have
        /// then already checked that the caller manages the lot, so it may see deactivated lots and audit ids.
        /// </summary>
        protected bool IsLotManagerRoute() =>
            Request.Path.StartsWithSegments(AuthorizationPolicies.ManagerRoutePrefix);

        /// <summary>Admin, or the lot's manager on a manager route: may see deactivated lots and audit ids.</summary>
        protected bool CanSeeLotInternals() => IsAdmin() || IsLotManagerRoute();

        /// <summary>Id of the signed-in user; only called on [Authorize] actions, where the token always carries it.</summary>
        protected Guid GetUserId()
        {
            var value = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? User.FindFirstValue(JwtRegisteredClaimNames.Sub);
            return Guid.TryParse(value, out var userId)
                ? userId
                : throw new UnauthorizedAccessException(ParkingLotMessages.InvalidAccessToken);
        }

        /// <summary>The signed-in caller with the roles the per-lot checks need; only called on [Authorize] actions.</summary>
        protected LotCaller GetLotCaller() =>
            new(GetUserId(), User.IsInRole(AuthorizationPolicies.AdminRole), User.IsInRole(AuthorizationPolicies.ManagerRole), User.IsInRole("Staff"));

        /// <summary>The signed-in caller, or null for an anonymous request.</summary>
        protected LotCaller? GetLotCallerOrNull() =>
            User.Identity?.IsAuthenticated == true ? GetLotCaller() : null;
    }
}
