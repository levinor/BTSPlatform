using BTSPlatform.Domain.Entities;

namespace BTSPlatform.Application.Abstractions.Trading;

public interface ITradeExecutionGateway
{
    Task ExecuteAsync(TradingSimulation simulation, Signal signal, CancellationToken cancellationToken);
    Task CloseOpenPositionsAsync(TradingSimulation simulation, CancellationToken cancellationToken);
}