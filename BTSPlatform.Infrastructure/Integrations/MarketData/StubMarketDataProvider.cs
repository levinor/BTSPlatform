using BTSPlatform.Application.Abstractions.MarketData;
using BTSPlatform.Domain.ValueObjects;

namespace BTSPlatform.Infrastructure.Integrations.MarketData;

public sealed class StubMarketDataProvider : IMarketDataProvider
{
    public Task<decimal> GetLatestPriceAsync(string symbol, CancellationToken cancellationToken)
    {
        // Placeholder deterministic price for local development.
        return Task.FromResult(68_000m);
    }

    public Task<IReadOnlyCollection<BTSPlatform.Domain.Entities.MarketData>> GetHistoricalOhlcAsync(
        Guid tradingSimulationId,
        string symbol,
        DateTime fromUtc,
        DateTime toUtc,
        CancellationToken cancellationToken)
    {
        var result = new[]
        {
            BTSPlatform.Domain.Entities.MarketData.Create(
                tradingSimulationId,
                DateTime.UtcNow,
                new Price(67_500m),
                new Price(68_000m),
                new Price(68_100m),
                new Price(67_400m),
                1_000m)
        };

        return Task.FromResult<IReadOnlyCollection<BTSPlatform.Domain.Entities.MarketData>>(result);
    }
}