using System.Net;
using Hostpanel.Sdk.Plugins.Enums;
using Innovayse.Hostpanel.Plugins.ResellerClub.Domain;
using Innovayse.Hostpanel.Plugins.ResellerClub.Domain.Enums;
using Innovayse.Hostpanel.Plugins.ResellerClub.Infrastructure;
using Innovayse.Hostpanel.Plugins.ResellerClub.Infrastructure.Configuration;
using Innovayse.Hostpanel.Plugins.ResellerClub.Tests.Support;

namespace Innovayse.Hostpanel.Plugins.ResellerClub.Tests.Infrastructure;

/// <summary>
/// The sender: how one call goes out, and which answers are a reply, a refusal the plugin knows or a fault that leaves
/// the outcome unknown.
/// </summary>
public sealed class ResellerClubSenderTests
{
    /// <summary>The one sentence the plugin knows as a refusal.</summary>
    private const string KnownSentence = "Access Denied. You are not allowed to perform this action";

    /// <summary>The call every test sends.</summary>
    private static readonly ResellerClubCall Call = ResellerClubCall.To(
        "domains/search.json",
        ResellerClubCall.Field("domain-name", "example"));

    /// <summary>Builds a sender over a handler.</summary>
    /// <param name="handler">The handler that stands for the registrar.</param>
    /// <returns>The sender.</returns>
    private static ResellerClubSender SenderOver(HttpMessageHandler handler)
    {
        var endpoint = ResellerClubEndpoint.TryCreate(RegistrarHarness.Connection())
            ?? throw new InvalidOperationException("The sample connection is usable.");
        return new ResellerClubSender(
            new HttpClient(handler),
            endpoint,
            new RecordingLogger<ResellerClubSender>(),
            TimeProvider.System);
    }

    /// <summary>Builds a sender whose every answer is the same.</summary>
    /// <param name="status">The HTTP status.</param>
    /// <param name="body">The body.</param>
    /// <returns>The sender.</returns>
    private static ResellerClubSender SenderAnswering(HttpStatusCode status, string body)
    {
        return SenderOver(new StubHttpHandler(_ => FakeResellerClub.Reply(status, body)));
    }

    /// <summary>A write is a form post with the credentials in the body and none in the address.</summary>
    [Fact]
    public async Task SendAsync_Write_IsAFormPostWithTheCredentialsInTheBody()
    {
        HttpRequestMessage? sent = null;
        string? body = null;
        var handler = new StubHttpHandler(
            async (request, _) =>
            {
                sent = request;
                body = await request.Content!.ReadAsStringAsync();
                return FakeResellerClub.Reply(HttpStatusCode.OK, """{"recsindb":"1"}""");
            });

        var result = await SenderOver(handler).SendAsync(Call, CancellationToken.None);

        Assert.Equal(ResellerClubOutcome.Ok, result.Outcome);
        Assert.Equal("1", result.Value.Root.Text("recsindb"));
        Assert.Equal(HttpMethod.Post, sent!.Method);
        Assert.EndsWith("domains/search.json", sent.RequestUri!.AbsolutePath, StringComparison.Ordinal);
        Assert.Contains("auth-userid=" + FakeResellerClub.UserId, body, StringComparison.Ordinal);
        Assert.Contains("api-key=", body, StringComparison.Ordinal);
        Assert.Contains("domain-name=example", body, StringComparison.Ordinal);
        Assert.DoesNotContain(FakeResellerClub.ApiKey, sent.RequestUri.ToString(), StringComparison.Ordinal);
    }

    /// <summary>
    /// A read is a GET with the credentials and the fields in the query string and no body, as the documented HTTP API
    /// takes it (https://manage.resellerclub.com/kb/answer/753; the details calls list "HTTP Method GET").
    /// </summary>
    [Fact]
    public async Task SendAsync_Read_IsAGetWithTheFieldsInTheQueryString()
    {
        HttpRequestMessage? sent = null;
        var handler = new StubHttpHandler(
            request =>
            {
                sent = request;
                return FakeResellerClub.Reply(HttpStatusCode.OK, """{"recsindb":"1"}""");
            });
        var read = ResellerClubCall.Read("domains/search.json", ResellerClubCall.Field("domain-name", "a b&c.example"));

        var result = await SenderOver(handler).SendAsync(read, CancellationToken.None);

        Assert.Equal(ResellerClubOutcome.Ok, result.Outcome);
        Assert.Equal(HttpMethod.Get, sent!.Method);
        Assert.Null(sent.Content);
        var query = System.Web.HttpUtility.ParseQueryString(sent.RequestUri!.Query);
        Assert.Equal(FakeResellerClub.UserId, query["auth-userid"]);
        Assert.Equal(FakeResellerClub.ApiKey, query["api-key"]);
        Assert.Equal("a b&c.example", query["domain-name"]);
    }

