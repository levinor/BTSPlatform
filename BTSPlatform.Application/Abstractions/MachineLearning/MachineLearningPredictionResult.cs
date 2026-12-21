using BTSPlatform.Domain.Enums;
using BTSPlatform.Domain.ValueObjects;

namespace BTSPlatform.Application.Abstractions.MachineLearning;

public sealed record MachineLearningPredictionResult(
    PredictedDirection Direction,
    ConfidenceScore Confidence,
    string Label);