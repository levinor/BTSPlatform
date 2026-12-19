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
        using var scope = _scopeFactory.CreateScope();
        var repository = scope.ServiceProvider.GetRequiredService<ITradingSimulationRepository>();
        var tradingEngine = scope.ServiceProvider.GetRequiredService<ITradingEngine>();
        var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();

        var runningSimulations = await repository.ListByStatusAsync(SimulationStatus.Running, cancellationToken);
        foreach (var simulation in runningSimulations)
        {
            try
            {
                await tradingEngine.ExecuteCycleAsync(simulation, cancellationToken);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Simulation {SimulationId} cycle failed. The runner will retry on the next interval.", simulation.Id);
            }
        }
    }
}