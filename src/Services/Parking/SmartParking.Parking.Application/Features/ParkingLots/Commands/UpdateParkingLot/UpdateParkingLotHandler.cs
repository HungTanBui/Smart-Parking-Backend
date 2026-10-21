using MediatR;
using SmartParking.Parking.Application.Common.Constants;
using SmartParking.Parking.Application.Common.Exceptions;
using SmartParking.Parking.Application.Common.Models.Exceptions;
using SmartParking.Parking.Application.DTOs;
using SmartParking.Parking.Application.Features.ParkingLots.Common;
using SmartParking.Parking.Domain.Interfaces;

namespace SmartParking.Parking.Application.Features.ParkingLots.Commands.UpdateParkingLot;

public class UpdateParkingLotHandler : IRequestHandler<UpdateParkingLotCommand, ParkingLotDto>
{
    private readonly IParkingLotRepository _lotRepository;
    private readonly IParkingSlotRepository _slotRepository;
    private readonly IUnitOfWork _unitOfWork;

    public UpdateParkingLotHandler(
        IParkingLotRepository lotRepository,
        IParkingSlotRepository slotRepository,
        IUnitOfWork unitOfWork)
    {
        _lotRepository = lotRepository;
        _slotRepository = slotRepository;
        _unitOfWork = unitOfWork;
    }

    public async Task<ParkingLotDto> Handle(UpdateParkingLotCommand request, CancellationToken cancellationToken)
    {
        var lot = await _lotRepository.GetForUpdateAsync(request.LotId, cancellationToken)
            ?? throw ParkingLotErrors.NotFound();

        var details = ParkingLotInputMapper.ToDetails(request);

        // Only active lots count as duplicates; a deactivated lot keeps its history but frees the name
        if (lot.IsActive &&
            await _lotRepository.ActiveNameAddressExistsAsync(details.Name, details.Address, lot.Id, cancellationToken))
        {
            throw new ConflictException(ParkingLotMessages.NameAddressExists);
        }

        lot.UpdateDetails(details, request.AdminId);
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        var counts = await _slotRepository.GetStatusCountsByLotsAsync([lot.Id], cancellationToken);
        return ParkingLotDto.From(lot, counts.GetValueOrDefault(lot.Id), includeAudit: true);
    }
}
