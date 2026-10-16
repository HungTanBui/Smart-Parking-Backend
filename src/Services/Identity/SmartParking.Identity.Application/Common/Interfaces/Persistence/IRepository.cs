namespace SmartParking.Identity.Application.Common.Interfaces.Persistence;

/// <summary>
/// Interface Generic Repository matching Clean Architecture template.
/// </summary>
/// <typeparam name="TEntity">The type of the entity.</typeparam>
public interface IRepository<TEntity> where TEntity : class
{
    Task AddAsync(TEntity entity, CancellationToken cancellationToken = default);
    Task AddRangeAsync(List<TEntity> entities, CancellationToken cancellationToken = default);
    void Update(TEntity entity);
    void Remove(TEntity entity);
    IQueryable<TEntity> Query();
    IQueryable<TEntity> QueryIncludingDeleted();
}
