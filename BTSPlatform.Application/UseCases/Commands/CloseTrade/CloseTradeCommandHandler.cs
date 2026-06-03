using BTSPlatform.Application.Abstractions.Persistence;
using BTSPlatform.Application.Common.CQRS;
using BTSPlatform.Application.Contracts;
using BTSPlatform.Domain.Enums;
using BTSPlatform.Domain.ValueObjects;

namespace BTSPlatform.Application.UseCases.Commands.CloseTrade;

public sealed class CloseTradeCommandHandler : ICommandHandler<CloseTradeCommand, TradeDto>
{
    private readonly ITradeRepository _tradeRepository;
    private readonly IPositionRepository _positionRepository;
    private readonly IUnitOfWork _unitOfWork;

    public CloseTradeCommandHandler(
        ITradeRepository tradeRepository,
        IPositionRepository positionRepository,
        IUnitOfWork unitOfWork)
    {
        _tradeRepository = tradeRepository;
        _positionRepository = positionRepository;
        _unitOfWork = unitOfWork;
    }

    public async Task<TradeDto> HandleAsync(CloseTradeCommand command, CancellationToken cancellationToken)
    {
        var trade = await _tradeRepository.GetByIdAsync(command.TradeId, cancellationToken)
            ?? throw new KeyNotFoundException($"Trade '{command.TradeId}' was not found.");

        if (trade.TradingSimulationId != command.TradingSimulationId)
        {
            throw new InvalidOperationException("Trade does not belong to the specified simulation.");
        }

        trade.Close();

        if (trade.Type == TradeType.Sell && command.ExecutionPrice is decimal executionPrice)
        {
            if (executionPrice <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(command.ExecutionPrice), "ExecutionPrice must be greater than zero.");
            }

            var openPosition = await _positionRepository.GetOldestOpenBySimulationAsync(command.TradingSimulationId, cancellationToken);
            if (openPosition is not null)
            {
                openPosition.Close(new Price(executionPrice));
            }
        }

        await _unitOfWork.SaveChangesAsync(cancellationToken);

        return new TradeDto(
            trade.Id,
            trade.TradingSimulationId,
            MapTradeType(trade.Type),
            trade.Amount.Value,
            trade.Price.Value,
            trade.Timestamp,
            TradeStatusDto.Closed);
    }

    private static TradeTypeDto MapTradeType(TradeType type) => type switch
    {
        TradeType.Buy => TradeTypeDto.Buy,
        TradeType.Sell => TradeTypeDto.Sell,
        _ => throw new ArgumentOutOfRangeException(nameof(type), type, null)
    };
}