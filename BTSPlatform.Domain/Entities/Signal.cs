using BTSPlatform.Domain.Enums;

namespace BTSPlatform.Domain.Entities;

public sealed class Signal
{
    private Signal()
    {
    }

    public Guid Id { get; private set; }
    public SignalType Type { get; private set; }
    public string Reason { get; private set; } = string.Empty;
    public DateTime Timestamp { get; private set; }
    public Guid TradingSimulationId { get; private set; }
    public TradingSimulation? TradingSimulation { get; private set; }

    public static Signal Create(Guid tradingSimulationId, SignalType type, string reason, DateTime timestamp)
    {
        if (string.IsNullOrWhiteSpace(reason))
        {
            throw new ArgumentException("Reason is required.", nameof(reason));
        }

        return new Signal
        {
            Id = Guid.NewGuid(),
            TradingSimulationId = tradingSimulationId,
            Type = type,
            Reason = reason.Trim(),
            Timestamp = DateTime.SpecifyKind(timestamp, DateTimeKind.Utc)
        };
    }
}