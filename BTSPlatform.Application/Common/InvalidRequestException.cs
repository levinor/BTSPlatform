namespace BTSPlatform.Application.Common;

/// <summary>
/// The caller sent invalid input (the API answers 400). Thrown only where a request is validated, so
/// that an ArgumentException from a bug deeper in the code still surfaces as a server error.
/// </summary>
public sealed class InvalidRequestException : Exception
{
    public InvalidRequestException(string message, Exception? innerException = null)
        : base(message, innerException)
    {
    }

    /// <summary>Runs request validation that relies on domain rules, reporting their failures as invalid input.</summary>
    public static T Validate<T>(Func<T> build)
    {
        try
        {
            return build();
        }
        catch (ArgumentException ex)
        {
            throw new InvalidRequestException(ex.Message, ex);
        }
    }
}
