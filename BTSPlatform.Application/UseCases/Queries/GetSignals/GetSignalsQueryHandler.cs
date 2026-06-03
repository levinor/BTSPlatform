using BTSPlatform.Application.Abstractions.Persistence;
using BTSPlatform.Application.Common.CQRS;
using BTSPlatform.Application.Contracts;
using BTSPlatform.Domain.Enums;

namespace BTSPlatform.Application.UseCases.Queries.GetSignals;

public sealed class GetSignalsQueryHandler : IQueryHandler<GetSignalsQuery, IReadOnlyCollection<SignalDto>>
{
    private readonly ISignalRepository _signalRepository;

    public GetSignalsQueryHandler(ISignalRepository signalRepository)
    {
        _signalRepository = signalRepository;
    }

    public async Task<IReadOnlyCollection<SignalDto>> HandleAsync(GetSignalsQuery query, CancellationToken cancellationToken)
    {
        var signals = await _signalRepository.ListBySimulationAsync(query.TradingSimulationId, query.Limit, cancellationToken);
        return signals.Select(ToDto).ToArray();
    }

    private static SignalDto ToDto(Domain.Entities.Signal signal)
    {
        return new SignalDto(
            signal.Id,
            signal.TradingSimulationId,
            MapSignalType(signal.Type),
            signal.Reason,
            signal.Timestamp);
    }

    private static SignalTypeDto MapSignalType(SignalType signalType) => signalType switch
    {
        SignalType.Buy => SignalTypeDto.Buy,
        SignalType.Sell => SignalTypeDto.Sell,
        SignalType.Hold => SignalTypeDto.Hold,
        _ => throw new ArgumentOutOfRangeException(nameof(signalType), signalType, null)
    };
}