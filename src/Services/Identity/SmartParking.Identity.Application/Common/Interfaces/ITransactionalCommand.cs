namespace SmartParking.Identity.Application.Common.Interfaces;

/// <summary>
/// Marker interface indicating that a command should execute inside an isolated database transaction,
/// analogous to Spring Boot's @Transactional annotation. If any unhandled exception or error occurs
/// during command processing, the database transaction is automatically rolled back 100%,
/// preventing corrupted or partial data from persisting.
/// </summary>
public interface ITransactionalCommand
{
}

