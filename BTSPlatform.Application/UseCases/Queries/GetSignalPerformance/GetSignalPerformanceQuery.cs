using BTSPlatform.Application.Common.CQRS;
using BTSPlatform.Application.Contracts;

namespace BTSPlatform.Application.UseCases.Queries.GetSignalPerformance;

public sealed record GetSignalPerformanceQuery(
    Guid TradingSimulationId,
    int Limit = 200,
    int LookaheadMinutes = 60,
    decimal HoldTolerancePercent = 0.005m) : IQuery<SignalPerformanceDto>;