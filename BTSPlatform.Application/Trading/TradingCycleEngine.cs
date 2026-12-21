using BTSPlatform.Application.Abstractions.Trading;
using BTSPlatform.Domain.Entities;
using BTSPlatform.Domain.Enums;
using BTSPlatform.Domain.Services;
using BTSPlatform.Domain.Strategies;
using BTSPlatform.Domain.ValueObjects;

namespace BTSPlatform.Application.Trading;

/// <summary>Everything one cycle needs. Built by the live runner and by the backtest the same way.</summary>
/// <param name="ClosedCandles">Closed candles, ascending; the last one is the most recently closed.</param>
/// <param name="Move">Prices seen since the previous cycle (live: one price; backtest: the candle range).</param>
/// <param name="NowUtc">Cycle time: live clock, or the candle close time in a backtest.</param>
/// <param name="MaxDecisionDelay">
/// Live only: how long after a candle closes a decision on it may still be taken. A simulation that
/// starts or resumes mid-candle (or a runner that was down) does not act on an old candle at today's
/// price, which no backtest could reproduce; it waits for the next close. Null = no limit (backtest).
/// </param>
public sealed record CycleContext(
    IStrategy Strategy,
    RiskLimits Limits,
    IReadOnlyList<Candle> ClosedCandles,
    MarketMove Move,
    DateTime NowUtc,
    TimeSpan? MaxDecisionDelay = null);

/// <summary>What a cycle did. New entities must be persisted by live callers; backtests discard them.</summary>
public sealed class CycleOutcome
{
    public List<Signal> Signals { get; } = [];
    public List<Trade> Trades { get; } = [];
    public List<Position> Positions { get; } = [];

    /// <summary>Stop-loss / take-profit executed in this cycle, if any.</summary>
    public ProtectiveExit? ProtectiveExit { get; set; }

    /// <summary>Strategy action when a new closed candle was decided on (null when no decision was due).</summary>
    public SignalType? Decision { get; set; }
}

/// <summary>
/// The single trading algorithm used by live simulation and by backtests:
/// <list type="number">
/// <item>Protective exits: if the move touched the stop-loss or take-profit, sell everything.</item>
/// <item>Decision: if a closed candle has not been decided on yet, ask the strategy and execute
/// its action at the latest price, sized by the risk policy.</item>
/// </list>
/// The simulation must be loaded with its open positions.
/// </summary>
public sealed class TradingCycleEngine
{
    private readonly IBroker _broker;

    public TradingCycleEngine(IBroker broker)
    {
        _broker = broker;
    }

    public async Task<CycleOutcome> RunAsync(
        TradingSimulation simulation,
        CycleContext context,
        CancellationToken cancellationToken)
    {
        var outcome = new CycleOutcome();
        if (simulation.Status != SimulationStatus.Running)
        {
            return outcome;
        }

        await ApplyProtectiveExitAsync(simulation, context, outcome, cancellationToken);

        if (context.ClosedCandles.Count > 0
            && simulation.TryBeginDecision(context.ClosedCandles[^1].OpenTimeUtc))
        {
            var closedAgo = context.NowUtc - simulation.Timeframe.CloseTimeOf(context.ClosedCandles[^1].OpenTimeUtc);
            if (context.MaxDecisionDelay is TimeSpan maxDelay && closedAgo > maxDelay)
            {
                outcome.Signals.Add(Signal.Create(
                    simulation.Id,
                    SignalType.Hold,
                    $"No decision: the last candle closed {closedAgo.TotalMinutes:F0} min ago; waiting for the next candle to close.",
                    context.NowUtc));
            }
            else
            {
                await DecideAsync(simulation, context, outcome, cancellationToken);
            }
        }

        return outcome;
    }

    private async Task ApplyProtectiveExitAsync(
        TradingSimulation simulation,
        CycleContext context,
        CycleOutcome outcome,
        CancellationToken cancellationToken)
    {
        var exit = RiskPolicy.EvaluateProtectiveExit(simulation, context.Move, context.Limits);
        if (exit is null)
        {
            return;
        }

        var trade = await _broker.SellAllAsync(simulation, exit.FillPrice, context.NowUtc, cancellationToken);
        if (trade is null)
        {
            return;
        }

        outcome.Trades.Add(trade);
        outcome.ProtectiveExit = exit.Kind;

        // The executed price (after slippage), as recorded in the trade history.
        var reason = exit.Kind == ProtectiveExit.StopLoss
            ? $"Stop-loss reached: sold at {trade.Price.Value}."
            : $"Take-profit reached: sold at {trade.Price.Value}.";
        outcome.Signals.Add(Signal.Create(simulation.Id, SignalType.Sell, reason, context.NowUtc));
    }

    private async Task DecideAsync(
        TradingSimulation simulation,
        CycleContext context,
        CycleOutcome outcome,
        CancellationToken cancellationToken)
    {
        var decision = context.Strategy.Decide(context.ClosedCandles);
        outcome.Decision = decision.Action;

        var price = new Price(context.Move.Last);
        var (type, reason) = decision.Action switch
        {
            SignalType.Buy => await BuyAsync(simulation, context, price, decision, outcome, cancellationToken),
            SignalType.Sell => await SellAsync(simulation, context, price, decision, outcome, cancellationToken),
            _ => (SignalType.Hold, decision.Reason)
        };

        outcome.Signals.Add(Signal.Create(simulation.Id, type, reason, context.NowUtc));
    }

    private async Task<(SignalType, string)> BuyAsync(
        TradingSimulation simulation,
        CycleContext context,
        Price price,
        StrategyDecision decision,
        CycleOutcome outcome,
        CancellationToken cancellationToken)
    {
        var budget = RiskPolicy.CalculateBuyBudget(simulation, price, context.Limits);
        if (budget <= 0)
        {
            return (SignalType.Hold, $"Buy skipped: no cash available, max exposure reached or order below the minimum. {decision.Reason}");
        }

        var result = await _broker.BuyAsync(
            simulation, price, budget, context.Limits.MinOrderNotional, context.NowUtc, cancellationToken);
        if (result is null)
        {
            return (SignalType.Hold, $"Buy skipped: order below the minimum size after fees. {decision.Reason}");
        }

        outcome.Trades.Add(result.Trade);
        outcome.Positions.Add(result.Position);
        return (SignalType.Buy, decision.Reason);
    }

    private async Task<(SignalType, string)> SellAsync(
        TradingSimulation simulation,
        CycleContext context,
        Price price,
        StrategyDecision decision,
        CycleOutcome outcome,
        CancellationToken cancellationToken)
    {
        var trade = await _broker.SellAllAsync(simulation, price, context.NowUtc, cancellationToken);
        if (trade is null)
        {
            return (SignalType.Hold, $"Sell skipped: no open position. {decision.Reason}");
        }

        outcome.Trades.Add(trade);
        return (SignalType.Sell, decision.Reason);
    }
}
