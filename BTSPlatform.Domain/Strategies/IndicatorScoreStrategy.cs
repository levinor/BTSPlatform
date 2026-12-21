using BTSPlatform.Domain.Enums;
using BTSPlatform.Domain.Indicators;
using BTSPlatform.Domain.ValueObjects;

namespace BTSPlatform.Domain.Strategies;

/// <summary>
/// Settings of <see cref="IndicatorScoreStrategy"/>. Validated on construction, so invalid
/// configuration fails at startup and invalid backtest parameters fail the request.
/// </summary>
public sealed record IndicatorStrategySettings
{
    /// <summary>Longest indicator period accepted (keeps the required history small and free of overflow).</summary>
    public const int MaxPeriod = 500;

    public IndicatorStrategySettings(
        int rsiPeriod,
        int emaFastPeriod,
        int emaSlowPeriod,
        int macdSignalPeriod,
        decimal rsiOversold,
        decimal rsiOverbought,
        int buyScoreThreshold,
        int sellScoreThreshold)
    {
        if (rsiPeriod < 2 || emaFastPeriod < 2 || macdSignalPeriod < 2)
        {
            throw new ArgumentOutOfRangeException(nameof(rsiPeriod), "Indicator periods (RSI, EMA fast, MACD signal) must be at least 2.");
        }

        if (rsiPeriod > MaxPeriod || emaSlowPeriod > MaxPeriod || macdSignalPeriod > MaxPeriod)
        {
            throw new ArgumentOutOfRangeException(nameof(emaSlowPeriod), $"Indicator periods must be at most {MaxPeriod}.");
        }

        if (emaSlowPeriod <= emaFastPeriod)
        {
            throw new ArgumentOutOfRangeException(nameof(emaSlowPeriod), "EMA slow period must be greater than EMA fast period.");
        }

        if (rsiOversold < 0 || rsiOverbought > 100 || rsiOversold >= rsiOverbought)
        {
            throw new ArgumentOutOfRangeException(nameof(rsiOversold), "RSI thresholds must satisfy 0 <= oversold < overbought <= 100.");
        }

        if (buyScoreThreshold <= sellScoreThreshold)
        {
            throw new ArgumentOutOfRangeException(nameof(buyScoreThreshold), "Buy score threshold must be greater than sell score threshold.");
        }

        RsiPeriod = rsiPeriod;
        EmaFastPeriod = emaFastPeriod;
        EmaSlowPeriod = emaSlowPeriod;
        MacdSignalPeriod = macdSignalPeriod;
        RsiOversold = rsiOversold;
        RsiOverbought = rsiOverbought;
        BuyScoreThreshold = buyScoreThreshold;
        SellScoreThreshold = sellScoreThreshold;
    }

    public int RsiPeriod { get; }
    public int EmaFastPeriod { get; }
    public int EmaSlowPeriod { get; }
    public int MacdSignalPeriod { get; }
    public decimal RsiOversold { get; }
    public decimal RsiOverbought { get; }
    public int BuyScoreThreshold { get; }
    public int SellScoreThreshold { get; }
}

/// <summary>
/// Scores three indicators on closing prices: RSI (oversold +1 / overbought -1), EMA trend
/// (fast above slow +1 / below -1) and MACD (above its signal line +1 / below -1).
/// Buys when the score reaches the buy threshold and sells when it falls to the sell threshold.
/// </summary>
public sealed class IndicatorScoreStrategy : IStrategy
{
    private readonly IndicatorStrategySettings _settings;

    public IndicatorScoreStrategy(IndicatorStrategySettings settings)
    {
        _settings = settings;
    }

    public int MinimumCandles =>
        Math.Max(_settings.EmaSlowPeriod + _settings.MacdSignalPeriod, _settings.RsiPeriod + 1);

    public StrategyDecision Decide(IReadOnlyList<Candle> closedCandles)
    {
        if (closedCandles.Count < MinimumCandles)
        {
            return StrategyDecision.Hold(
                $"Not enough closed candles for the indicators ({closedCandles.Count}/{MinimumCandles}).");
        }

        var closes = closedCandles.Select(x => x.Close).ToArray();
        var rsi = TechnicalIndicators.CalculateRsi(closes, _settings.RsiPeriod);
        var emaFast = TechnicalIndicators.CalculateEma(closes, _settings.EmaFastPeriod);
        var emaSlow = TechnicalIndicators.CalculateEma(closes, _settings.EmaSlowPeriod);
        var (macd, macdSignal, _) = TechnicalIndicators.CalculateMacd(
            closes, _settings.EmaFastPeriod, _settings.EmaSlowPeriod, _settings.MacdSignalPeriod);

        var score = 0;
        var reasons = new List<string>(3);

        if (rsi <= _settings.RsiOversold)
        {
            score++;
            reasons.Add($"RSI {rsi:F2} is oversold");
        }
        else if (rsi >= _settings.RsiOverbought)
        {
            score--;
            reasons.Add($"RSI {rsi:F2} is overbought");
        }

        if (emaFast > emaSlow)
        {
            score++;
            reasons.Add("EMA trend is bullish");
        }
        else if (emaFast < emaSlow)
        {
            score--;
            reasons.Add("EMA trend is bearish");
        }

        if (macd > macdSignal)
        {
            score++;
            reasons.Add("MACD is above its signal line");
        }
        else if (macd < macdSignal)
        {
            score--;
            reasons.Add("MACD is below its signal line");
        }

        var action = score >= _settings.BuyScoreThreshold
            ? SignalType.Buy
            : score <= _settings.SellScoreThreshold
                ? SignalType.Sell
                : SignalType.Hold;

        var reason = reasons.Count == 0
            ? $"No indicator signal. Score={score}."
            : $"{string.Join("; ", reasons)}. Score={score}.";

        return new StrategyDecision(action, reason);
    }
}
