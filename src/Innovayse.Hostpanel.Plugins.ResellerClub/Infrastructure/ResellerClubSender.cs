using System.Net;
using System.Net.Http.Headers;
using System.Text;
using Hostpanel.Sdk.Plugins.Enums;
using Hostpanel.Sdk.Plugins.Http;
using Innovayse.Hostpanel.Plugins.ResellerClub.Domain;
using Innovayse.Hostpanel.Plugins.ResellerClub.Domain.Enums;
using Innovayse.Hostpanel.Plugins.ResellerClub.Infrastructure.Configuration;
using Innovayse.Hostpanel.Plugins.ResellerClub.Infrastructure.Json;
using Microsoft.Extensions.Logging;

namespace Innovayse.Hostpanel.Plugins.ResellerClub.Infrastructure;

/// <summary>
/// Sends one call to ResellerClub over the client the host's transport provides and decides what the answer means: the
/// reply, a refusal the plugin recognises, or a failure it cannot interpret. A write is a form POST, so its
/// credentials never sit in an address. A read is a GET, as the documented API requires, so its address holds the
/// credentials: that address is passed to the HTTP stack and nowhere else, and no log line, exception or result
/// repeats it. A call has a deadline that runs on the injected clock, the answer must come
/// from the ResellerClub address the call was built for and is read within a byte limit, all through
/// <see cref="PluginHttp"/>. It logs the path and the HTTP status and nothing the
/// registrar said.
/// </summary>
internal sealed class ResellerClubSender
{
    /// <summary>
    /// The most bytes of one answer the plugin reads: 16 MiB. The longest answer the plugin asks for is the cost price
    /// list of every product, which is a few megabytes at most, so the limit leaves ample room and still stops a
    /// runaway body.
    /// </summary>
    public const int MaxBodyBytes = 16 * 1024 * 1024;

    /// <summary>The media type the plugin asks ResellerClub to answer in.</summary>
    private const string JsonMediaType = "application/json";

    /// <summary>
    /// The first HTTP status of a server error. ResellerClub reports a failed call as HTTP 500 with a sentence, so the
    /// body of such an answer is read and classified before the answer is called unknown.
    /// </summary>
    private const int ServerErrorFloor = 500;

    /// <summary>
    /// How long the headers of an answer may take, and then its body: 60 seconds each. The cost price list is the
    /// longest answer and is well within it.
    /// </summary>
    private static readonly TimeSpan CallTimeout = TimeSpan.FromSeconds(60);

    /// <summary>The client from the host's transport; the host owns its connection pool.</summary>
    private readonly HttpClient _http;

    /// <summary>Where the API answers and the credentials the calls are signed with.</summary>
    private readonly ResellerClubEndpoint _endpoint;

    /// <summary>Structured logger; it never receives a credential, a name or a registrar sentence.</summary>
    private readonly ILogger _logger;

    /// <summary>Sends the request and reads the answer within a deadline and a size limit.</summary>
    private readonly PluginHttp _plugin;

    /// <summary>Initializes the sender.</summary>
    /// <param name="http">The client created by the host's transport for this operation.</param>
    /// <param name="endpoint">Where the API answers and the credentials to sign with.</param>
    /// <param name="logger">Structured logger.</param>
    /// <param name="time">The clock the deadline of every call runs on.</param>
    public ResellerClubSender(HttpClient http, ResellerClubEndpoint endpoint, ILogger logger, TimeProvider time)
    {
        _http = http;
        _endpoint = endpoint;
        _logger = logger;
        _plugin = new PluginHttp(time);
    }

    /// <summary>Sends one call and reads its answer.</summary>
    /// <param name="call">The call.</param>
    /// <param name="ct">Cancellation token of the caller; its cancellation stays a cancellation.</param>
    /// <returns>
    /// The reply, or a refusal: an access refusal when the API rejected the credentials, or the reason of a sentence
    /// the plugin knows.
    /// </returns>
    /// <exception cref="ResellerClubApiException">
    /// The call timed out or the connection failed, the answer came from another address, was throttled, was too long,
    /// was a server error or something that is not JSON, or reported an error in a sentence the plugin does not know.
    /// </exception>
    public async Task<ResellerClubResult<ResellerClubReply>> SendAsync(ResellerClubCall call, CancellationToken ct)
    {
        var status = ResellerClubApiException.NoHttpStatus;
        try
        {
            using var message = Build(call);

            // Only the headers are awaited here, so the address and the length are judged before any body is read.
            using var response = await _plugin.SendAsync(_http, message, CallTimeout, ct);
            status = (int)response.StatusCode;
            PluginHttp.EnsureFinalHost(response, _endpoint.BaseAddress);

            if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
            {
                _logger.LogWarning("ResellerClub {Path} was not allowed (HTTP {Status}).", call.Path, status);
                return ResellerClubResult<ResellerClubReply>.Refused(RegistrarRefusalReason.AccessDenied);
            }

            if (response.StatusCode == HttpStatusCode.TooManyRequests)
            {
                throw new ResellerClubApiException(call.Path, status, ResellerClubApiFault.RateLimited);
            }

            var bytes = await _plugin.ReadBoundedAsync(response, MaxBodyBytes, CallTimeout, ct);
            return Interpret(call, Encoding.UTF8.GetString(bytes), response);
        }
        catch (PluginHttpException failure)
        {
            throw Failed(failure, call, status);
        }
    }

