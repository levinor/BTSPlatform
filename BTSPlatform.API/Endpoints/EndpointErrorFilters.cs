using BTSPlatform.Application.Abstractions.Persistence;
using BTSPlatform.Application.Common;

namespace BTSPlatform.API.Endpoints;

public static class EndpointErrorFilters
{
    /// <summary>
    /// Maps expected errors to HTTP responses instead of 500:
    /// invalid input (<see cref="InvalidRequestException"/>) → 400,
    /// concurrent change of the same simulation → 409.
    /// Any other exception, an ArgumentException from a bug included, stays a server error.
    /// </summary>
    public static RouteGroupBuilder WithErrorMapping(this RouteGroupBuilder group) =>
        group.AddEndpointFilter(async (context, next) =>
        {
            try
            {
                return await next(context);
            }
            catch (InvalidRequestException ex)
            {
                return Results.Problem(ex.Message, statusCode: StatusCodes.Status400BadRequest, title: "Invalid request");
            }
            catch (ConcurrencyConflictException ex)
            {
                // Another operation (usually the background runner) changed the simulation meanwhile.
                return Results.Conflict(new { error = ex.Message });
            }
        });
}
