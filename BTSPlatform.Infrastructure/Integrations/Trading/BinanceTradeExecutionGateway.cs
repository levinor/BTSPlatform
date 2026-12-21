using BTSPlatform.Application.Abstractions.Trading;
using BTSPlatform.Domain.Entities;

namespace BTSPlatform.Infrastructure.Integrations.Trading;

public sealed class BinanceTradeExecutionGateway : ITradeExecutionGateway
{
    public Task ExecuteAsync(TradingSimulation simulation, Signal signal, CancellationToken cancellationToken)
    {
        // Future real-trading adapter point for Binance order placement.
        return Task.CompletedTask;
    }

    public Task CloseOpenPositionsAsync(TradingSimulation simulation, CancellationToken cancellationToken)
    {
        return Task.CompletedTask;
    }
}