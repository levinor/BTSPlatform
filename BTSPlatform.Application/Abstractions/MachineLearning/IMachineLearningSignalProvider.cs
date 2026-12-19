namespace BTSPlatform.Application.Abstractions.MachineLearning;

public interface IMachineLearningSignalProvider
{
    Task<MachineLearningPredictionResult> GetPredictionAsync(string symbol, CancellationToken cancellationToken);
}