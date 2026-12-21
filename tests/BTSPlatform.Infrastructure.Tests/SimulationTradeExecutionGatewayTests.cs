using BTSPlatform.Application.Abstractions.MarketData;
using BTSPlatform.Application.Abstractions.Persistence;
using BTSPlatform.Application.Abstractions.Trading;
using BTSPlatform.Application.Configuration;
using BTSPlatform.Domain.Entities;
using BTSPlatform.Domain.Enums;
using BTSPlatform.Domain.ValueObjects;
using BTSPlatform.Infrastructure.Configuration;
using BTSPlatform.Infrastructure.Integrations.Trading;
using BTSPlatform.Infrastructure.Persistence;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace BTSPlatform.Infrastructure.Tests;

/// <summary>
/// Runs the paper execution gateway against EF Core across separate DbContexts, the same way the
/// background runner does: load, execute, save, reload.
/// By default it uses SQLite in-memory. Set BTS_TEST_POSTGRES to a PostgreSQL connection string
/// (without Database) to run against PostgreSQL instead: each test gets a fresh database built
/// from the real migrations, which is how production is deployed.
/// </summary>
public sealed class SimulationTradeExecutionGatewayTests : IDisposable
{
    private static readonly FeeSchedule Fees = new(0.001m, 0m);
    private static readonly DateTime Now = new(2026, 12, 19, 12, 0, 0, DateTimeKind.Utc);

    private readonly DbContextOptions<BTSPlatformDbContext> _options;

    // SQLite only: the in-memory database lives as long as this connection stays open.
    private readonly SqliteConnection? _sqliteConnection;

    public SimulationTradeExecutionGatewayTests()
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

    private static SimulationTradeExecutionGateway Gateway(BTSPlatformDbContext context, decimal price, int cooldownMinutes = 0) =>
        new(
            new TradeRepository(context),
            new PositionRepository(context),
            new UnusedMarketDataProvider(),
            new FixedFees(),
            Options.Create(new RiskOptions { BuyCooldownMinutes = cooldownMinutes }),
            Options.Create(new SimulationModeOptions { FixedExecutionPrice = price, FixedTimestampUtc = Now }));

    private async Task<Guid> SeedSimulationWithTwoOpenPositionsAsync()
    {
        var simulation = TradingSimulation.Create(TradingPair.FromSymbol("BTCUSDT"), 10_000m, null);
        simulation.MarkRunning();
        simulation.Buy(new Price(100m), 1_001m, Fees, Now);
        simulation.Buy(new Price(200m), 2_002m, Fees, Now);

        await using var context = NewContext();
        context.TradingSimulations.Add(simulation);
        await context.SaveChangesAsync();
        return simulation.Id;
    }

    [Fact]
    public async Task Sell_signal_closes_all_open_positions_and_persists_cash()
    {
        var id = await SeedSimulationWithTwoOpenPositionsAsync();

        await using (var context = NewContext())
        {
            var simulation = await new TradingSimulationRepository(context).GetForTradingAsync(id, CancellationToken.None);
            Assert.NotNull(simulation);
            Assert.Equal(2, simulation.OpenPositions.Count);

            var signal = Signal.Create(id, SignalType.Sell, "test", Now);
            await Gateway(context, price: 150m).ExecuteAsync(simulation, signal, CancellationToken.None);
            await context.SaveChangesAsync();
        }

        await using (var context = NewContext())
        {
            var positions = await context.Positions.Where(x => x.TradingSimulationId == id).ToListAsync();
            Assert.Equal(2, positions.Count);
            Assert.All(positions, p => Assert.Equal(PositionStatus.Closed, p.Status));

            var simulation = await context.TradingSimulations.SingleAsync(x => x.Id == id);
            Assert.Equal(9_994m, simulation.CashBalance);
            Assert.Equal(6m, simulation.FeesPaid);

            var sells = await context.Trades.Where(x => x.TradingSimulationId == id && x.Type == TradeType.Sell).ToListAsync();
            var sell = Assert.Single(sells);
            Assert.Equal(19.99999998m, sell.Amount.Value);  // 2 × 9.99999999 (see TradingSimulationTests)
        }
    }

