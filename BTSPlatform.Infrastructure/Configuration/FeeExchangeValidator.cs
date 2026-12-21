using BTSPlatform.Application.Abstractions.Providers;
using BTSPlatform.Application.Configuration;
using Microsoft.Extensions.Options;

namespace BTSPlatform.Infrastructure.Configuration;

/// <summary>
/// Fails startup when 'Fees:DefaultExchange' names an exchange that is not registered, instead of
/// failing later on the first trade.
/// </summary>
public sealed class FeeExchangeValidator : IValidateOptions<FeeOptions>
{
    private readonly IExchangeProviderRegistry _registry;

    public FeeExchangeValidator(IExchangeProviderRegistry registry)
    {
        _registry = registry;
    }

    public ValidateOptionsResult Validate(string? name, FeeOptions options) =>
        _registry.GetByName(options.DefaultExchange) is null
            ? ValidateOptionsResult.Fail(
                $"Invalid '{FeeOptions.SectionName}' configuration: DefaultExchange '{options.DefaultExchange}' is not a registered exchange.")
            : ValidateOptionsResult.Success;
}