    /// <summary>
    /// Builds the request of a call: a read is a GET with the signed fields in the query string, a write a POST with
    /// them in the form body.
    /// </summary>
    /// <param name="call">The call.</param>
    /// <returns>The request. Its address holds the credentials when the call is a read.</returns>
    private HttpRequestMessage Build(ResellerClubCall call)
    {
        HttpRequestMessage message;
        if (call.IsRead)
        {
            message = new HttpRequestMessage(HttpMethod.Get, _endpoint.ReadAddressOf(call.Path, call.Fields));
        }
        else
        {
            message = new HttpRequestMessage(HttpMethod.Post, _endpoint.AddressOf(call.Path))
            {
                Content = new FormUrlEncodedContent(_endpoint.Sign(call.Fields)),
            };
        }

        message.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue(JsonMediaType));
        return message;
    }

    /// <summary>
    /// Maps the failure of the HTTP helper to the plugin's own fault. The failure of the connection is not carried
    /// along, because its text can hold an address.
    /// </summary>
    /// <param name="failure">The failure of the helper.</param>
    /// <param name="call">The call that failed.</param>
    /// <param name="status">
    /// The HTTP status of the answer, or <see cref="ResellerClubApiException.NoHttpStatus"/>.
    /// </param>
    /// <returns>The exception to throw.</returns>
    private ResellerClubApiException Failed(PluginHttpException failure, ResellerClubCall call, int status)
    {
        switch (failure.Fault)
        {
            case PluginHttpFault.UnexpectedHost:
                return new ResellerClubApiException(call.Path, status, ResellerClubApiFault.ForeignHost);
            case PluginHttpFault.TooLarge:
                return new ResellerClubApiException(call.Path, status, ResellerClubApiFault.TooLarge);
            case PluginHttpFault.TimedOut:
                _logger.LogWarning("ResellerClub {Path} did not answer in time.", call.Path);
                return ResellerClubApiException.NoAnswer(call.Path, ResellerClubApiFault.Timeout);
            default:
                _logger.LogWarning("ResellerClub {Path} could not be reached.", call.Path);
                return ResellerClubApiException.NoAnswer(call.Path, ResellerClubApiFault.Transport);
        }
    }

    /// <summary>Turns the body of an answer into a reply, a refusal or a fault.</summary>
    /// <param name="call">The call.</param>
    /// <param name="body">The body of the answer.</param>
    /// <param name="response">The answer, of which only the status is used.</param>
    /// <returns>The reply, or a refusal.</returns>
    /// <exception cref="ResellerClubApiException">The answer cannot be used.</exception>
    private ResellerClubResult<ResellerClubReply> Interpret(
        ResellerClubCall call,
        string body,
        HttpResponseMessage response)
    {
        var status = (int)response.StatusCode;
        if (status >= ServerErrorFloor)
        {
            return RefuseServerError(call, body, status);
        }

        var reply = ResellerClubReplyReader.Read(call.Path, status, body);
        if (reply.IsError)
        {
            return Refuse(call, reply, status);
        }

        if (!response.IsSuccessStatusCode)
        {
            throw new ResellerClubApiException(call.Path, status, ResellerClubApiFault.UnexpectedStatus);
        }

        return ResellerClubResult<ResellerClubReply>.Ok(reply);
    }

    /// <summary>
    /// Reads a server error. ResellerClub reports a failed call as HTTP 500 with a sentence, so the sentence is
    /// classified like any other; a body that is not a sentence the plugin knows is an outage.
    /// </summary>
    /// <param name="call">The call that failed.</param>
    /// <param name="body">The body of the answer.</param>
    /// <param name="status">The HTTP status of the answer.</param>
    /// <returns>The refusal.</returns>
    /// <exception cref="ResellerClubApiException">
    /// The body is not an error reply, or its sentence is not one the plugin knows.
    /// </exception>
    private ResellerClubResult<ResellerClubReply> RefuseServerError(ResellerClubCall call, string body, int status)
    {
        if (ResellerClubReplyReader.TryRead(body) is { IsError: true } reply)
        {
            return Refuse(call, reply, status);
        }

        throw new ResellerClubApiException(call.Path, status, ResellerClubApiFault.ServerError);
    }

    /// <summary>
    /// Turns a reported error into a refusal. A reply whose <c>status</c> is <c>ERROR</c> is ResellerClub's documented
    /// way of saying the call was rejected and nothing was done, so it is always a refusal: a whole sentence the plugin
    /// knows names its reason, and any other sentence is <see cref="RegistrarRefusalReason.Other"/>. Reading a word out of
    /// an unknown sentence is never done, because the sentence can echo what the caller sent.
    /// </summary>
    /// <param name="call">The call that failed.</param>
    /// <param name="reply">The reply that reports the error.</param>
    /// <param name="status">The HTTP status of the answer.</param>
    /// <returns>The refusal.</returns>
    private ResellerClubResult<ResellerClubReply> Refuse(ResellerClubCall call, ResellerClubReply reply, int status)
    {
        if (ResellerClubRefusals.Classify(reply.ErrorText) is { } reason)
        {
            _logger.LogInformation("ResellerClub {Path} was refused ({Reason}).", call.Path, reason);
            return ResellerClubResult<ResellerClubReply>.Refused(reason);
        }

        _logger.LogWarning(
            "ResellerClub {Path} was refused with HTTP {Status} for a reason the plugin does not know ({Reason}).",
            call.Path,
            status,
            RegistrarRefusalReason.Other);
        return ResellerClubResult<ResellerClubReply>.Refused(RegistrarRefusalReason.Other);
    }
}
