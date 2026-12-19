using BTSPlatform.Application.Abstractions.MachineLearning;
using BTSPlatform.Application.Abstractions.MarketData;
using BTSPlatform.Domain.Enums;
using BTSPlatform.Domain.ValueObjects;
using BTSPlatform.Infrastructure.Configuration;
using BTSPlatform.Infrastructure.Integrations.Trading.Indicators;
using Microsoft.Extensions.Options;

namespace BTSPlatform.Infrastructure.Integrations.MachineLearning;

public sealed class MarketMomentumMachineLearningSignalProvider : IMachineLearningSignalProvider
{
    private readonly IMarketDataProvider _marketDataProvider;
    private readonly MachineLearningOptions _options;

    public MarketMomentumMachineLearningSignalProvider(
        IMarketDataProvider marketDataProvider,
        IOptions<MachineLearningOptions> options)
    {
        _marketDataProvider = marketDataProvider;
        _options = options.Value;
    }

    public async Task<MachineLearningPredictionResult> GetPredictionAsync(string symbol, CancellationToken cancellationToken)
    {
        var now = DateTime.UtcNow;
        var history = await _marketDataProvider.GetHistoricalOhlcAsync(
            Guid.Empty,
            symbol,
            now.AddHours(-Math.Max(24, _options.LookbackHours)),
            now,
            cancellationToken);

        var closes = history
            .OrderBy(x => x.Timestamp)
            .Select(x => x.Close.Value)
            .ToArray();

        var minimumCandles = Math.Max(_options.LongWindow, _options.RsiPeriod + 1);
        if (closes.Length < minimumCandles)
        {
            return new MachineLearningPredictionResult(PredictedDirection.Neutral, new ConfidenceScore(0.5m), "HOLD");
        }

        var emaShort = TechnicalIndicators.CalculateEma(closes, _options.ShortWindow);
        var emaLong = TechnicalIndicators.CalculateEma(closes, _options.LongWindow);
        var rsi = TechnicalIndicators.CalculateRsi(closes, _options.RsiPeriod);
        var anchorIndex = Math.Max(0, closes.Length - Math.Min(_options.ShortWindow, closes.Length));
        var anchor = closes[anchorIndex];
        if (anchor <= 0)
        {
            return new MachineLearningPredictionResult(PredictedDirection.Neutral, new ConfidenceScore(0.5m), "HOLD");
        }

        var recentReturn = (closes[^1] - anchor) / anchor;
        decimal score = 0m;

        if (emaShort > emaLong)
        {
            score += 0.45m;
        }
        else if (emaShort < emaLong)
        {
            score -= 0.45m;
        }

        if (recentReturn >= _options.PositiveReturnThreshold)
        {
            score += 0.35m;
        }
        else if (recentReturn <= _options.NegativeReturnThreshold)
        {
            score -= 0.35m;
        }

        if (rsi <= 38m)
        {
            score += 0.20m;
        }
        else if (rsi >= 62m)
        {
            score -= 0.20m;
        }

        if (score >= _options.BuyThreshold)
        {
            return new MachineLearningPredictionResult(
                PredictedDirection.Up,
                new ConfidenceScore(Math.Min(1m, 0.5m + score)),
                "BUY");
        }

        if (score <= -_options.SellThreshold)
        {
            return new MachineLearningPredictionResult(
                PredictedDirection.Down,
                new ConfidenceScore(Math.Min(1m, 0.5m + Math.Abs(score))),
                "SELL");
        }

        return new MachineLearningPredictionResult(
            PredictedDirection.Neutral,
            new ConfidenceScore(Math.Max(0m, 0.6m - Math.Abs(score))),
            "HOLD");
    }
}