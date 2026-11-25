using MediatR;
using SmartParking.Workforce.Application.Common.Models.Exceptions;
using SmartParking.Workforce.Domain.Interfaces;

namespace SmartParking.Workforce.Application.Features.Shifts;

/// <summary>
/// Deactivates a shift definition belonging to a parking lot.
/// </summary>
/// <param name="LotId">The parking lot identifier.</param>
/// <param name="ShiftId">The shift identifier.</param>
public sealed record DeactivateShiftCommand(Guid LotId, Guid ShiftId) : IRequest;

/// <summary>
/// Handles shift deactivation.
/// </summary>
public sealed class DeactivateShiftHandler : IRequestHandler<DeactivateShiftCommand>
{
    private readonly IShiftRepository _shifts;
    private readonly IUnitOfWork _unitOfWork;

    /// <summary>
    /// Initializes a new instance of the <see cref="DeactivateShiftHandler"/> class.
    /// </summary>
    /// <param name="shifts">The shift repository.</param>
    /// <param name="unitOfWork">The parking unit of work.</param>
    public DeactivateShiftHandler(IShiftRepository shifts, IUnitOfWork unitOfWork)
    {
        _shifts = shifts;
        _unitOfWork = unitOfWork;
    }

    /// <summary>
    /// Marks the lot-scoped shift inactive and saves the change.
    /// </summary>
    /// <param name="request">The deactivation command.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    public async Task Handle(DeactivateShiftCommand request, CancellationToken cancellationToken)
    {
        var shift = await _shifts.GetByIdAsync(request.ShiftId, cancellationToken);
        if (shift == null || shift.ParkingLotId != request.LotId)
        {
            throw new NotFoundException(ShiftMessages.ShiftNotFoundCode, "shiftId", ShiftMessages.ShiftNotFound);
        }

        shift.Deactivate();
        await _unitOfWork.SaveChangesAsync(cancellationToken);
    }
}
