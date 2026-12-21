using BTSPlatform.Application.Abstractions.Trading;
using BTSPlatform.Domain.Entities;

namespace BTSPlatform.Infrastructure.Integrations.Trading;

public sealed class PaperTradeExecutionGateway : ITradeExecutionGateway
{
    public Task ExecuteAsync(TradingSimulation simulation, Signal signal, CancellationToken cancellationToken)
    {
        // Intentional no-op gateway.
        // Kept as a lightweight fallback for non-simulation dry runs.
        return Task.CompletedTask;
    }

    public Task CloseOpenPositionsAsync(TradingSimulation simulation, CancellationToken cancellationToken)
    {
        return Task.CompletedTask;
    }
}