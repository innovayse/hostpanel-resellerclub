using System.Net;
using System.Net.Http.Headers;
using Hostpanel.Sdk.Plugins.Enums;
using Innovayse.Hostpanel.Plugins.ResellerClub.Domain;
using Innovayse.Hostpanel.Plugins.ResellerClub.Infrastructure.Configuration;
using Innovayse.Hostpanel.Plugins.ResellerClub.Infrastructure.Exceptions;
using Innovayse.Hostpanel.Plugins.ResellerClub.Infrastructure.Json;
using Microsoft.Extensions.Logging;

namespace Innovayse.Hostpanel.Plugins.ResellerClub.Infrastructure;

/// <summary>
/// Sends one call to ResellerClub over the client the host's transport provides and decides what the answer means: the
/// reply, a refusal the plugin recognises, or a failure it cannot interpret. Every call is a form POST, so the
/// credentials
/// never sit in an address. It logs the path and the HTTP status and nothing the registrar said.
/// </summary>
internal sealed class ResellerClubSender
{
    /// <summary>The media type the plugin asks ResellerClub to answer in.</summary>
    private const string JsonMediaType = "application/json";

    /// <summary>
    /// The first HTTP status of a server error; an answer at or above it says nothing reliable about the work.
    /// </summary>
    private const int ServerErrorFloor = 500;

    /// <summary>The client from the host's transport; the host owns its connection pool.</summary>
    private readonly HttpClient _http;

    /// <summary>Where the API answers and the credentials the calls are signed with.</summary>
    private readonly ResellerClubEndpoint _endpoint;

    /// <summary>Structured logger; it never receives a credential, a name or a registrar sentence.</summary>
    private readonly ILogger _logger;

    /// <summary>Initializes the sender.</summary>
    /// <param name="http">The client created by the host's transport for this operation.</param>
    /// <param name="endpoint">Where the API answers and the credentials to sign with.</param>
    /// <param name="logger">Structured logger.</param>
    public ResellerClubSender(HttpClient http, ResellerClubEndpoint endpoint, ILogger logger)
    {
        _http = http;
        _endpoint = endpoint;
        _logger = logger;
    }

    /// <summary>Sends one call and reads its answer.</summary>
    /// <param name="call">The call.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>
    /// The reply, or a refusal: an access refusal when the API rejected the credentials, or the reason ResellerClub
    /// gave for a refusal the call can answer.
    /// </returns>
    /// <exception cref="ResellerClubApiException">
    /// The API answered a server error or throttled the call, answered something that is not JSON, or reported an error
    /// in words the plugin does not recognise.
    /// </exception>
    public async Task<ResellerClubResult<ResellerClubReply>> SendAsync(ResellerClubCall call, CancellationToken ct)
    {
        using var message = new HttpRequestMessage(HttpMethod.Post, _endpoint.AddressOf(call.Path));
        message.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue(JsonMediaType));
        message.Content = new FormUrlEncodedContent(_endpoint.Sign(call.Fields));

        using var response = await _http.SendAsync(message, ct);
        var status = (int)response.StatusCode;
        if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
        {
            _logger.LogWarning("ResellerClub {Path} was not allowed (HTTP {Status}).", call.Path, status);
            return ResellerClubResult<ResellerClubReply>.Refused(RegistrarRefusalReason.AccessDenied);
        }

        if (status >= ServerErrorFloor || response.StatusCode == HttpStatusCode.TooManyRequests)
        {
            throw new ResellerClubApiException(call.Path, status, "unexpected status");
        }

        var body = await response.Content.ReadAsStringAsync(ct);
        var reply = ResellerClubReplyReader.Read(call.Path, status, body);
        if (reply.IsError)
        {
            return Refuse(call, reply, status);
        }

        if (!response.IsSuccessStatusCode)
        {
            throw new ResellerClubApiException(call.Path, status, "unexpected status");
        }

        return ResellerClubResult<ResellerClubReply>.Ok(reply);
    }

    /// <summary>Turns a reported error into a refusal when the plugin recognises it.</summary>
    /// <param name="call">
    /// The call, whose own values are removed from the registrar's sentence before it is classified.
    /// </param>
    /// <param name="reply">The reply that reports the error.</param>
    /// <param name="status">The HTTP status of the answer.</param>
    /// <returns>The refusal.</returns>
    /// <exception cref="ResellerClubApiException">The sentence fits no reason the call can answer.</exception>
    private ResellerClubResult<ResellerClubReply> Refuse(ResellerClubCall call, ResellerClubReply reply, int status)
    {
        var reason = ResellerClubRefusals.Classify(
            reply.ErrorText,
            call.Fields.Select(field => field.Value),
            call.Refusable);
        if (reason is not { } known)
        {
            throw new ResellerClubApiException(
                call.Path,
                status,
                "the registrar reported an error this plugin does not recognise");
        }

        _logger.LogInformation("ResellerClub {Path} was refused ({Reason}).", call.Path, known);
        return ResellerClubResult<ResellerClubReply>.Refused(known);
    }
}
