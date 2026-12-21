using BTSPlatform.Application.Abstractions.MarketData;
using BTSPlatform.Application.Abstractions.Persistence;
using BTSPlatform.Application.Abstractions.Providers;
using BTSPlatform.Application.Abstractions.Time;
using BTSPlatform.Application.Abstractions.Trading;
using BTSPlatform.Application.Common;
using BTSPlatform.Application.Configuration;
using BTSPlatform.Application.Contracts;
using BTSPlatform.Domain.Entities;
using BTSPlatform.Domain.Enums;
using BTSPlatform.Domain.ValueObjects;
using Microsoft.Extensions.Options;

namespace BTSPlatform.Application.Services;

public sealed class TradingSimulationService : ITradingSimulationService
{
    private readonly ITradingSimulationRepository _repository;
    private readonly ITradeRepository _tradeRepository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IExchangeProviderRegistry _exchangeProviderRegistry;
    private readonly IBroker _broker;
    private readonly ICandleFeed _candleFeed;
    private readonly IClock _clock;
    private readonly TradingDecisionOptions _strategyOptions;

    public TradingSimulationService(
        ITradingSimulationRepository repository,
        ITradeRepository tradeRepository,
        IUnitOfWork unitOfWork,
        IExchangeProviderRegistry exchangeProviderRegistry,
        IBroker broker,
        ICandleFeed candleFeed,
        IClock clock,
        IOptions<TradingDecisionOptions> strategyOptions)
    {
        _repository = repository;
        _tradeRepository = tradeRepository;
        _unitOfWork = unitOfWork;
        _exchangeProviderRegistry = exchangeProviderRegistry;
        _broker = broker;
        _candleFeed = candleFeed;
        _clock = clock;
        _strategyOptions = strategyOptions.Value;
    }

    public async Task<SimulationDto> StartAsync(SimulationStartRequest request, CancellationToken cancellationToken)
    {
        if (!string.IsNullOrWhiteSpace(request.PreferredExchange) &&
            _exchangeProviderRegistry.GetByName(request.PreferredExchange) is null)
        {
            throw new InvalidRequestException($"Exchange provider '{request.PreferredExchange}' is not registered.");
        }

        var timeframe = _strategyOptions.ToTimeframe();
        var simulation = InvalidRequestException.Validate(() => TradingSimulation.Create(
            TradingPair.FromSymbol(request.Symbol),
            request.InitialCapital,
            request.PreferredExchange,
            timeframe));

        // Starts running right away; the background runner picks it up on its next tick.
        simulation.MarkRunning();

        await _repository.AddAsync(simulation, cancellationToken);
        await _unitOfWork.SaveChangesAsync(cancellationToken);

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

    public async Task<SimulationDto?> ResumeAsync(Guid id, CancellationToken cancellationToken)
    {
        var simulation = await _repository.GetTrackedByIdAsync(id, cancellationToken);
        if (simulation is null)
        {
            return null;
        }

        if (simulation.Status is SimulationStatus.Completed or SimulationStatus.Failed)
        {
            return ToDto(simulation);
        }

        simulation.MarkRunning();
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        return ToDto(simulation);
    }

    public async Task<SimulationDto?> PauseAsync(Guid id, CancellationToken cancellationToken)
    {
        var simulation = await _repository.GetTrackedByIdAsync(id, cancellationToken);
        if (simulation is null)
        {
            return null;
        }

        if (simulation.Status is SimulationStatus.Completed or SimulationStatus.Failed or SimulationStatus.Paused)
        {
            return ToDto(simulation);
        }

        simulation.MarkPaused();
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        return ToDto(simulation);
    }

    public async Task<SimulationDto?> ClosePositionsAsync(Guid id, CancellationToken cancellationToken)
    {
        var simulation = await _repository.GetForTradingAsync(id, cancellationToken);
        if (simulation is null)
        {
            return null;
        }

        if (simulation.OpenPositions.Count > 0)
        {
            var price = await _candleFeed.GetLatestPriceAsync(simulation.Pair, cancellationToken);
            var trade = await _broker.SellAllAsync(simulation, new Price(price), _clock.UtcNow, cancellationToken);
            if (trade is not null)
            {
                await _tradeRepository.AddAsync(trade, cancellationToken);
                await _unitOfWork.SaveChangesAsync(cancellationToken);
            }
        }

        return ToDto(simulation);
    }

    public async Task<SimulationDto?> StopAsync(Guid id, CancellationToken cancellationToken)
    {
        return await PauseAsync(id, cancellationToken);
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
        SimulationStatus.Paused    => SimulationStatusDto.Paused,
        _                          => throw new ArgumentOutOfRangeException(nameof(status), status, null)
    };
}