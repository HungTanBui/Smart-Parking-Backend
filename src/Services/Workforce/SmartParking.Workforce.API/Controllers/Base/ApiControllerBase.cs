using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using MediatR;
using Microsoft.AspNetCore.Mvc;

namespace SmartParking.Workforce.API.Controllers.Base
{
    /// <summary>
    /// Base controller of the Workforce API.
    /// </summary>
    [ApiController]
    public abstract class ApiControllerBase : ControllerBase
    {
        private ISender? _sender;

        /// <summary>MediatR sender for the use cases (resolved from the request services when not injected).</summary>
        protected ISender Sender => _sender ??= HttpContext.RequestServices.GetRequiredService<ISender>();

        /// <summary>
        /// Creates the controller; the sender is resolved on first use.
        /// </summary>
        protected ApiControllerBase()
        {
        }

        /// <summary>
        /// Creates the controller with an injected sender.
        /// </summary>
        /// <param name="sender">MediatR sender.</param>
        protected ApiControllerBase(ISender sender)
        {
            _sender = sender;
        }

        /// <summary>
        /// Id of the signed-in user; only called on [Authorize] actions, where the token always carries it.
        /// </summary>
        /// <returns>The user id from the access token.</returns>
        /// <exception cref="UnauthorizedAccessException">The token has no usable user id.</exception>
        protected Guid GetUserId()
        {
            var value = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? User.FindFirstValue(JwtRegisteredClaimNames.Sub);
            return Guid.TryParse(value, out var userId)
                ? userId
                : throw new UnauthorizedAccessException("Phiên đăng nhập không hợp lệ. Vui lòng đăng nhập lại.");
        }
    }
}
