using System.Net;
using System.Net.Http.Headers;
using Hostpanel.Sdk.Plugins.Enums;
using Innovayse.Hostpanel.Plugins.ResellerClub.Domain;
using Innovayse.Hostpanel.Plugins.ResellerClub.Infrastructure.Configuration;
using Innovayse.Hostpanel.Plugins.ResellerClub.Infrastructure.Enums;
using Innovayse.Hostpanel.Plugins.ResellerClub.Infrastructure.Exceptions;
using Innovayse.Hostpanel.Plugins.ResellerClub.Infrastructure.Json;
using Microsoft.Extensions.Logging;

namespace Innovayse.Hostpanel.Plugins.ResellerClub.Infrastructure;

/// <summary>
/// Sends one call to ResellerClub over the client the host's transport provides and decides what the answer means: the
/// reply, a refusal the plugin recognises, or a failure it cannot interpret. Every call is a form POST, so the
/// credentials never sit in an address. A call has a deadline that runs on the injected clock, the answer must come
/// from a ResellerClub address and is read within a byte limit. It logs the path and the HTTP status and nothing the
/// registrar said.
/// </summary>
internal sealed class ResellerClubSender
{
    /// <summary>The media type the plugin asks ResellerClub to answer in.</summary>
    private const string JsonMediaType = "application/json";

    /// <summary>
    /// The first HTTP status of a server error. ResellerClub reports a failed call as HTTP 500 with a sentence, so the
    /// body of such an answer is read and classified before the answer is called unknown.
    /// </summary>
    private const int ServerErrorFloor = 500;

    /// <summary>
    /// How long one call may take, from the request to the last byte of the answer: 60 seconds. The cost price list is
    /// the longest answer and is well within it.
    /// </summary>
    private static readonly TimeSpan CallTimeout = TimeSpan.FromSeconds(60);

    /// <summary>The client from the host's transport; the host owns its connection pool.</summary>
    private readonly HttpClient _http;

    /// <summary>Where the API answers and the credentials the calls are signed with.</summary>
    private readonly ResellerClubEndpoint _endpoint;

    /// <summary>Structured logger; it never receives a credential, a name or a registrar sentence.</summary>
    private readonly ILogger _logger;

    /// <summary>The clock the deadline of every call runs on.</summary>
    private readonly TimeProvider _time;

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
        _time = time;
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
        using var deadline = new CancellationTokenSource(CallTimeout, _time);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(ct, deadline.Token);
        try
        {
            return await ExchangeAsync(call, linked.Token);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            _logger.LogWarning("ResellerClub {Path} did not answer in time.", call.Path);
            throw ResellerClubApiException.NoAnswer(call.Path, ResellerClubApiFault.Timeout);
        }
        catch (HttpRequestException)
        {
            throw Unreachable(call);
        }
        catch (IOException)
        {
            throw Unreachable(call);
        }
    }

    /// <summary>
    /// Builds the failure for a connection that failed. The failure of the connection is not carried along, because its
    /// text can hold an address.
    /// </summary>
    /// <param name="call">The call that failed.</param>
    /// <returns>The exception to throw.</returns>
    private ResellerClubApiException Unreachable(ResellerClubCall call)
    {
        _logger.LogWarning("ResellerClub {Path} could not be reached.", call.Path);
        return ResellerClubApiException.NoAnswer(call.Path, ResellerClubApiFault.Transport);
    }

    /// <summary>Sends the request and turns the answer into a reply, a refusal or a fault.</summary>
    /// <param name="call">The call.</param>
    /// <param name="ct">Cancellation token that also carries the deadline.</param>
    /// <returns>The reply, or a refusal.</returns>
    /// <exception cref="ResellerClubApiException">The answer cannot be used.</exception>
    private async Task<ResellerClubResult<ResellerClubReply>> ExchangeAsync(ResellerClubCall call, CancellationToken ct)
    {
        using var message = new HttpRequestMessage(HttpMethod.Post, _endpoint.AddressOf(call.Path));
        message.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue(JsonMediaType));
        message.Content = new FormUrlEncodedContent(_endpoint.Sign(call.Fields));

        // Only the headers are awaited here, so the address and the length are judged before any body is read.
        using var response = await _http.SendAsync(message, HttpCompletionOption.ResponseHeadersRead, ct);
        var status = (int)response.StatusCode;
        if (response.RequestMessage?.RequestUri is not { } answeredFrom
            || !ResellerClubEndpoint.IsVendorAddress(answeredFrom))
        {
            throw new ResellerClubApiException(call.Path, status, ResellerClubApiFault.ForeignHost);
        }

        if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
        {
            _logger.LogWarning("ResellerClub {Path} was not allowed (HTTP {Status}).", call.Path, status);
            return ResellerClubResult<ResellerClubReply>.Refused(RegistrarRefusalReason.AccessDenied);
        }

        if (response.StatusCode == HttpStatusCode.TooManyRequests)
        {
            throw new ResellerClubApiException(call.Path, status, ResellerClubApiFault.RateLimited);
        }

        var body = await ResellerClubBodyReader.ReadAsync(call.Path, status, response.Content, ct);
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

    /// <summary>Turns a reported error into a refusal when the plugin knows its sentence.</summary>
    /// <param name="call">The call that failed.</param>
    /// <param name="reply">The reply that reports the error.</param>
    /// <param name="status">The HTTP status of the answer.</param>
    /// <returns>The refusal.</returns>
    /// <exception cref="ResellerClubApiException">The sentence is not one the plugin knows.</exception>
    private ResellerClubResult<ResellerClubReply> Refuse(ResellerClubCall call, ResellerClubReply reply, int status)
    {
        if (ResellerClubRefusals.Classify(reply.ErrorText) is not { } reason)
        {
            throw new ResellerClubApiException(call.Path, status, ResellerClubApiFault.UnrecognisedError);
        }

        _logger.LogInformation("ResellerClub {Path} was refused ({Reason}).", call.Path, reason);
        return ResellerClubResult<ResellerClubReply>.Refused(reason);
    }
}
