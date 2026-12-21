using Microsoft.Extensions.Options;

namespace BTSPlatform.Infrastructure.Configuration;

public sealed class TradingDecisionOptions
{
    public const string SectionName = "TradingDecision";

    public int LookbackDays { get; init; } = 30;
    public int RsiPeriod { get; init; } = 14;
    public int EmaFastPeriod { get; init; } = 12;
    public int EmaSlowPeriod { get; init; } = 26;
    public int MacdSignalPeriod { get; init; } = 9;

    public decimal RsiOversold { get; init; } = 30m;
    public decimal RsiOverbought { get; init; } = 70m;

    public int BuyScoreThreshold { get; init; } = 1;
    public int SellScoreThreshold { get; init; } = -1;

    public string ExecutionProvider { get; init; } = "Paper";
}

public sealed class TradingDecisionOptionsValidator : IValidateOptions<TradingDecisionOptions>
{
    public ValidateOptionsResult Validate(string? name, TradingDecisionOptions options)
    {
        var failures = new List<string>();
        var section = TradingDecisionOptions.SectionName;

        if (options.LookbackDays <= 0)
        {
            failures.Add($"'{section}:LookbackDays' must be greater than zero.");
        }

        if (options.RsiPeriod < 2 || options.EmaFastPeriod < 2 || options.MacdSignalPeriod < 2)
        {
            failures.Add($"'{section}' periods (RsiPeriod, EmaFastPeriod, MacdSignalPeriod) must be at least 2.");
        }

        if (options.EmaSlowPeriod <= options.EmaFastPeriod)
        {
            failures.Add($"'{section}:EmaSlowPeriod' must be greater than EmaFastPeriod.");
        }

        if (options.RsiOversold < 0 || options.RsiOverbought > 100 || options.RsiOversold >= options.RsiOverbought)
        {
            failures.Add($"'{section}': RSI thresholds must satisfy 0 <= RsiOversold < RsiOverbought <= 100.");
        }

        if (options.BuyScoreThreshold <= options.SellScoreThreshold)
        {
            failures.Add($"'{section}:BuyScoreThreshold' must be greater than SellScoreThreshold.");
        }

        return failures.Count == 0
            ? ValidateOptionsResult.Success
            : ValidateOptionsResult.Fail(failures);
    }
}
