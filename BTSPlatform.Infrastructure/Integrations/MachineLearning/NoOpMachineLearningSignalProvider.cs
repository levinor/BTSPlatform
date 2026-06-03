using BTSPlatform.Application.Abstractions.MachineLearning;

namespace BTSPlatform.Infrastructure.Integrations.MachineLearning;

public sealed class NoOpMachineLearningSignalProvider : IMachineLearningSignalProvider
{
    public Task<string> GetSignalAsync(string symbol, CancellationToken cancellationToken)
    {
        return Task.FromResult("HOLD");
    }
}