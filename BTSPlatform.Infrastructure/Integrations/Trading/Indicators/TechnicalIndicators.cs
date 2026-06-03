namespace BTSPlatform.Infrastructure.Integrations.Trading.Indicators;

public static class TechnicalIndicators
{
    public static decimal CalculateRsi(IReadOnlyList<decimal> closes, int period)
    {
        if (closes.Count <= period)
        {
            throw new ArgumentException("Not enough data points to calculate RSI.", nameof(closes));
        }

        var gains = 0m;
        var losses = 0m;

        for (var i = 1; i <= period; i++)
        {
            var change = closes[i] - closes[i - 1];
            if (change >= 0)
            {
                gains += change;
            }
            else
            {
                losses -= change;
            }
        }

        var avgGain = gains / period;
        var avgLoss = losses / period;

        for (var i = period + 1; i < closes.Count; i++)
        {
            var change = closes[i] - closes[i - 1];
            var gain = change > 0 ? change : 0m;
            var loss = change < 0 ? -change : 0m;

            avgGain = ((avgGain * (period - 1)) + gain) / period;
            avgLoss = ((avgLoss * (period - 1)) + loss) / period;
        }

        if (avgLoss == 0)
        {
            return 100m;
        }

        var rs = avgGain / avgLoss;
        return 100m - (100m / (1m + rs));
    }

    public static decimal CalculateEma(IReadOnlyList<decimal> values, int period)
    {
        if (values.Count < period)
        {
            throw new ArgumentException("Not enough data points to calculate EMA.", nameof(values));
        }

        return BuildEmaSeries(values, period)[^1];
    }

    public static (decimal Macd, decimal Signal, decimal Histogram) CalculateMacd(
        IReadOnlyList<decimal> closes,
        int fastPeriod,
        int slowPeriod,
        int signalPeriod)
    {
        if (closes.Count < slowPeriod + signalPeriod)
        {
            throw new ArgumentException("Not enough data points to calculate MACD.", nameof(closes));
        }

        var emaFast = BuildEmaSeries(closes, fastPeriod);
        var emaSlow = BuildEmaSeries(closes, slowPeriod);

        var macdSeries = new List<decimal>();
        for (var i = slowPeriod - 1; i < closes.Count; i++)
        {
            macdSeries.Add(emaFast[i] - emaSlow[i]);
        }

        var signalSeries = BuildEmaSeries(macdSeries, signalPeriod);
        var macdValue = macdSeries[^1];
        var signalValue = signalSeries[^1];
        return (macdValue, signalValue, macdValue - signalValue);
    }

    private static decimal[] BuildEmaSeries(IReadOnlyList<decimal> values, int period)
    {
        if (values.Count < period)
        {
            throw new ArgumentException("Not enough data points to calculate EMA series.", nameof(values));
        }

        var ema = new decimal[values.Count];
        var smoothing = 2m / (period + 1);

        var initial = values.Take(period).Average();
        for (var i = 0; i < period - 1; i++)
        {
            ema[i] = initial;
        }

        ema[period - 1] = initial;

        for (var i = period; i < values.Count; i++)
        {
            ema[i] = (values[i] * smoothing) + (ema[i - 1] * (1 - smoothing));
        }

        return ema;
    }
}