using BTSPlatform.Application.Abstractions.Persistence;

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
        await _dbContext.SaveChangesAsync(cancellationToken);
    }
}