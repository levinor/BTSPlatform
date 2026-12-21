using BTSPlatform.Domain.Enums;
using BTSPlatform.Domain.ValueObjects;

namespace BTSPlatform.Domain.Strategies;

/// <summary>
/// A trading strategy: a pure function of the closed candles. No I/O, no clock, no account state,
/// so the same instance gives the same answer in a backtest and in live trading.
/// Position sizing, cash and stop-loss rules are not the strategy's job (see RiskPolicy).
/// </summary>
public interface IStrategy
{
    /// <summary>Fewest closed candles needed for a meaningful decision; fewer means Hold.</summary>
    int MinimumCandles { get; }

    /// <param name="closedCandles">Closed candles in ascending time order; the last one just closed.</param>
    StrategyDecision Decide(IReadOnlyList<Candle> closedCandles);
}

public sealed record StrategyDecision(SignalType Action, string Reason)
{
    public static StrategyDecision Hold(string reason) => new(SignalType.Hold, reason);
}
