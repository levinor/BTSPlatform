using BTSPlatform.Application.Contracts;

namespace BTSPlatform.Application.Services;

public interface ITradingSimulationService
{
    Task<SimulationDto> StartAsync(SimulationStartRequest request, CancellationToken cancellationToken);
    Task<SimulationDto?> GetAsync(Guid id, CancellationToken cancellationToken);
    Task<IReadOnlyCollection<SimulationDto>> ListAsync(CancellationToken cancellationToken);
}