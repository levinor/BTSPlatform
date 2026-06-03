namespace BTSPlatform.Application.Abstractions.MachineLearning;

public interface IMachineLearningSignalProvider
{
    Task<string> GetSignalAsync(string symbol, CancellationToken cancellationToken);
}