using System.Security.Claims;
using MediatR;
using Microsoft.AspNetCore.Mvc;
using SmartParking.Payment.Application.Common.Constants;
using SmartParking.Payment.Application.Common.Exceptions;
using SmartParking.Payment.Application.Features.Payments.Queries.GetPaymentById;

namespace SmartParking.Payment.API.Controllers.Base;

/// <summary>
/// Base API Controller following Clean Architecture template.
/// Provides access to MediatR Sender and authenticated user JWT claims.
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

    /// <summary>
    /// Gets the unique identifier of the authenticated user from JWT claims.
    /// </summary>
    protected Guid? GetUserId()
    {
        var raw = User.FindFirstValue(ClaimTypes.NameIdentifier) ??
                  User.FindFirstValue("sub") ??
                  User.FindFirstValue("userId");
        return Guid.TryParse(raw, out var guid) ? guid : null;
    }

    /// <summary>
    /// Gets the display name of the authenticated user from JWT claims.
    /// </summary>
    protected string? GetUserName()
    {
        return User.FindFirstValue(ClaimTypes.Name) ??
               User.FindFirstValue("name") ??
               User.FindFirstValue(ClaimTypes.GivenName);
    }

    /// <summary>
    /// Gets the email address of the authenticated user from JWT claims.
    /// </summary>
    protected string? GetUserEmail()
    {
        var candidate = User.FindFirstValue(ClaimTypes.Email) ??
                        User.FindFirstValue("email") ??
                        User.Identity?.Name;
        return !string.IsNullOrWhiteSpace(candidate) && candidate.Contains('@')
            ? candidate.Trim()
            : null;
    }

    /// <summary>
    /// Gets the security role of the authenticated user from JWT claims.
    /// </summary>
    protected string? GetUserRole()
    {
        return User.FindFirstValue(ClaimTypes.Role) ?? User.FindFirstValue("role");
    }

    /// <summary>
    /// Determines whether the authenticated user has the Administrator role.
    /// </summary>
    protected bool IsAdmin() =>
        User.Identity?.IsAuthenticated == true && (User.IsInRole("Admin") || string.Equals(GetUserRole(), "Admin", StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// Determines whether the authenticated user has the Staff role.
    /// </summary>
    protected bool IsStaff() =>
        User.Identity?.IsAuthenticated == true && (User.IsInRole("Staff") || string.Equals(GetUserRole(), "Staff", StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// Determines whether the authenticated user has the Manager role.
    /// </summary>
    protected bool IsManager() =>
        User.Identity?.IsAuthenticated == true && (User.IsInRole("Manager") || string.Equals(GetUserRole(), "Manager", StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// Throws 404 unless the caller owns the payment, is an admin, or is an on-duty Staff/Manager
    /// accessing a counter cash payment at their assigned/managed lot.
    /// </summary>
    /// <param name="paymentId">Payment transaction GUID.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    protected async Task EnsureCanViewPaymentAsync(Guid paymentId, CancellationToken cancellationToken)
    {
        if (await Sender.Send(new GetPaymentByIdQuery(paymentId, GetUserId(), IsAdmin(), IsStaff(), IsManager()), cancellationToken) == null)
        {
            throw new NotFoundException(PaymentMessages.PaymentNotFound, ErrorCodes.CODE_PAYMENT_NOT_FOUND);
        }
    }

    /// <summary>
    /// Throws 403 unless the caller is an admin.
    /// </summary>
    protected void EnsureAdmin()
    {
        if (!IsAdmin())
        {
            throw new ForbiddenException(PaymentMessages.ForbiddenAccess, ErrorCodes.CODE_FORBIDDEN);
        }
    }
}

