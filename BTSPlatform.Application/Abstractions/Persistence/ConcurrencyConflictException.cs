namespace BTSPlatform.Application.Abstractions.Persistence;

/// <summary>
/// Raised by <see cref="IUnitOfWork.SaveChangesAsync"/> when another operation changed the same
/// simulation after it was loaded (e.g. the background runner and a manual close at the same time).
/// Nothing was saved; the caller should reload and retry, or report a conflict.
/// </summary>
public sealed class ConcurrencyConflictException : Exception
{
    public ConcurrencyConflictException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
