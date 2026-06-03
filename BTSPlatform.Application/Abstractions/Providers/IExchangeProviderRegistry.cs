namespace BTSPlatform.Application.Abstractions.Providers;

public interface IExchangeProviderRegistry
{
    IReadOnlyCollection<string> GetAvailableProviders();
    IExchangeProvider? GetByName(string providerName);
}