    /// <summary>
    /// Whatever a read ends in, the address that holds the credentials reaches no log line, no exception message and no
    /// refusal: not a refusal, not a rejected key, not a throttle, not a server error, not a lost connection that
    /// quotes the address, and not an answer that is not JSON.
    /// </summary>
    /// <param name="scenario">Which ending to provoke.</param>
    /// <returns>A task that completes when the check passed.</returns>
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    public async Task SendAsync_Read_NeverPutsTheAddressInALogOrAnException(int scenario)
    {
        var handler = new StubHttpHandler(
            request => scenario switch
            {
                0 => FakeResellerClub.Reply(HttpStatusCode.InternalServerError, FakeResellerClub.Failure(KnownSentence)),
                1 => FakeResellerClub.Reply(HttpStatusCode.Unauthorized, FakeResellerClub.Failure("Authentication failed")),
                2 => FakeResellerClub.Reply(HttpStatusCode.TooManyRequests, "{}"),
                3 => FakeResellerClub.Reply(HttpStatusCode.InternalServerError, "<html>down</html>"),
                4 => throw new HttpRequestException("connect failed to " + request.RequestUri),
                _ => FakeResellerClub.Reply(HttpStatusCode.OK, "not json"),
            });
        var logger = new RecordingLogger<ResellerClubSender>();
        var endpoint = ResellerClubEndpoint.TryCreate(RegistrarHarness.Connection())
            ?? throw new InvalidOperationException("The sample connection is usable.");
        var sender = new ResellerClubSender(new HttpClient(handler), endpoint, logger, TimeProvider.System);
        var read = ResellerClubCall.Read("domains/search.json", ResellerClubCall.Field("domain-name", "example"));
        var shown = new List<string>();

        try
        {
            var result = await sender.SendAsync(read, CancellationToken.None);
            shown.Add(result.ToString() ?? string.Empty);
            shown.Add(result.Outcome.ToString());
        }
        catch (ResellerClubApiException failure)
        {
            shown.Add(failure.ToString());
            Assert.Null(failure.InnerException);
        }

        shown.AddRange(logger.Lines);
        Assert.All(
            shown,
            text =>
            {
                Assert.DoesNotContain(FakeResellerClub.ApiKey, text, StringComparison.Ordinal);
                Assert.DoesNotContain("api-key", text, StringComparison.Ordinal);
                Assert.DoesNotContain("https://", text, StringComparison.Ordinal);
            });
    }

    /// <summary>An answer that rejects the credentials is a refusal as access denied, for 401 and 403 alike.</summary>
    /// <param name="status">The HTTP status.</param>
    [Theory]
    [InlineData(HttpStatusCode.Unauthorized)]
    [InlineData(HttpStatusCode.Forbidden)]
    public async Task SendAsync_RejectedCredentials_IsAccessDenied(HttpStatusCode status)
    {
        var result = await SenderAnswering(status, """{"status":"ERROR","message":"nope"}""")
            .SendAsync(Call, CancellationToken.None);

        Assert.Equal(ResellerClubOutcome.Refused, result.Outcome);
        Assert.Equal(RegistrarRefusalReason.AccessDenied, result.Refusal);
    }

    /// <summary>The documented sentence is a refusal, also when the registrar sends it with HTTP 500.</summary>
    /// <param name="status">The HTTP status.</param>
    [Theory]
    [InlineData(HttpStatusCode.OK)]
    [InlineData(HttpStatusCode.InternalServerError)]
    public async Task SendAsync_KnownSentence_IsARefusalWhateverTheStatus(HttpStatusCode status)
    {
        var body = $$"""{"status":"ERROR","message":"{{KnownSentence}}."}""";

        var result = await SenderAnswering(status, body).SendAsync(Call, CancellationToken.None);

        Assert.Equal(ResellerClubOutcome.Refused, result.Outcome);
        Assert.Equal(RegistrarRefusalReason.AccessDenied, result.Refusal);
    }

    /// <summary>
    /// An error reply with a sentence the plugin does not know is a refusal with
    /// <see cref="RegistrarRefusalReason.Other"/> whatever the status, and the sentence is not logged.
    /// </summary>
    /// <param name="status">The HTTP status of the answer.</param>
    [Theory]
    [InlineData(HttpStatusCode.OK)]
    [InlineData(HttpStatusCode.InternalServerError)]
    public async Task SendAsync_UnknownSentence_IsRefusedAsOther(HttpStatusCode status)
    {
        var logger = new RecordingLogger<ResellerClubSender>();
        var endpoint = ResellerClubEndpoint.TryCreate(RegistrarHarness.Connection())
            ?? throw new InvalidOperationException("The sample connection is usable.");
        var handler = new StubHttpHandler(
            _ => FakeResellerClub.Reply(status, """{"status":"ERROR","message":"Something else"}"""));
        var sender = new ResellerClubSender(new HttpClient(handler), endpoint, logger, TimeProvider.System);

        var result = await sender.SendAsync(Call, CancellationToken.None);

        Assert.Equal(ResellerClubOutcome.Refused, result.Outcome);
        Assert.Equal(RegistrarRefusalReason.Other, result.Refusal);
        Assert.DoesNotContain(logger.Lines, line => line.Contains("Something else", StringComparison.Ordinal));
    }

