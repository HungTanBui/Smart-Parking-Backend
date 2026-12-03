using MediatR;
using SmartParking.Parking.Domain.Interfaces;

namespace SmartParking.Parking.Application.Features.ParkingLots.Queries.IsLotManagedBy;

/// <summary>True when the lot is assigned to this manager (used to guard every /api/v1/manager/... endpoint).</summary>
public record IsLotManagedByQuery(Guid LotId, Guid ManagerId) : IRequest<bool>;

public class IsLotManagedByHandler : IRequestHandler<IsLotManagedByQuery, bool>
{
    private readonly IParkingLotRepository _lotRepository;

    public IsLotManagedByHandler(IParkingLotRepository lotRepository)
    {
        _lotRepository = lotRepository;
    }

    public Task<bool> Handle(IsLotManagedByQuery request, CancellationToken cancellationToken) =>
        _lotRepository.IsManagedByAsync(request.LotId, request.ManagerId, cancellationToken);
}
