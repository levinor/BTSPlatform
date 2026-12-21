using Microsoft.Extensions.Options;

namespace BTSPlatform.Application.Configuration;

/// <summary>
/// Trading cost settings. The taker fee comes from the exchange provider; slippage is an estimate.
/// </summary>
public sealed class FeeOptions
{
    public const string SectionName = "Fees";

    /// <summary>Estimated price impact per execution, as a fraction (0.0005 = 0.05 %).</summary>
    public decimal SlippageRate { get; init; } = 0.0005m;

    /// <summary>Exchange whose fees apply when a simulation has no preferred exchange.</summary>
    public string DefaultExchange { get; init; } = "Binance";
}

public sealed class FeeOptionsValidator : IValidateOptions<FeeOptions>
{
    public ValidateOptionsResult Validate(string? name, FeeOptions options)
    {
        var failures = new List<string>();

        if (options.SlippageRate < 0 || options.SlippageRate >= 1)
        {
            failures.Add($"'{FeeOptions.SectionName}:SlippageRate' must be in [0, 1) (0.0005 = 0.05 %).");
        }

        if (string.IsNullOrWhiteSpace(options.DefaultExchange))
        {
            failures.Add($"'{FeeOptions.SectionName}:DefaultExchange' is required.");
        }

        return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
    }
}
