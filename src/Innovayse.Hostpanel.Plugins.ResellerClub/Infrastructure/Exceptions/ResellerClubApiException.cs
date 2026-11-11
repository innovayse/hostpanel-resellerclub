namespace Innovayse.Hostpanel.Plugins.ResellerClub.Infrastructure.Exceptions;

/// <summary>
/// A call to ResellerClub ended in a way that leaves the outcome unknown: the API answered with a server error, with
/// something that is not its JSON, or with an error sentence the plugin does not recognise. The host treats the
/// operation as
/// unfinished and retries it, which is safe because every operation is idempotent. The message names the call path and
/// the
/// HTTP status and nothing else: no response body, no credential, no domain name and no contact detail.
/// </summary>
public sealed class ResellerClubApiException : Exception
{
    /// <summary>Initializes the exception.</summary>
    /// <param name="path">The path of the call, for example <c>domains/register.json</c>.</param>
    /// <param name="httpStatus">The HTTP status the API answered.</param>
    /// <param name="problem">What was wrong with the answer, in words that carry no registrar text.</param>
    public ResellerClubApiException(string path, int httpStatus, string problem)
        : base($"ResellerClub {path} failed with HTTP {httpStatus}: {problem}.")
    {
    }
}
