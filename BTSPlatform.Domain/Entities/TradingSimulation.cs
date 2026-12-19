using BTSPlatform.Domain.Enums;
using BTSPlatform.Domain.ValueObjects;

namespace BTSPlatform.Domain.Entities;

public sealed class TradingSimulation
{
    private readonly List<Trade> _trades = [];
    private readonly List<Position> _positions = [];
    private readonly List<Prediction> _predictions = [];
    private readonly List<Signal> _signals = [];
    private readonly List<MarketData> _marketData = [];

    private TradingSimulation()
    {
    }

    public Guid Id { get; private set; }
    public TradingPair Pair { get; private set; }
    public decimal InitialCapital { get; private set; }
    public string? PreferredExchange { get; private set; }
    public SimulationStatus Status { get; private set; }
    public DateTime CreatedUtc { get; private set; }
    public DateTime? StartedUtc { get; private set; }
    public IReadOnlyCollection<Trade> Trades => _trades;
    public IReadOnlyCollection<Position> Positions => _positions;
    public IReadOnlyCollection<Prediction> Predictions => _predictions;
    public IReadOnlyCollection<Signal> Signals => _signals;
    public IReadOnlyCollection<MarketData> MarketDataPoints => _marketData;

    public static TradingSimulation Create(TradingPair pair, decimal initialCapital, string? preferredExchange)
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
            PreferredExchange = string.IsNullOrWhiteSpace(preferredExchange) ? null : preferredExchange,
            Status = SimulationStatus.Pending,
            CreatedUtc = DateTime.UtcNow
        };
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

    public void AddTrade(Trade trade)
    {
        _trades.Add(trade);
    }

    public void AddPosition(Position position)
    {
        _positions.Add(position);
    }

    public void AddPrediction(Prediction prediction)
    {
        _predictions.Add(prediction);
    }

    public void AddSignal(Signal signal)
    {
        _signals.Add(signal);
    }

    public void AddMarketData(MarketData marketData)
    {
        _marketData.Add(marketData);
    }
}