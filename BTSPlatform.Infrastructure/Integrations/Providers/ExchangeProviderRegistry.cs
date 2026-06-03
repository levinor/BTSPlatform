using BTSPlatform.Application.Abstractions.Providers;

namespace BTSPlatform.Infrastructure.Integrations.Providers;

public sealed class ExchangeProviderRegistry : IExchangeProviderRegistry
{
    private readonly IReadOnlyDictionary<string, IExchangeProvider> _providers;

    public ExchangeProviderRegistry(IEnumerable<IExchangeProvider> providers)
    {
        _providers = providers.ToDictionary(x => x.Name, StringComparer.OrdinalIgnoreCase);
    }

    public IReadOnlyCollection<string> GetAvailableProviders()
    {
        return _providers.Keys.ToArray();
    }

    public IExchangeProvider? GetByName(string providerName)
    {
        return _providers.GetValueOrDefault(providerName);
    }
}