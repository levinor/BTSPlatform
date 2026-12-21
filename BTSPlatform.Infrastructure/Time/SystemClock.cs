using BTSPlatform.Application.Abstractions.Time;

namespace BTSPlatform.Infrastructure.Time;

public sealed class SystemClock : IClock
{
    public DateTime UtcNow => DateTime.UtcNow;
}
