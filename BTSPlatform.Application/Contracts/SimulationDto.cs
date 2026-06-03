namespace BTSPlatform.Application.Contracts;

public sealed record SimulationDto(
    Guid Id,
    string Symbol,
    decimal InitialCapital,
    string? PreferredExchange,
    SimulationStatusDto Status,
    DateTime CreatedUtc,
    DateTime? StartedUtc);