namespace BTSPlatform.Application.Abstractions.Providers;

public interface IExchangeProvider
{
    string Name { get; }
    Task<bool> IsHealthyAsync(CancellationToken cancellationToken);
    Task<decimal> GetTakerFeeRateAsync(CancellationToken cancellationToken);
}