using BTSPlatform.Domain.Enums;
using BTSPlatform.Domain.ValueObjects;

namespace BTSPlatform.Domain.Entities;

/// <summary>
/// Aggregate root of a simulated trading account. It owns the cash balance and the open positions,
/// and is the only way to buy or sell, so the accounting invariants always hold:
/// it never spends more cash than it has, every execution pays fees, and selling closes every open lot.
/// Operations that use positions require the open positions to be loaded.
/// </summary>
public sealed class TradingSimulation
{
    private readonly List<Trade> _trades = [];
    private readonly List<Position> _positions = [];
    private readonly List<Signal> _signals = [];
    private readonly List<MarketData> _marketData = [];

    private TradingSimulation()
    {
    }

    public Guid Id { get; private set; }
    public TradingPair Pair { get; private set; }
    public decimal InitialCapital { get; private set; }
    public decimal CashBalance { get; private set; }
    public decimal FeesPaid { get; private set; }

    /// <summary>Candle duration the strategy decides on.</summary>
    public Timeframe Timeframe { get; private set; } = Timeframe.FourHours;

    /// <summary>Open time of the last closed candle the strategy decided on (null before the first decision).</summary>
    public DateTime? LastDecisionCandleUtc { get; private set; }

    public string? PreferredExchange { get; private set; }
    public SimulationStatus Status { get; private set; }
    public DateTime CreatedUtc { get; private set; }
    public DateTime? StartedUtc { get; private set; }
    public IReadOnlyCollection<Trade> Trades => _trades;
    public IReadOnlyCollection<Position> Positions => _positions;
    public IReadOnlyCollection<Signal> Signals => _signals;
    public IReadOnlyCollection<MarketData> MarketDataPoints => _marketData;

    public IReadOnlyCollection<Position> OpenPositions =>
        _positions.Where(x => x.Status == PositionStatus.Open).ToArray();

    public decimal OpenQuantity => OpenPositions.Sum(x => x.Amount.Value);

    /// <summary>Quantity-weighted average entry price of open lots, fees excluded. Zero when flat.</summary>
    public decimal AverageEntryPrice
    {
        get
        {
            var open = OpenPositions;
            var quantity = open.Sum(x => x.Amount.Value);
            return quantity == 0 ? 0m : open.Sum(x => x.OpenPrice.Value * x.Amount.Value) / quantity;
        }
    }

    public static TradingSimulation Create(
        TradingPair pair,
        decimal initialCapital,
        string? preferredExchange,
        Timeframe? timeframe = null)
    {
        if (initialCapital <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(initialCapital), "Initial capital must be greater than zero.");
        }

