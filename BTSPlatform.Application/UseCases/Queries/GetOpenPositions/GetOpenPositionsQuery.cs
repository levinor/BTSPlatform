using BTSPlatform.Application.Common.CQRS;
using BTSPlatform.Application.Contracts;

namespace BTSPlatform.Application.UseCases.Queries.GetOpenPositions;

public sealed record GetOpenPositionsQuery(Guid TradingSimulationId) : IQuery<IReadOnlyCollection<PositionDto>>;