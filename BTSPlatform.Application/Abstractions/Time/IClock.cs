namespace BTSPlatform.Application.Abstractions.Time;

/// <summary>Single source of "now" for trading, so live runs and tests can share the same code.</summary>
public interface IClock
{
    DateTime UtcNow { get; }
}
