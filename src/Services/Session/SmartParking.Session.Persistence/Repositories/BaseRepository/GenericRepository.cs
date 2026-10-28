using Microsoft.EntityFrameworkCore;
using SmartParking.Session.Persistence.Context;

namespace SmartParking.Session.Persistence.Repositories.BaseRepository;

/// <summary>
/// Generic repository base providing standard entity CRUD operations.
/// </summary>
/// <typeparam name="TEntity">The entity type.</typeparam>
public class GenericRepository<TEntity> where TEntity : class
{
    protected readonly SessionDbContext DbContext;

    public GenericRepository(SessionDbContext dbContext)
    {
        DbContext = dbContext;
    }

    public Task AddAsync(TEntity entity, CancellationToken cancellationToken = default)
    {
        return DbContext.Set<TEntity>().AddAsync(entity, cancellationToken).AsTask();
    }

    public Task AddRangeAsync(IEnumerable<TEntity> entities, CancellationToken cancellationToken = default)
    {
        return DbContext.Set<TEntity>().AddRangeAsync(entities, cancellationToken);
    }

    public void Update(TEntity entity)
    {
        DbContext.Set<TEntity>().Update(entity);
    }

    public void Remove(TEntity entity)
    {
        DbContext.Set<TEntity>().Remove(entity);
    }

    public IQueryable<TEntity> Query()
    {
        return DbContext.Set<TEntity>();
    }
}