    [Fact]
    public async Task Buy_signal_persists_trade_position_and_cash_once()
    {
        var simulation = TradingSimulation.Create(TradingPair.FromSymbol("BTCUSDT"), 10_000m, null);
        simulation.MarkRunning();
        await using (var context = NewContext())
        {
            context.TradingSimulations.Add(simulation);
            await context.SaveChangesAsync();
        }

        await using (var context = NewContext())
        {
            var tracked = await new TradingSimulationRepository(context).GetForTradingAsync(simulation.Id, CancellationToken.None);
            var signal = Signal.Create(simulation.Id, SignalType.Buy, "test", Now);
            await Gateway(context, price: 100m).ExecuteAsync(tracked!, signal, CancellationToken.None);
            await context.SaveChangesAsync();
        }

        await using (var context = NewContext())
        {
            var position = await context.Positions.SingleAsync(x => x.TradingSimulationId == simulation.Id);
            var trade = await context.Trades.SingleAsync(x => x.TradingSimulationId == simulation.Id);
            var saved = await context.TradingSimulations.SingleAsync(x => x.Id == simulation.Id);

            // Default risk: 25 % of 10 000 equity, fee included. The quantity is rounded down to
            // 8 decimals, so slightly less than the budget may be spent, never more.
            Assert.InRange(saved.CashBalance, 7_500m, 7_500.01m);
            Assert.Equal(position.Amount.Value, trade.Amount.Value);
            Assert.Equal(trade.Fee, saved.FeesPaid);
            Assert.Equal(PositionStatus.Open, position.Status);
        }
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
        // Reviewer's scenario: the runner loads the simulation, the user closes positions meanwhile,
        // then the runner saves a buy based on stale cash. Before the fix 2 500 of equity vanished.
        var id = await SeedSimulationWithTwoOpenPositionsAsync();

        await using var runnerContext = NewContext();
        await using var userContext = NewContext();
        var runnerView = await new TradingSimulationRepository(runnerContext).GetForTradingAsync(id, CancellationToken.None);
        var userView = await new TradingSimulationRepository(userContext).GetForTradingAsync(id, CancellationToken.None);

        await Gateway(userContext, price: 150m).CloseOpenPositionsAsync(userView!, CancellationToken.None);
        await new EfUnitOfWork(userContext).SaveChangesAsync(CancellationToken.None);

        var buy = Signal.Create(id, SignalType.Buy, "stale runner", Now);
        await Gateway(runnerContext, price: 150m).ExecuteAsync(runnerView!, buy, CancellationToken.None);
        await Assert.ThrowsAsync<ConcurrencyConflictException>(
            () => new EfUnitOfWork(runnerContext).SaveChangesAsync(CancellationToken.None));

        await using var verify = NewContext();
        var saved = await verify.TradingSimulations.SingleAsync(x => x.Id == id);
        Assert.Equal(9_994m, saved.CashBalance);  // the user's close survived intact
        Assert.Equal(0, await verify.Positions.CountAsync(x => x.TradingSimulationId == id && x.Status == PositionStatus.Open));
    }

    [Fact]
    public async Task Buy_cooldown_allows_only_one_buy_per_candle()
    {
        var simulation = TradingSimulation.Create(TradingPair.FromSymbol("BTCUSDT"), 10_000m, null);
        simulation.MarkRunning();
        await using (var context = NewContext())
        {
            context.TradingSimulations.Add(simulation);
            await context.SaveChangesAsync();
        }

        for (var cycle = 0; cycle < 2; cycle++)
        {
            await using var context = NewContext();
            var tracked = await new TradingSimulationRepository(context).GetForTradingAsync(simulation.Id, CancellationToken.None);
            var signal = Signal.Create(simulation.Id, SignalType.Buy, "test", Now);
            await Gateway(context, price: 100m, cooldownMinutes: 60).ExecuteAsync(tracked!, signal, CancellationToken.None);
            await context.SaveChangesAsync();
        }

        await using var verify = NewContext();
        Assert.Equal(1, await verify.Positions.CountAsync(x => x.TradingSimulationId == simulation.Id));
    }

    [Fact]
    public async Task Portfolio_snapshot_loads_cash_and_every_position_together()
    {
        var id = await SeedSimulationWithTwoOpenPositionsAsync();
        await using (var context = NewContext())
        {
            var simulation = await new TradingSimulationRepository(context).GetForTradingAsync(id, CancellationToken.None);
            await Gateway(context, price: 150m).ExecuteAsync(simulation!, Signal.Create(id, SignalType.Sell, "test", Now), CancellationToken.None);
            await context.SaveChangesAsync();
        }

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

    private sealed class UnusedMarketDataProvider : IMarketDataProvider
    {
        public Task<decimal> GetLatestPriceAsync(string symbol, CancellationToken cancellationToken) =>
            throw new InvalidOperationException("The fixed execution price should be used.");

        public Task<IReadOnlyCollection<MarketData>> GetHistoricalOhlcAsync(
            Guid tradingSimulationId, string symbol, DateTime fromUtc, DateTime toUtc, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }
}
