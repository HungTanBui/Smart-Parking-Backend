using System.Security.Claims;
using MediatR;
using Microsoft.AspNetCore.Mvc;
using SmartParking.Booking.Application.Common.Security;

namespace SmartParking.Booking.API.Controllers.Base;

/// <summary>
/// Base API Controller providing access to MediatR Sender and JWT user claims.
/// </summary>
[ApiController]
public abstract class ApiControllerBase : ControllerBase
{
    private ISender? _sender;

    /// <summary>
    /// MediatR sender instance.
    /// </summary>
    protected ISender Sender => _sender ??= HttpContext.RequestServices.GetRequiredService<ISender>();

    /// <summary>
    /// Initializes a new instance of <see cref="ApiControllerBase"/>.
    /// </summary>
    protected ApiControllerBase()
    {
    }

    /// <summary>
    /// Initializes a new instance of <see cref="ApiControllerBase"/> with injected sender.
    /// </summary>
    /// <param name="sender">MediatR sender.</param>
    protected ApiControllerBase(ISender sender)
    {
        _sender = sender;
    }

    /// <summary>
    /// Retrieves authenticated User ID from claims.
    /// </summary>
    /// <returns>GUID of the user.</returns>
    /// <exception cref="UnauthorizedAccessException">Thrown when token has no valid user ID claim.</exception>
    protected Guid GetUserId()
    {
        var raw = User.FindFirstValue(ClaimTypes.NameIdentifier) ??
                  User.FindFirstValue("sub") ??
                  User.FindFirstValue("userId");

        return Guid.TryParse(raw, out var guid)
            ? guid
            : throw new UnauthorizedAccessException("Không tìm thấy thông tin định danh người dùng trong Access Token.");
    }

    /// <summary>
    /// Determines whether the authenticated user has the Administrator role.
    /// </summary>
    protected bool IsAdmin() =>
        User.Identity?.IsAuthenticated == true && (User.IsInRole("Admin") || string.Equals(User.FindFirstValue(ClaimTypes.Role), "Admin", StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// Builds the signed-in caller descriptor used for per-lot authorization checks.
    /// </summary>
    /// <returns>A populated <see cref="LotCaller"/> representing the current user.</returns>
    protected LotCaller GetLotCaller() =>
        new(GetUserId(), IsAdmin(), User.IsInRole("Manager"), User.IsInRole("Staff"));
}
