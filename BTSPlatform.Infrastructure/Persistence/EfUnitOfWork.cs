using BTSPlatform.Application.Abstractions.Persistence;
using Microsoft.EntityFrameworkCore;

namespace BTSPlatform.Infrastructure.Persistence;

public sealed class EfUnitOfWork : IUnitOfWork
{
    private readonly BTSPlatformDbContext _dbContext;

    public EfUnitOfWork(BTSPlatformDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public async Task SaveChangesAsync(CancellationToken cancellationToken)
    {
        try
        {
            await _dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException ex)
        {
            throw new ConcurrencyConflictException(
                "The simulation was modified by another operation. Nothing was saved; reload and retry.", ex);
        }
    }
}
