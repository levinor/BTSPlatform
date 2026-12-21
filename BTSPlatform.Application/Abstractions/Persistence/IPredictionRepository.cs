using BTSPlatform.Domain.Entities;

namespace BTSPlatform.Application.Abstractions.Persistence;

public interface IPredictionRepository
{
    Task AddAsync(Prediction prediction, CancellationToken cancellationToken);
}