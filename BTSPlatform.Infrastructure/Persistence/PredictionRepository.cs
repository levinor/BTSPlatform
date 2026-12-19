using BTSPlatform.Application.Abstractions.Persistence;
using BTSPlatform.Domain.Entities;

namespace BTSPlatform.Infrastructure.Persistence;

public sealed class PredictionRepository : IPredictionRepository
{
    private readonly BTSPlatformDbContext _dbContext;

    public PredictionRepository(BTSPlatformDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public async Task AddAsync(Prediction prediction, CancellationToken cancellationToken)
    {
        await _dbContext.Predictions.AddAsync(prediction, cancellationToken);
    }
}