using BTSPlatform.Domain.Strategies;
using BTSPlatform.Domain.ValueObjects;
using Microsoft.Extensions.Options;

namespace BTSPlatform.Application.Configuration;

/// <summary>
/// Strategy settings shared by live simulation and backtest (section "TradingDecision").
/// </summary>
public sealed class TradingDecisionOptions
{
    public const string SectionName = "TradingDecision";

    /// <summary>Candle size the strategy decides on: one decision per closed candle.</summary>
    public string Timeframe { get; init; } = "4h";

    /// <summary>
    /// Closed candles given to the strategy on each decision (live and backtest use the same window,
    /// so indicators give identical values).
    /// </summary>
    public int HistoryCandles { get; init; } = 200;

    /// <summary>
    /// Live only: a closed candle is decided on only within this many minutes of its close. Older
    /// candles (a new or resumed simulation, a runner that was down) are skipped, so the first trade
    /// happens at the next candle close, at a price a backtest would also have used.
    /// </summary>
    public int MaxDecisionDelayMinutes { get; init; } = 15;

    public int RsiPeriod { get; init; } = 14;
    public int EmaFastPeriod { get; init; } = 12;
    public int EmaSlowPeriod { get; init; } = 26;
    public int MacdSignalPeriod { get; init; } = 9;

    public decimal RsiOversold { get; init; } = 30m;
    public decimal RsiOverbought { get; init; } = 70m;

    public int BuyScoreThreshold { get; init; } = 1;
    public int SellScoreThreshold { get; init; } = -1;

    public Timeframe ToTimeframe() => Domain.ValueObjects.Timeframe.Parse(Timeframe);

    public IndicatorStrategySettings ToStrategySettings() => new(
        RsiPeriod,
        EmaFastPeriod,
        EmaSlowPeriod,
        MacdSignalPeriod,
        RsiOversold,
        RsiOverbought,
        BuyScoreThreshold,
        SellScoreThreshold);
}

/// <summary>Fails application startup on invalid strategy settings, reusing the domain rules.</summary>
public sealed class TradingDecisionOptionsValidator : IValidateOptions<TradingDecisionOptions>
{
    /// <summary>One exchange page (1000 candles) minus the candle in progress and the one inside the close margin.</summary>
    public const int MaxHistoryCandles = 998;

    public ValidateOptionsResult Validate(string? name, TradingDecisionOptions options)
    {
        var section = TradingDecisionOptions.SectionName;
        try
        {
            _ = options.ToTimeframe();
            var strategy = new IndicatorScoreStrategy(options.ToStrategySettings());

            if (options.HistoryCandles < strategy.MinimumCandles || options.HistoryCandles > MaxHistoryCandles)
            {
                return ValidateOptionsResult.Fail(
                    $"Invalid '{section}' configuration: HistoryCandles must be between {strategy.MinimumCandles} and {MaxHistoryCandles}.");
            }

            if (options.MaxDecisionDelayMinutes <= 0)
            {
                return ValidateOptionsResult.Fail(
                    $"Invalid '{section}' configuration: MaxDecisionDelayMinutes must be greater than zero.");
            }

            return ValidateOptionsResult.Success;
        }
        catch (ArgumentException ex)
        {
            return ValidateOptionsResult.Fail($"Invalid '{section}' configuration: {ex.Message}");
        }
    }
}
