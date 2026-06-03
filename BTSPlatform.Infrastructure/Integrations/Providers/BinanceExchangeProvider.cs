using BTSPlatform.Application.Abstractions.Providers;

namespace BTSPlatform.Infrastructure.Integrations.Providers;

public sealed class BinanceExchangeProvider : IExchangeProvider
{
    public string Name => "Binance";

    public Task<bool> IsHealthyAsync(CancellationToken cancellationToken)
    {
        return Task.FromResult(true);
    }

    public Task<decimal> GetTakerFeeRateAsync(CancellationToken cancellationToken)
    {
        return Task.FromResult(0.001m);
    }
}