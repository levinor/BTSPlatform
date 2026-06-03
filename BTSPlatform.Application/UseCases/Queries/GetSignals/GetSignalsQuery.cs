using BTSPlatform.Application.Common.CQRS;
using BTSPlatform.Application.Contracts;

namespace BTSPlatform.Application.UseCases.Queries.GetSignals;

public sealed record GetSignalsQuery(
    Guid TradingSimulationId,
    int Limit = 200) : IQuery<IReadOnlyCollection<SignalDto>>;