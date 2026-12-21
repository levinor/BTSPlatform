using BTSPlatform.Application.Abstractions.Providers;
using BTSPlatform.Application.Abstractions.Trading;
using BTSPlatform.Application.Configuration;
using BTSPlatform.Domain.Entities;
using BTSPlatform.Domain.ValueObjects;
using Microsoft.Extensions.Options;

namespace BTSPlatform.Application.Services;

/// <summary>
/// Taker fee from the simulation's exchange (or the default one) plus the configured slippage.
/// </summary>
public sealed class ExchangeFeeScheduleProvider : IFeeScheduleProvider
{
    private readonly IExchangeProviderRegistry _exchangeProviderRegistry;
    private readonly FeeOptions _options;

    public ExchangeFeeScheduleProvider(IExchangeProviderRegistry exchangeProviderRegistry, IOptions<FeeOptions> options)
    {
        _exchangeProviderRegistry = exchangeProviderRegistry;
        _options = options.Value;
    }

    public async Task<FeeSchedule> GetForAsync(TradingSimulation simulation, CancellationToken cancellationToken)
    {
        var exchangeName = simulation.PreferredExchange ?? _options.DefaultExchange;
        var exchange = _exchangeProviderRegistry.GetByName(exchangeName)
            ?? throw new InvalidOperationException($"Exchange provider '{exchangeName}' is not registered.");

        var takerFeeRate = await exchange.GetTakerFeeRateAsync(cancellationToken);
        return new FeeSchedule(takerFeeRate, _options.SlippageRate);
    }
}