    /// <summary>A server error without a sentence is an outage.</summary>
    [Fact]
    public async Task SendAsync_ServerErrorWithoutASentence_ThrowsServerError()
    {
        var sender = SenderAnswering(HttpStatusCode.BadGateway, "<html>Bad gateway</html>");

        var failure = await Assert.ThrowsAsync<ResellerClubApiException>(
            () => sender.SendAsync(Call, CancellationToken.None));

        Assert.Equal(ResellerClubApiFault.ServerError, failure.Fault);
        Assert.Equal(502, failure.HttpStatus);
    }

    /// <summary>A throttled call is a fault of its own, so the host retries it later.</summary>
    [Fact]
    public async Task SendAsync_TooManyRequests_ThrowsRateLimited()
    {
        var sender = SenderAnswering(HttpStatusCode.TooManyRequests, string.Empty);

        var failure = await Assert.ThrowsAsync<ResellerClubApiException>(
            () => sender.SendAsync(Call, CancellationToken.None));

        Assert.Equal(ResellerClubApiFault.RateLimited, failure.Fault);
    }

    /// <summary>A body that is not JSON is a fault.</summary>
    [Fact]
    public async Task SendAsync_BodyThatIsNotJson_ThrowsNotJson()
    {
        var sender = SenderAnswering(HttpStatusCode.OK, "not json");

        var failure = await Assert.ThrowsAsync<ResellerClubApiException>(
            () => sender.SendAsync(Call, CancellationToken.None));

        Assert.Equal(ResellerClubApiFault.NotJson, failure.Fault);
    }

    /// <summary>An unexpected status with a clean answer is a fault, never a success.</summary>
    [Fact]
    public async Task SendAsync_NotFoundStatusWithoutAnError_ThrowsUnexpectedStatus()
    {
        var sender = SenderAnswering(HttpStatusCode.NotFound, "{}");

        var failure = await Assert.ThrowsAsync<ResellerClubApiException>(
            () => sender.SendAsync(Call, CancellationToken.None));

        Assert.Equal(ResellerClubApiFault.UnexpectedStatus, failure.Fault);
    }

    /// <summary>A connection that fails is a transport fault that keeps neither the address nor the original exception.</summary>
    [Fact]
    public async Task SendAsync_ConnectionFailure_ThrowsTransportWithoutTheInnerException()
    {
        var sender = SenderOver(
            new StubHttpHandler(_ => throw new HttpRequestException("could not reach https://private.example/")));

        var failure = await Assert.ThrowsAsync<ResellerClubApiException>(
            () => sender.SendAsync(Call, CancellationToken.None));

        Assert.Equal(ResellerClubApiFault.Transport, failure.Fault);
        Assert.Null(failure.InnerException);
        Assert.DoesNotContain("private.example", failure.Message, StringComparison.Ordinal);
    }

    /// <summary>An answer that ended at another address is refused before its body is read.</summary>
    [Fact]
    public async Task SendAsync_AnswerFromAnotherHost_ThrowsForeignHost()
    {
        var handler = new StubHttpHandler(
            _ =>
            {
                var response = FakeResellerClub.Reply(HttpStatusCode.OK, "{}");
                response.RequestMessage = new HttpRequestMessage(HttpMethod.Post, "https://elsewhere.example/api/x.json");
                return response;
            });

        var failure = await Assert.ThrowsAsync<ResellerClubApiException>(
            () => SenderOver(handler).SendAsync(Call, CancellationToken.None));

        Assert.Equal(ResellerClubApiFault.ForeignHost, failure.Fault);
    }

    /// <summary>A cancellation the caller asked for stays a cancellation.</summary>
    [Fact]
    public async Task SendAsync_CancelledByTheCaller_StaysACancellation()
    {
        using var cancellation = new CancellationTokenSource();
        var handler = new StubHttpHandler(
            async (_, token) =>
            {
                await Task.Delay(Timeout.Infinite, token);
                return FakeResellerClub.Reply(HttpStatusCode.OK, "{}");
            });
        var pending = SenderOver(handler).SendAsync(Call, cancellation.Token);

        cancellation.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => pending);
    }
}
