using BTSPlatform.Application.Abstractions.Persistence;
using BTSPlatform.Application.Abstractions.Trading;
using BTSPlatform.Domain.Entities;

namespace BTSPlatform.Infrastructure.Integrations.Trading;

public sealed class SimulatedTradingEngine : ITradingEngine
{
    private readonly ITradingDecisionEngine _tradingDecisionEngine;
    private readonly ITradeExecutionGateway _tradeExecutionGateway;
    private readonly ISignalRepository _signalRepository;
    private readonly IUnitOfWork _unitOfWork;

    public SimulatedTradingEngine(
        ITradingDecisionEngine tradingDecisionEngine,
        ITradeExecutionGateway tradeExecutionGateway,
        ISignalRepository signalRepository,
        IUnitOfWork unitOfWork)
    {
        _tradingDecisionEngine = tradingDecisionEngine;
        _tradeExecutionGateway = tradeExecutionGateway;
        _signalRepository = signalRepository;
        _unitOfWork = unitOfWork;
    }

    public async Task StartAsync(TradingSimulation simulation, CancellationToken cancellationToken)
    {
        simulation.MarkRunning();

        var signal = await _tradingDecisionEngine.GenerateSignalAsync(simulation, cancellationToken);
        await _signalRepository.AddAsync(signal, cancellationToken);
        await _tradeExecutionGateway.ExecuteAsync(simulation, signal, cancellationToken);

        await _unitOfWork.SaveChangesAsync(cancellationToken);
    }
}