        return new TradingSimulation
        {
            Id = Guid.NewGuid(),
            Pair = pair,
            InitialCapital = initialCapital,
            CashBalance = initialCapital,
            FeesPaid = 0m,
            Timeframe = timeframe ?? Timeframe.FourHours,
            PreferredExchange = string.IsNullOrWhiteSpace(preferredExchange) ? null : preferredExchange,
            Status = SimulationStatus.Pending,
            CreatedUtc = DateTime.UtcNow
        };
    }

    /// <summary>Cash plus open quantity valued at the market price (mark-to-market).</summary>
    public decimal Equity(Price marketPrice) => CashBalance + OpenQuantity * marketPrice.Value;

    /// <summary>
    /// Cash there would be after selling every open lot now, slippage and fees included
    /// (same per-lot rounding as <see cref="CloseAllPositions"/>).
    /// </summary>
    public decimal LiquidationValue(Price marketPrice, FeeSchedule fees)
    {
        var sellPrice = Money.RoundDown(fees.SellExecutionPrice(marketPrice.Value));
        var value = CashBalance;

        foreach (var position in OpenPositions)
        {
            var (proceeds, fee) = SellAmounts(position.Amount.Value, sellPrice, fees);
            value += proceeds - fee;
        }

        return value;
    }

    /// <summary>
    /// Claims the decision for the closed candle that opened at <paramref name="candleOpenUtc"/>.
    /// Returns false when that candle (or a later one) was already decided on, so the strategy
    /// never acts twice on the same candle, however often the cycle runs.
    /// </summary>
    public bool TryBeginDecision(DateTime candleOpenUtc)
    {
        var openUtc = DateTime.SpecifyKind(candleOpenUtc, DateTimeKind.Utc);
        if (LastDecisionCandleUtc is DateTime last && openUtc <= last)
        {
            return false;
        }

        LastDecisionCandleUtc = openUtc;
        return true;
    }

    /// <summary>
    /// Spends up to <paramref name="quoteBudget"/> (fee included) to open a new long lot.
    /// Returns null when the budget cannot buy the minimum tradable quantity (1e-8 units) or when the
    /// traded notional (fees excluded) would fall below <paramref name="minNotional"/>.
    /// </summary>
    public BuyResult? Buy(Price marketPrice, decimal quoteBudget, FeeSchedule fees, DateTime nowUtc, decimal minNotional = 0m)
    {
        EnsureRunning();

        if (quoteBudget <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(quoteBudget), "Budget must be greater than zero.");
        }

        if (quoteBudget > CashBalance)
        {
            throw new InvalidOperationException(
                $"Insufficient cash: budget {quoteBudget} exceeds balance {CashBalance}.");
        }

        var executionPrice = Money.RoundUp(fees.BuyExecutionPrice(marketPrice.Value));

        // Rounding notional and fee up can add up to ~3e-8; keeping that margin guarantees
        // notional + fee <= budget.
        var spendable = quoteBudget - 3 * Money.Step;
        var quantity = spendable <= 0
            ? 0m
            : Money.RoundDown(spendable / (1 + fees.TakerFeeRate) / executionPrice);
        if (quantity <= 0)
        {
            return null;
        }

        var notional = Money.RoundUp(quantity * executionPrice);
        var fee = Money.RoundUp(fees.FeeFor(notional));
        if (notional + fee > quoteBudget || notional < minNotional)
        {
            return null;
        }

        var amount = new TradeAmount(quantity);
        var price = new Price(executionPrice);
        var position = Position.Open(Id, price, amount, fee);
        var trade = Trade.CreateFilled(Id, TradeType.Buy, amount, price, fee, nowUtc);

        CashBalance -= notional + fee;
        FeesPaid += fee;
        _positions.Add(position);
        _trades.Add(trade);

        return new BuyResult(trade, position);
    }

    /// <summary>
    /// Sells every open lot at the market price. Returns null when there is nothing to sell.
    /// Allowed in any status so a paused simulation can still be flattened.
    /// </summary>
    public Trade? CloseAllPositions(Price marketPrice, FeeSchedule fees, DateTime nowUtc)
    {
        var open = OpenPositions;
        if (open.Count == 0)
        {
            return null;
        }

        var executionPrice = new Price(Money.RoundDown(fees.SellExecutionPrice(marketPrice.Value)));
        var totalQuantity = 0m;
        var totalFee = 0m;

        foreach (var position in open)
        {
            var (proceeds, fee) = SellAmounts(position.Amount.Value, executionPrice.Value, fees);

            position.Close(executionPrice, proceeds, fee);
            CashBalance += proceeds - fee;
            totalQuantity += position.Amount.Value;
            totalFee += fee;
        }

        FeesPaid += totalFee;

        var trade = Trade.CreateFilled(
            Id,
            TradeType.Sell,
            new TradeAmount(totalQuantity),
            executionPrice,
            totalFee,
            nowUtc);

        _trades.Add(trade);
        return trade;
    }

    public void MarkRunning()
    {
        Status = SimulationStatus.Running;
        StartedUtc ??= DateTime.UtcNow;
    }

    public void MarkCompleted()
    {
        Status = SimulationStatus.Completed;
    }

    public void MarkPaused()
    {
        Status = SimulationStatus.Paused;
    }

    public void MarkFailed()
    {
        Status = SimulationStatus.Failed;
    }

    public void AddSignal(Signal signal)
    {
        _signals.Add(signal);
    }

    public void AddMarketData(MarketData marketData)
    {
        _marketData.Add(marketData);
    }

    private void EnsureRunning()
    {
        if (Status != SimulationStatus.Running)
        {
            throw new InvalidOperationException($"Simulation must be running to trade (current status: {Status}).");
        }
    }

    /// <summary>Proceeds round down and the fee rounds up: never credit more than received.</summary>
    private static (decimal Proceeds, decimal Fee) SellAmounts(decimal quantity, decimal sellPrice, FeeSchedule fees)
    {
        var proceeds = Money.RoundDown(quantity * sellPrice);
        return (proceeds, Money.RoundUp(fees.FeeFor(proceeds)));
    }
}

public sealed record BuyResult(Trade Trade, Position Position);
