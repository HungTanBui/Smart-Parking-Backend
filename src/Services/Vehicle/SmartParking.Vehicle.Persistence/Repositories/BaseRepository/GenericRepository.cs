using Microsoft.EntityFrameworkCore;
using SmartParking.Vehicle.Application.Common.Interfaces.Persistence;
using SmartParking.Vehicle.Infrastructure.Persistence.Context;

namespace SmartParking.Vehicle.Persistence.Repositories.BaseRepository;

public class GenericRepository<TEntity> : IRepository<TEntity> where TEntity : class
{
    protected readonly VehicleDbContext dbContext;

    public GenericRepository(VehicleDbContext dbContext)
    {
        this.dbContext = dbContext;
    }

    public Task AddAsync(TEntity entity, CancellationToken cancellationToken = default)
    {
        return this.dbContext.Set<TEntity>().AddAsync(entity, cancellationToken).AsTask();
    }

    public Task AddRangeAsync(List<TEntity> entities, CancellationToken cancellationToken = default)
    {
        return this.dbContext.Set<TEntity>().AddRangeAsync(entities, cancellationToken);
    }

    public void Update(TEntity entity)
    {
        this.dbContext.Set<TEntity>().Update(entity);
    }

    public void Remove(TEntity entity)
    {
        this.dbContext.Set<TEntity>().Remove(entity);
    }

    public IQueryable<TEntity> Query()
    {
        return this.dbContext.Set<TEntity>();
    }

    public IQueryable<TEntity> QueryIncludingDeleted()
    {
        return this.dbContext.Set<TEntity>().IgnoreQueryFilters();
    }
}
