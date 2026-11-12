using System.Net;
using Innovayse.Hostpanel.Plugins.ResellerClub.Infrastructure.Enums;

namespace Innovayse.Hostpanel.Plugins.ResellerClub.Infrastructure.Exceptions;

/// <summary>
/// A call to ResellerClub ended in a way that leaves the outcome unknown: the API did not answer in time or at all,
/// answered with a server error, with something that is not its JSON, or with an error sentence the plugin does not
/// recognise, or an answer does not hold what a change depends on. The host treats the operation as unfinished and
/// retries it, which is safe because every operation is idempotent. The message names the call path, the HTTP status
/// when there was one and the kind of fault and nothing else: no response body, no credential, no domain name and no
/// contact detail. It never carries an inner exception, because the text of a connection failure can hold an address.
/// </summary>
public sealed class ResellerClubApiException : Exception
{
    /// <summary>The HTTP status of a fault that happened before any answer arrived, such as a timeout.</summary>
    public const int NoHttpStatus = 0;

    /// <summary>Initializes the exception.</summary>
    /// <param name="path">The path of the call, for example <c>domains/register.json</c>.</param>
    /// <param name="httpStatus">The HTTP status the API answered, or <see cref="NoHttpStatus"/>.</param>
    /// <param name="fault">What was wrong with the answer.</param>
    public ResellerClubApiException(string path, int httpStatus, ResellerClubApiFault fault)
        : base(Describe(path, httpStatus, fault))
    {
        Path = path;
        HttpStatus = httpStatus;
        Fault = fault;
    }

    /// <summary>Gets the path of the call, for example <c>domains/register.json</c>.</summary>
    public string Path { get; }

    /// <summary>Gets the HTTP status the API answered, or <see cref="NoHttpStatus"/> when no answer arrived.</summary>
    public int HttpStatus { get; }

    /// <summary>Gets what was wrong with the answer.</summary>
    public ResellerClubApiFault Fault { get; }

    /// <summary>
    /// Builds the failure for an answer that cannot be used although the call itself succeeded with HTTP 200.
    /// </summary>
    /// <param name="path">The path of the call.</param>
    /// <param name="fault">What was wrong with the answer.</param>
    /// <returns>The exception to throw.</returns>
    public static ResellerClubApiException Unusable(string path, ResellerClubApiFault fault)
    {
        return new ResellerClubApiException(path, (int)HttpStatusCode.OK, fault);
    }

    /// <summary>Builds the failure for a call that ended before any answer arrived.</summary>
    /// <param name="path">The path of the call.</param>
    /// <param name="fault">What went wrong, such as a timeout or a broken connection.</param>
    /// <returns>The exception to throw.</returns>
    public static ResellerClubApiException NoAnswer(string path, ResellerClubApiFault fault)
    {
        return new ResellerClubApiException(path, NoHttpStatus, fault);
    }

    /// <summary>Writes the message: the path, the status when there was one, and the fault.</summary>
    /// <param name="path">The path of the call.</param>
    /// <param name="httpStatus">The HTTP status the API answered, or <see cref="NoHttpStatus"/>.</param>
    /// <param name="fault">What was wrong with the answer.</param>
    /// <returns>The message.</returns>
    private static string Describe(string path, int httpStatus, ResellerClubApiFault fault)
    {
        return httpStatus == NoHttpStatus
            ? $"ResellerClub {path} failed without an answer: {fault}."
            : $"ResellerClub {path} failed with HTTP {httpStatus}: {fault}.";
    }
}
