using BTSPlatform.Application.Abstractions.Persistence;
using BTSPlatform.Application.Abstractions.Trading;
using BTSPlatform.Domain.Enums;
using BTSPlatform.Infrastructure.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace BTSPlatform.Infrastructure.Services;

public sealed class SimulationRunnerService : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<SimulationRunnerService> _logger;
    private readonly SimulationModeOptions _options;

    public SimulationRunnerService(
        IServiceScopeFactory scopeFactory,
        ILogger<SimulationRunnerService> logger,
        IOptions<SimulationModeOptions> options)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
        _options = options.Value;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!_options.Enabled)
        {
            _logger.LogInformation("Simulation runner disabled.");
            return;
        }

        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(Math.Max(1, _options.CycleIntervalSeconds)));

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await ProcessRunningSimulationsAsync(stoppingToken);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Unexpected error while processing running simulations.");
            }

            await timer.WaitForNextTickAsync(stoppingToken);
        }
    }

    private async Task ProcessRunningSimulationsAsync(CancellationToken cancellationToken)
    {
        IReadOnlyCollection<Guid> runningSimulationIds;
        using (var listScope = _scopeFactory.CreateScope())
        {
            var repository = listScope.ServiceProvider.GetRequiredService<ITradingSimulationRepository>();
            runningSimulationIds = await repository.ListIdsByStatusAsync(SimulationStatus.Running, cancellationToken);
        }

        foreach (var simulationId in runningSimulationIds)
        {
            try
            {
                await ProcessSimulationAsync(simulationId, cancellationToken);
            }
            catch (ConcurrencyConflictException)
            {
                _logger.LogInformation(
                    "Simulation {SimulationId} was changed by another operation during the cycle; cycle discarded, it will run again on the next interval.",
                    simulationId);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Simulation {SimulationId} cycle failed. The runner will retry on the next interval.", simulationId);
            }
        }
    }

    /// <summary>
    /// One scope (and DbContext) per simulation, so a failed cycle never leaks
    /// half-applied changes into another simulation's save.
    /// </summary>
    private async Task ProcessSimulationAsync(Guid simulationId, CancellationToken cancellationToken)
    {
        using var scope = _scopeFactory.CreateScope();
        var repository = scope.ServiceProvider.GetRequiredService<ITradingSimulationRepository>();
        var tradingEngine = scope.ServiceProvider.GetRequiredService<ITradingEngine>();

        var simulation = await repository.GetForTradingAsync(simulationId, cancellationToken);
        if (simulation is null)
        {
            return;
        }

        await tradingEngine.ExecuteCycleAsync(simulation, cancellationToken);
    }
}