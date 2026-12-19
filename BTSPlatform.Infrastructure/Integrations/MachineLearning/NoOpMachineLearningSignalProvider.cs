using BTSPlatform.Application.Abstractions.MachineLearning;
using BTSPlatform.Domain.Enums;
using BTSPlatform.Domain.ValueObjects;

namespace BTSPlatform.Infrastructure.Integrations.MachineLearning;

public sealed class NoOpMachineLearningSignalProvider : IMachineLearningSignalProvider
{
    public Task<MachineLearningPredictionResult> GetPredictionAsync(string symbol, CancellationToken cancellationToken)
    {
        return Task.FromResult(new MachineLearningPredictionResult(
            PredictedDirection.Neutral,
            new ConfidenceScore(0.5m),
            "HOLD"));
    }
}