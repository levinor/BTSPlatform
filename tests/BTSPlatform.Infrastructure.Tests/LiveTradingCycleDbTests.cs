using BTSPlatform.Application.Abstractions.MarketData;
using BTSPlatform.Application.Abstractions.Persistence;
using BTSPlatform.Application.Abstractions.Time;
using BTSPlatform.Application.Abstractions.Trading;
using BTSPlatform.Application.Configuration;
using BTSPlatform.Application.Services;
using BTSPlatform.Application.Trading;
using BTSPlatform.Domain.Entities;
using BTSPlatform.Domain.Enums;
using BTSPlatform.Domain.Strategies;
using BTSPlatform.Domain.ValueObjects;
using BTSPlatform.Infrastructure.Persistence;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace BTSPlatform.Infrastructure.Tests;

/// <summary>
/// Runs the live trading cycle against EF Core across separate DbContexts, the same way the
/// background runner does: load, run the cycle, save, reload.
/// By default it uses SQLite in-memory. Set BTS_TEST_POSTGRES to a PostgreSQL connection string
/// (without Database) to run against PostgreSQL instead: each test gets a fresh database built
/// from the real migrations, which is how production is deployed.
/// </summary>
public sealed class LiveTradingCycleDbTests : IDisposable
{
    private static readonly FeeSchedule Fees = new(0.001m, 0m);
    private static readonly DateTime Now = new(2026, 12, 19, 12, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime CandleOpen = Now.AddHours(-4);

    private readonly DbContextOptions<BTSPlatformDbContext> _options;

    // SQLite only: the in-memory database lives as long as this connection stays open.
    private readonly SqliteConnection? _sqliteConnection;

    public LiveTradingCycleDbTests()
    {
        var postgres = Environment.GetEnvironmentVariable("BTS_TEST_POSTGRES");
        if (string.IsNullOrWhiteSpace(postgres))
        {
            _sqliteConnection = new SqliteConnection("DataSource=:memory:");
            _sqliteConnection.Open();
            _options = new DbContextOptionsBuilder<BTSPlatformDbContext>().UseSqlite(_sqliteConnection).Options;
            using var context = NewContext();
            context.Database.EnsureCreated();
        }
        else
        {
            var database = $"bts_test_{Guid.NewGuid():N}";
            _options = new DbContextOptionsBuilder<BTSPlatformDbContext>()
                .UseNpgsql($"{postgres};Database={database}", npgsql =>
                    npgsql.MigrationsHistoryTable("__EFMigrationsHistory", "bts"))
                .Options;
            using var context = NewContext();
            context.Database.Migrate();
        }
    }

    public void Dispose()
    {
        if (_sqliteConnection is not null)
        {
            _sqliteConnection.Dispose();
            return;
        }

        using var context = NewContext();
        context.Database.EnsureDeleted();
    }

    private BTSPlatformDbContext NewContext() => new(_options);

    private static RiskOptions Risk(decimal stopLoss = 0.9m, decimal takeProfit = 0.99m) => new()
    {
        StopLossPercent = stopLoss,
        TakeProfitPercent = takeProfit
    };

    /// <summary>One live cycle in its own DbContext, with a fixed price, candle and strategy answer.</summary>
    private async Task RunCycleAsync(
        Guid simulationId,
        decimal price,
        SignalType action,
        DateTime? candleOpen = null,
        RiskOptions? risk = null)
    {
        await using var context = NewContext();
        var cycle = new LiveTradingCycle(
            new TradingSimulationRepository(context),
            new TradeRepository(context),
            new PositionRepository(context),
            new SignalRepository(context),
            new MarketDataRepository(context),
            new EfUnitOfWork(context),
            new SingleCandleFeed(candleOpen ?? CandleOpen, price),
            new FixedClock(),
            new TradingCycleEngine(new SimulatedBroker(new FixedFees())),
            new ScriptedStrategy(action),
            Options.Create(risk ?? Risk()),
            Options.Create(new TradingDecisionOptions()));

        await cycle.RunAsync(simulationId, CancellationToken.None);
    }

    private async Task<Guid> SeedSimulationAsync(Action<TradingSimulation>? arrange = null)
    {
        var simulation = TradingSimulation.Create(TradingPair.FromSymbol("BTCUSDT"), 10_000m, null);
        simulation.MarkRunning();
        arrange?.Invoke(simulation);

        await using var context = NewContext();
        context.TradingSimulations.Add(simulation);
        await context.SaveChangesAsync();
        return simulation.Id;
    }

    private Task<Guid> SeedSimulationWithTwoOpenPositionsAsync() =>
        SeedSimulationAsync(simulation =>
        {
            simulation.Buy(new Price(100m), 1_001m, Fees, Now);
            simulation.Buy(new Price(200m), 2_002m, Fees, Now);
        });

    [Fact]
    public async Task Sell_decision_closes_all_open_positions_and_persists_cash()
    {
        var id = await SeedSimulationWithTwoOpenPositionsAsync();

        await RunCycleAsync(id, price: 150m, SignalType.Sell);

        await using var context = NewContext();
        var positions = await context.Positions.Where(x => x.TradingSimulationId == id).ToListAsync();
        Assert.Equal(2, positions.Count);
        Assert.All(positions, p => Assert.Equal(PositionStatus.Closed, p.Status));

        var simulation = await context.TradingSimulations.SingleAsync(x => x.Id == id);
        Assert.Equal(9_994m, simulation.CashBalance);
        Assert.Equal(6m, simulation.FeesPaid);
        Assert.Equal(CandleOpen, simulation.LastDecisionCandleUtc);

        var sell = await context.Trades.SingleAsync(x => x.TradingSimulationId == id && x.Type == TradeType.Sell);
        Assert.Equal(19.99999998m, sell.Amount.Value);  // 2 × 9.99999999 (see TradingSimulationTests)

        var signal = await context.Signals.SingleAsync(x => x.TradingSimulationId == id);
        Assert.Equal(SignalType.Sell, signal.Type);
    }

    [Fact]
    public async Task Buy_decision_persists_trade_position_and_cash_once()
    {
        var id = await SeedSimulationAsync();

        await RunCycleAsync(id, price: 100m, SignalType.Buy);

        await using var context = NewContext();
        var position = await context.Positions.SingleAsync(x => x.TradingSimulationId == id);
        var trade = await context.Trades.SingleAsync(x => x.TradingSimulationId == id);
        var saved = await context.TradingSimulations.SingleAsync(x => x.Id == id);

        // Default risk: 25 % of 10 000 equity, fee included. The quantity is rounded down to
        // 8 decimals, so slightly less than the budget may be spent, never more.
        Assert.InRange(saved.CashBalance, 7_500m, 7_500.01m);
        Assert.Equal(position.Amount.Value, trade.Amount.Value);
        Assert.Equal(trade.Fee, saved.FeesPaid);
        Assert.Equal(PositionStatus.Open, position.Status);
    }

    [Fact]
    public async Task Runner_ticks_within_the_same_candle_decide_only_once()
    {
        var id = await SeedSimulationAsync();

        for (var tick = 0; tick < 3; tick++)
        {
            await RunCycleAsync(id, price: 100m, SignalType.Buy);
        }

        await RunCycleAsync(id, price: 100m, SignalType.Buy, candleOpen: CandleOpen.AddHours(4));

        await using var verify = NewContext();
        Assert.Equal(2, await verify.Positions.CountAsync(x => x.TradingSimulationId == id));
        Assert.Equal(2, await verify.Signals.CountAsync(x => x.TradingSimulationId == id));
        Assert.Equal(1, await verify.MarketData.CountAsync(x => x.TradingSimulationId == id && x.Timestamp == CandleOpen));
    }

    [Fact]
    public async Task Live_stop_loss_sells_between_decisions_and_is_persisted()
    {
        var id = await SeedSimulationAsync(simulation => simulation.Buy(new Price(100m), 1_001m, Fees, Now));
        await RunCycleAsync(id, price: 100m, SignalType.Hold);   // decision for this candle: hold

        // Same candle, the price drops through the 5 % stop: sold without waiting for a new candle.
        await RunCycleAsync(id, price: 94m, SignalType.Hold, risk: Risk(stopLoss: 0.05m, takeProfit: 0.10m));

        await using var verify = NewContext();
        Assert.Equal(0, await verify.Positions.CountAsync(x => x.TradingSimulationId == id && x.Status == PositionStatus.Open));
        var stop = await verify.Signals.SingleAsync(x => x.TradingSimulationId == id && x.Type == SignalType.Sell);
        Assert.Contains("Stop-loss", stop.Reason);
    }

    [Fact]
    public async Task Timeframe_and_last_decision_round_trip_through_the_database()
    {
        var id = await SeedSimulationAsync();
        await RunCycleAsync(id, price: 100m, SignalType.Hold);

        await using var context = NewContext();
        var saved = await new TradingSimulationRepository(context).GetForTradingAsync(id, CancellationToken.None);

        Assert.Equal(Timeframe.FourHours, saved!.Timeframe);
        Assert.Equal(CandleOpen, saved.LastDecisionCandleUtc);
        Assert.Equal(DateTimeKind.Utc, saved.LastDecisionCandleUtc!.Value.Kind);
    }

    [Fact]
    public async Task Loading_for_trading_ignores_closed_positions()
    {
        var id = await SeedSimulationWithTwoOpenPositionsAsync();
        await using (var context = NewContext())
        {
            var simulation = await new TradingSimulationRepository(context).GetForTradingAsync(id, CancellationToken.None);
            simulation!.CloseAllPositions(new Price(150m), Fees, Now);
            await context.SaveChangesAsync();
        }

        await using (var context = NewContext())
        {
            var simulation = await new TradingSimulationRepository(context).GetForTradingAsync(id, CancellationToken.None);

            Assert.Empty(simulation!.Positions);
            Assert.Equal(0m, simulation.OpenQuantity);
        }
    }

    [Fact]
    public async Task Concurrent_changes_to_the_same_simulation_are_rejected_not_lost()
    {
        // The runner loads the simulation, the user closes positions meanwhile, then the runner
        // saves a buy based on stale cash: it must be rejected, not silently overwrite the close.
        var id = await SeedSimulationWithTwoOpenPositionsAsync();

        await using var runnerContext = NewContext();
        await using var userContext = NewContext();
        var runnerView = await new TradingSimulationRepository(runnerContext).GetForTradingAsync(id, CancellationToken.None);
        var userView = await new TradingSimulationRepository(userContext).GetForTradingAsync(id, CancellationToken.None);

        var broker = new SimulatedBroker(new FixedFees());
        var close = await broker.SellAllAsync(userView!, new Price(150m), Now, CancellationToken.None);
        await new TradeRepository(userContext).AddAsync(close!, CancellationToken.None);
        await new EfUnitOfWork(userContext).SaveChangesAsync(CancellationToken.None);

        var outcome = await new TradingCycleEngine(broker).RunAsync(
            runnerView!,
            new CycleContext(
                new ScriptedStrategy(SignalType.Buy),
                Risk().ToRiskLimits(),
                [new Candle(CandleOpen, 150m, 150m, 150m, 150m, 1m)],
                MarketMove.AtPrice(150m),
                Now),
            CancellationToken.None);
        foreach (var trade in outcome.Trades)
        {
            await new TradeRepository(runnerContext).AddAsync(trade, CancellationToken.None);
        }

        await Assert.ThrowsAsync<ConcurrencyConflictException>(
            () => new EfUnitOfWork(runnerContext).SaveChangesAsync(CancellationToken.None));

        await using var verify = NewContext();
        var saved = await verify.TradingSimulations.SingleAsync(x => x.Id == id);
        Assert.Equal(9_994m, saved.CashBalance);  // the user's close survived intact
        Assert.Equal(0, await verify.Positions.CountAsync(x => x.TradingSimulationId == id && x.Status == PositionStatus.Open));
    }

    [Fact]
    public async Task Portfolio_snapshot_loads_cash_and_every_position_together()
    {
        var id = await SeedSimulationWithTwoOpenPositionsAsync();
        await RunCycleAsync(id, price: 150m, SignalType.Sell);

        await using var read = NewContext();
        var snapshot = await new TradingSimulationRepository(read).GetWithPositionsAsync(id, CancellationToken.None);

        Assert.NotNull(snapshot);
        Assert.Equal(2, snapshot.Positions.Count(x => x.Status == PositionStatus.Closed));
        Assert.Equal(10_000m + snapshot.Positions.Sum(x => x.ProfitLoss), snapshot.CashBalance);
        Assert.Empty(read.ChangeTracker.Entries());
    }

    [Fact]
    public async Task Runner_sees_every_running_simulation_not_only_the_first_250()
    {
        await using (var context = NewContext())
        {
            for (var i = 0; i < 260; i++)
            {
                var simulation = TradingSimulation.Create(TradingPair.FromSymbol("BTCUSDT"), 1_000m, null);
                simulation.MarkRunning();
                context.TradingSimulations.Add(simulation);
            }

            await context.SaveChangesAsync();
        }

        await using var read = NewContext();
        var ids = await new TradingSimulationRepository(read).ListIdsByStatusAsync(SimulationStatus.Running, CancellationToken.None);

        Assert.Equal(260, ids.Count);
    }

    private sealed class FixedFees : IFeeScheduleProvider
    {
        public Task<FeeSchedule> GetForAsync(TradingSimulation simulation, CancellationToken cancellationToken) =>
            Task.FromResult(Fees);
    }

    private sealed class FixedClock : IClock
    {
        public DateTime UtcNow => Now;
    }

    /// <summary>One closed candle (the one deciding) and a live price.</summary>
    private sealed class SingleCandleFeed(DateTime candleOpen, decimal price) : ICandleFeed
    {
        public Task<IReadOnlyList<Candle>> GetRecentClosedCandlesAsync(
            TradingPair pair, Timeframe timeframe, int count, DateTime nowUtc, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<Candle>>([new Candle(candleOpen, price, price, price, price, 1m)]);

        public Task<IReadOnlyList<Candle>> GetClosedCandlesAsync(
            TradingPair pair, Timeframe timeframe, DateTime fromUtc, DateTime toUtc, DateTime nowUtc, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<decimal> GetLatestPriceAsync(TradingPair pair, CancellationToken cancellationToken) =>
            Task.FromResult(price);
    }

    /// <summary>Always answers the same action.</summary>
    private sealed class ScriptedStrategy(SignalType action) : IStrategy
    {
        public int MinimumCandles => 1;

        public StrategyDecision Decide(IReadOnlyList<Candle> closedCandles) => new(action, $"scripted {action}");
    }
}
