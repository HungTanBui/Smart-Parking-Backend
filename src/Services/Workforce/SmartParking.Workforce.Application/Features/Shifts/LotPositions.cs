using SmartParking.Workforce.Domain.Services;
using SmartParking.Workforce.Application.Interfaces;
using FluentValidation;
using MediatR;
using SmartParking.Workforce.Application.Common.Exceptions;
using SmartParking.Workforce.Domain.Entities;
using SmartParking.Workforce.Domain.Interfaces;
using NotFoundException = SmartParking.Workforce.Application.Common.Models.Exceptions.NotFoundException;

namespace SmartParking.Workforce.Application.Features.Shifts;

/// <summary>A duty position of a parking lot.</summary>
public sealed record LotPositionDto(Guid Id, string Name, int SortOrder, bool IsActive)
{
    public static LotPositionDto From(LotPosition position) =>
        new(position.Id, position.Name, position.SortOrder, position.IsActive);
}

/// <summary>Lists the duty positions of a lot, optionally with the deactivated ones.</summary>
/// <param name="LotId">The parking lot identifier.</param>
/// <param name="IncludeInactive">Whether deactivated positions are included.</param>
public sealed record GetLotPositionsQuery(Guid LotId, bool IncludeInactive) : IRequest<IReadOnlyList<LotPositionDto>>;

/// <summary>Handles <see cref="GetLotPositionsQuery"/>.</summary>
public sealed class GetLotPositionsHandler : IRequestHandler<GetLotPositionsQuery, IReadOnlyList<LotPositionDto>>
{
    private readonly ILotPositionRepository _positions;
    private readonly IParkingLotGateway _lots;
    private readonly IUnitOfWork _unitOfWork;
    private readonly TimeProvider _timeProvider;

    /// <summary>Initializes the handler.</summary>
    /// <param name="positions">The lot-position repository.</param>
    /// <param name="lots">Gateway to the Parking service (lot code for the starting list).</param>
    /// <param name="unitOfWork">Unit of work for saving the starting list.</param>
    /// <param name="timeProvider">Clock.</param>
    public GetLotPositionsHandler(
        ILotPositionRepository positions,
        IParkingLotGateway lots,
        IUnitOfWork unitOfWork,
        TimeProvider timeProvider)
    {
        _positions = positions;
        _lots = lots;
        _unitOfWork = unitOfWork;
        _timeProvider = timeProvider;
    }

    /// <summary>
    /// Lists the lot's positions. A lot that has never had any gets its starting list first.
    /// </summary>
    /// <param name="request">The lot and whether to include stopped positions.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The positions in display order.</returns>
    public async Task<IReadOnlyList<LotPositionDto>> Handle(GetLotPositionsQuery request, CancellationToken cancellationToken)
    {
        var positions = await _positions.GetByLotAsync(request.LotId, request.IncludeInactive, cancellationToken);
        if (positions.Count == 0 && (await _positions.GetByLotAsync(request.LotId, true, cancellationToken)).Count == 0)
        {
            var lot = await _lots.GetSummaryAsync(request.LotId, cancellationToken);
            if (lot != null)
            {
                foreach (var position in LotPositionDefaults.Create(lot.Id, lot.Code, _timeProvider.GetUtcNow()))
                {
                    await _positions.AddAsync(position, cancellationToken);
                }

                await _unitOfWork.SaveChangesAsync(cancellationToken);
                positions = await _positions.GetByLotAsync(request.LotId, request.IncludeInactive, cancellationToken);
            }
        }

        return positions.Select(LotPositionDto.From).ToList();
    }
}

/// <summary>Adds a duty position to a lot.</summary>
/// <param name="LotId">The parking lot identifier.</param>
/// <param name="Name">The position name.</param>
/// <param name="SortOrder">Display order (smaller first).</param>
public sealed record CreateLotPositionCommand(Guid LotId, string Name, int SortOrder) : IRequest<LotPositionDto>;

/// <summary>Validates <see cref="CreateLotPositionCommand"/>.</summary>
public sealed class CreateLotPositionCommandValidator : AbstractValidator<CreateLotPositionCommand>
{
    /// <summary>Initializes the validation rules.</summary>
    public CreateLotPositionCommandValidator()
    {
        RuleFor(x => x.LotId).NotEmpty();
        RuleFor(x => x.Name).NotEmpty().MaximumLength(LotPosition.NameMaxLength);
        RuleFor(x => x.SortOrder).InclusiveBetween(0, 999);
    }
}

/// <summary>Handles <see cref="CreateLotPositionCommand"/>.</summary>
public sealed class CreateLotPositionHandler : IRequestHandler<CreateLotPositionCommand, LotPositionDto>
{
    private readonly ILotPositionRepository _positions;
    private readonly IUnitOfWork _unitOfWork;
    private readonly TimeProvider _timeProvider;

    /// <summary>Initializes the handler.</summary>
    /// <param name="positions">The lot-position repository.</param>
    /// <param name="unitOfWork">The parking unit of work.</param>
    /// <param name="timeProvider">The application clock.</param>
    public CreateLotPositionHandler(ILotPositionRepository positions, IUnitOfWork unitOfWork, TimeProvider timeProvider)
    {
        _positions = positions;
        _unitOfWork = unitOfWork;
        _timeProvider = timeProvider;
    }

