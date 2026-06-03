using BTSPlatform.Domain.Enums;
using BTSPlatform.Domain.ValueObjects;

namespace BTSPlatform.Domain.Entities;

public sealed class Prediction
{
    private Prediction()
    {
    }

    public Guid Id { get; private set; }
    public DateTime Timestamp { get; private set; }
    public PredictedDirection PredictedDirection { get; private set; }
    public ConfidenceScore Confidence { get; private set; }
    public Guid TradingSimulationId { get; private set; }
    public TradingSimulation? TradingSimulation { get; private set; }

    public static Prediction Create(Guid tradingSimulationId, PredictedDirection predictedDirection, ConfidenceScore confidence, DateTime timestamp)
    {
        return new Prediction
        {
            Id = Guid.NewGuid(),
            TradingSimulationId = tradingSimulationId,
            Timestamp = DateTime.SpecifyKind(timestamp, DateTimeKind.Utc),
            PredictedDirection = predictedDirection,
            Confidence = confidence
        };
    }
}