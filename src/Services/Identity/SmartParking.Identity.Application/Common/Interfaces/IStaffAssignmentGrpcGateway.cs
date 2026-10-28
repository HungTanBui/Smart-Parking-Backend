namespace SmartParking.Identity.Application.Common.Interfaces;

public record StaffAssignmentSummary(
    Guid AssignmentId,
    Guid StaffUserId,
    Guid ParkingLotId,
    string LotName,
    string LotCode,
    DateTimeOffset AssignedFrom
);

public interface IStaffAssignmentGrpcGateway
{
    Task<IReadOnlyDictionary<Guid, StaffAssignmentSummary>> GetActiveAssignmentsAsync(
        IEnumerable<Guid>? staffUserIds = null,
        CancellationToken cancellationToken = default);
}
