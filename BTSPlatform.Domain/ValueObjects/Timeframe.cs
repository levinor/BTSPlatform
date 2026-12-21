namespace BTSPlatform.Domain.ValueObjects;

/// <summary>
/// Candle duration the strategy decides on (one decision per closed candle). Codes follow the
/// exchange convention: 1m, 5m, 15m, 1h, 4h, 1d.
/// </summary>
public sealed record Timeframe
{
    private static readonly IReadOnlyDictionary<string, TimeSpan> Supported =
        new Dictionary<string, TimeSpan>(StringComparer.Ordinal)
        {
            ["1m"] = TimeSpan.FromMinutes(1),
            ["5m"] = TimeSpan.FromMinutes(5),
            ["15m"] = TimeSpan.FromMinutes(15),
            ["1h"] = TimeSpan.FromHours(1),
            ["4h"] = TimeSpan.FromHours(4),
            ["1d"] = TimeSpan.FromDays(1),
        };

    public static readonly Timeframe FourHours = Parse("4h");

    private Timeframe(string code, TimeSpan duration)
    {
        Code = code;
        Duration = duration;
    }

    public string Code { get; }
    public TimeSpan Duration { get; }

    public static Timeframe Parse(string? code)
    {
        var normalized = code?.Trim() ?? string.Empty;
        return Supported.TryGetValue(normalized, out var duration)
            ? new Timeframe(normalized, duration)
            : throw new ArgumentException(
                $"Unsupported timeframe '{code}'. Use one of: {string.Join(", ", Supported.Keys)}.", nameof(code));
    }

    /// <summary>Moment the candle that opened at <paramref name="openTimeUtc"/> closes.</summary>
    public DateTime CloseTimeOf(DateTime openTimeUtc) => openTimeUtc + Duration;

    public override string ToString() => Code;
}