    /// <inheritdoc />
    public async Task<LotPositionDto> Handle(CreateLotPositionCommand request, CancellationToken cancellationToken)
    {
        if (await _positions.NameExistsAsync(request.LotId, request.Name, ct: cancellationToken))
        {
            throw new ConflictException(ShiftMessages.PositionNameTaken, ShiftMessages.PositionNameTakenCode);
        }

        // Name and sort order were already checked by the validator, with the same limits as the entity
        var position = LotPosition.Create(request.LotId, request.Name, request.SortOrder, _timeProvider.GetUtcNow());
        await _positions.AddAsync(position, cancellationToken);
        await _unitOfWork.SaveChangesAsync(cancellationToken);
        return LotPositionDto.From(position);
    }
}

/// <summary>Renames, reorders, deactivates or reactivates a duty position. Existing assignments keep their old name.</summary>
/// <param name="LotId">The parking lot identifier.</param>
/// <param name="PositionId">The position identifier.</param>
/// <param name="Name">The new name.</param>
/// <param name="SortOrder">The new display order.</param>
/// <param name="IsActive">Whether the position is offered for new assignments.</param>
public sealed record UpdateLotPositionCommand(
    Guid LotId,
    Guid PositionId,
    string Name,
    int SortOrder,
    bool IsActive) : IRequest<LotPositionDto>;

/// <summary>Validates <see cref="UpdateLotPositionCommand"/>.</summary>
public sealed class UpdateLotPositionCommandValidator : AbstractValidator<UpdateLotPositionCommand>
{
    /// <summary>Initializes the validation rules.</summary>
    public UpdateLotPositionCommandValidator()
    {
        RuleFor(x => x.LotId).NotEmpty();
        RuleFor(x => x.PositionId).NotEmpty();
        RuleFor(x => x.Name).NotEmpty().MaximumLength(LotPosition.NameMaxLength);
        RuleFor(x => x.SortOrder).InclusiveBetween(0, 999);
    }
}

/// <summary>Handles <see cref="UpdateLotPositionCommand"/>.</summary>
public sealed class UpdateLotPositionHandler : IRequestHandler<UpdateLotPositionCommand, LotPositionDto>
{
    private readonly ILotPositionRepository _positions;
    private readonly IUnitOfWork _unitOfWork;

    /// <summary>Initializes the handler.</summary>
    /// <param name="positions">The lot-position repository.</param>
    /// <param name="unitOfWork">The parking unit of work.</param>
    public UpdateLotPositionHandler(ILotPositionRepository positions, IUnitOfWork unitOfWork)
    {
        _positions = positions;
        _unitOfWork = unitOfWork;
    }

    /// <inheritdoc />
    public async Task<LotPositionDto> Handle(UpdateLotPositionCommand request, CancellationToken cancellationToken)
    {
        var position = await _positions.GetByIdAsync(request.PositionId, cancellationToken);
        if (position == null || position.ParkingLotId != request.LotId)
        {
            throw new NotFoundException(ShiftMessages.PositionNotFoundCode, "positionId", ShiftMessages.PositionNotFound);
        }

        if (await _positions.NameExistsAsync(request.LotId, request.Name, request.PositionId, cancellationToken))
        {
            throw new ConflictException(ShiftMessages.PositionNameTaken, ShiftMessages.PositionNameTakenCode);
        }

        // Name and sort order were already checked by the validator, with the same limits as the entity
        position.Update(request.Name, request.SortOrder);
        if (request.IsActive)
        {
            position.Activate();
        }
        else
        {
            position.Deactivate();
        }

        await _unitOfWork.SaveChangesAsync(cancellationToken);
        return LotPositionDto.From(position);
    }
}

/// <summary>Stops offering a duty position for new assignments (it is never deleted).</summary>
/// <param name="LotId">The parking lot identifier.</param>
/// <param name="PositionId">The position identifier.</param>
public sealed record DeactivateLotPositionCommand(Guid LotId, Guid PositionId) : IRequest<Unit>;

/// <summary>Handles <see cref="DeactivateLotPositionCommand"/>.</summary>
public sealed class DeactivateLotPositionHandler : IRequestHandler<DeactivateLotPositionCommand, Unit>
{
    private readonly ILotPositionRepository _positions;
    private readonly IUnitOfWork _unitOfWork;

    /// <summary>Initializes the handler.</summary>
    /// <param name="positions">The lot-position repository.</param>
    /// <param name="unitOfWork">The parking unit of work.</param>
    public DeactivateLotPositionHandler(ILotPositionRepository positions, IUnitOfWork unitOfWork)
    {
        _positions = positions;
        _unitOfWork = unitOfWork;
    }

    /// <inheritdoc />
    public async Task<Unit> Handle(DeactivateLotPositionCommand request, CancellationToken cancellationToken)
    {
        var position = await _positions.GetByIdAsync(request.PositionId, cancellationToken);
        if (position == null || position.ParkingLotId != request.LotId)
        {
            throw new NotFoundException(ShiftMessages.PositionNotFoundCode, "positionId", ShiftMessages.PositionNotFound);
        }

        position.Deactivate();
        await _unitOfWork.SaveChangesAsync(cancellationToken);
        return Unit.Value;
    }
}
