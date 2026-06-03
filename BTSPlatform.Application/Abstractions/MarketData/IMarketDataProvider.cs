namespace BTSPlatform.Application.Abstractions.MarketData;

public interface IMarketDataProvider
{
    Task<decimal> GetLatestPriceAsync(string symbol, CancellationToken cancellationToken);
    Task<IReadOnlyCollection<BTSPlatform.Domain.Entities.MarketData>> GetHistoricalOhlcAsync(
        Guid tradingSimulationId,
        string symbol,
        DateTime fromUtc,
        DateTime toUtc,
        CancellationToken cancellationToken);
}