namespace BTSPlatform.Application.Contracts;

public sealed record SimulationStartRequest(
    string Symbol,
    decimal InitialCapital,
    string? PreferredExchange);