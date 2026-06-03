using BTSPlatform.Application.Abstractions.Persistence;
using BTSPlatform.Application.Common.CQRS;
using BTSPlatform.Application.Contracts;
using BTSPlatform.Domain.Entities;
using BTSPlatform.Domain.Enums;
using BTSPlatform.Domain.ValueObjects;

namespace BTSPlatform.Application.UseCases.Commands.OpenTrade;

public sealed class OpenTradeCommandHandler : ICommandHandler<OpenTradeCommand, TradeDto>
{
    private readonly ITradeRepository _tradeRepository;
    private readonly IPositionRepository _positionRepository;
    private readonly IUnitOfWork _unitOfWork;

    public OpenTradeCommandHandler(
        ITradeRepository tradeRepository,
        IPositionRepository positionRepository,
        IUnitOfWork unitOfWork)
    {
        _tradeRepository = tradeRepository;
        _positionRepository = positionRepository;
        _unitOfWork = unitOfWork;
    }

    public async Task<TradeDto> HandleAsync(OpenTradeCommand command, CancellationToken cancellationToken)
    {
        if (command.Amount <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(command.Amount), "Amount must be greater than zero.");
        }

        if (command.Price <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(command.Price), "Price must be greater than zero.");
        }

        var trade = Trade.Create(
            command.TradingSimulationId,
            MapTradeType(command.Type),
            new TradeAmount(command.Amount),
            new Price(command.Price),
            command.TimestampUtc);

        await _tradeRepository.AddAsync(trade, cancellationToken);

        // Opening a buy trade creates a long position entry.
        if (trade.Type == TradeType.Buy)
        {
            var position = Position.Open(command.TradingSimulationId, new Price(command.Price), new TradeAmount(command.Amount));
            await _positionRepository.AddAsync(position, cancellationToken);
        }

        await _unitOfWork.SaveChangesAsync(cancellationToken);

        return new TradeDto(
            trade.Id,
            trade.TradingSimulationId,
            command.Type,
            trade.Amount.Value,
            trade.Price.Value,
            trade.Timestamp,
            TradeStatusDto.Open);
    }

    private static TradeType MapTradeType(TradeTypeDto type) => type switch
    {
        TradeTypeDto.Buy => TradeType.Buy,
        TradeTypeDto.Sell => TradeType.Sell,
        _ => throw new ArgumentOutOfRangeException(nameof(type), type, null)
    };
}