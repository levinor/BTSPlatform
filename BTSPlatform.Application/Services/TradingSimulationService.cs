using BTSPlatform.Application.Abstractions.Persistence;
using BTSPlatform.Application.Abstractions.Providers;
using BTSPlatform.Application.Abstractions.Trading;
using BTSPlatform.Application.Contracts;
using BTSPlatform.Domain.Entities;
using BTSPlatform.Domain.Enums;
using BTSPlatform.Domain.ValueObjects;

namespace BTSPlatform.Application.Services;

public sealed class TradingSimulationService : ITradingSimulationService
{
    private readonly ITradingSimulationRepository _repository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IExchangeProviderRegistry _exchangeProviderRegistry;
    private readonly ITradingEngine _tradingEngine;

    public TradingSimulationService(
        ITradingSimulationRepository repository,
        IUnitOfWork unitOfWork,
        IExchangeProviderRegistry exchangeProviderRegistry,
        ITradingEngine tradingEngine)
    {
        _repository = repository;
        _unitOfWork = unitOfWork;
        _exchangeProviderRegistry = exchangeProviderRegistry;
        _tradingEngine = tradingEngine;
    }

    public async Task<SimulationDto> StartAsync(SimulationStartRequest request, CancellationToken cancellationToken)
    {
        if (!string.IsNullOrWhiteSpace(request.PreferredExchange) &&
            _exchangeProviderRegistry.GetByName(request.PreferredExchange) is null)
        {
            throw new InvalidOperationException($"Exchange provider '{request.PreferredExchange}' is not registered.");
        }

        var pair = TradingPair.FromSymbol(request.Symbol);
        var simulation = TradingSimulation.Create(pair, request.InitialCapital, request.PreferredExchange);

        await _repository.AddAsync(simulation, cancellationToken);
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        await _tradingEngine.StartAsync(simulation, cancellationToken);

        return ToDto(simulation);
    }

    public async Task<SimulationDto?> GetAsync(Guid id, CancellationToken cancellationToken)
    {
        var simulation = await _repository.GetByIdAsync(id, cancellationToken);
        return simulation is null ? null : ToDto(simulation);
    }

    public async Task<IReadOnlyCollection<SimulationDto>> ListAsync(CancellationToken cancellationToken)
    {
        var simulations = await _repository.ListAsync(cancellationToken);
        return simulations.Select(ToDto).ToArray();
    }

    private static SimulationDto ToDto(TradingSimulation simulation)
    {
        return new SimulationDto(
            simulation.Id,
            simulation.Pair.ToString(),
            simulation.InitialCapital,
            simulation.PreferredExchange,
            MapStatus(simulation.Status),
            simulation.CreatedUtc,
            simulation.StartedUtc);
    }

    private static SimulationStatusDto MapStatus(SimulationStatus status) => status switch
    {
        SimulationStatus.Pending   => SimulationStatusDto.Pending,
        SimulationStatus.Running   => SimulationStatusDto.Running,
        SimulationStatus.Completed => SimulationStatusDto.Completed,
        SimulationStatus.Failed    => SimulationStatusDto.Failed,
        _                          => throw new ArgumentOutOfRangeException(nameof(status), status, null)
    };
}