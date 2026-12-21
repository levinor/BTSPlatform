using BTSPlatform.Application.Abstractions.Persistence;
using BTSPlatform.Application.Contracts;
using BTSPlatform.Application.Services;

namespace BTSPlatform.API.Endpoints;

public static class SimulationEndpoints
{
    public static IEndpointRouteBuilder MapSimulationEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/simulations")
            .WithTags("Simulations")
            .AddEndpointFilter(async (context, next) =>
            {
                try
                {
                    return await next(context);
                }
                catch (ConcurrencyConflictException ex)
                {
                    // Another operation (usually the background runner) changed the simulation meanwhile.
                    return Results.Conflict(new { error = ex.Message });
                }
            });

        group.MapGet("/", async (ITradingSimulationService simulationService, CancellationToken cancellationToken) =>
        {
            var simulations = await simulationService.ListAsync(cancellationToken);
            return Results.Ok(simulations);
        });

        group.MapGet("/{id:guid}", async (Guid id, ITradingSimulationService simulationService, CancellationToken cancellationToken) =>
        {
            var simulation = await simulationService.GetAsync(id, cancellationToken);
            return simulation is null ? Results.NotFound() : Results.Ok(simulation);
        });

        group.MapPost("/", async (SimulationStartRequest request, ITradingSimulationService simulationService, CancellationToken cancellationToken) =>
        {
            if (string.IsNullOrWhiteSpace(request.Symbol))
            {
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    [nameof(request.Symbol)] = ["Symbol is required."]
                });
            }

            if (request.InitialCapital <= 0)
            {
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    [nameof(request.InitialCapital)] = ["InitialCapital must be greater than zero."]
                });
            }

            var simulation = await simulationService.StartAsync(request, cancellationToken);
            return Results.Created($"/api/v1/simulations/{simulation.Id}", simulation);
        });

        group.MapPost("/{id:guid}/stop", async (Guid id, ITradingSimulationService simulationService, CancellationToken cancellationToken) =>
        {
            var simulation = await simulationService.StopAsync(id, cancellationToken);
            return simulation is null ? Results.NotFound() : Results.Ok(simulation);
        });

        group.MapPost("/{id:guid}/pause", async (Guid id, ITradingSimulationService simulationService, CancellationToken cancellationToken) =>
        {
            var simulation = await simulationService.PauseAsync(id, cancellationToken);
            return simulation is null ? Results.NotFound() : Results.Ok(simulation);
        });

        group.MapPost("/{id:guid}/resume", async (Guid id, ITradingSimulationService simulationService, CancellationToken cancellationToken) =>
        {
            var simulation = await simulationService.ResumeAsync(id, cancellationToken);
            return simulation is null ? Results.NotFound() : Results.Ok(simulation);
        });

        group.MapPost("/{id:guid}/close-positions", async (Guid id, ITradingSimulationService simulationService, CancellationToken cancellationToken) =>
        {
            var simulation = await simulationService.ClosePositionsAsync(id, cancellationToken);
            return simulation is null ? Results.NotFound() : Results.Ok(simulation);
        });

        return app;
    }
}