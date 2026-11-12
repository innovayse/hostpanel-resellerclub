using System.Net;
using Hostpanel.Sdk.Plugins.Enums;
using Innovayse.Hostpanel.Plugins.ResellerClub.Domain;
using Innovayse.Hostpanel.Plugins.ResellerClub.Domain.Enums;
using Innovayse.Hostpanel.Plugins.ResellerClub.Infrastructure;
using Innovayse.Hostpanel.Plugins.ResellerClub.Infrastructure.Configuration;
using Innovayse.Hostpanel.Plugins.ResellerClub.Infrastructure.Enums;
using Innovayse.Hostpanel.Plugins.ResellerClub.Infrastructure.Exceptions;
using Innovayse.Hostpanel.Plugins.ResellerClub.Infrastructure.Json;
using Innovayse.Hostpanel.Plugins.ResellerClub.Tests.Support;
using Microsoft.Extensions.Time.Testing;

namespace Innovayse.Hostpanel.Plugins.ResellerClub.Tests.Infrastructure;

/// <summary>
/// What the API client makes of the answers of ResellerClub: what is a value, a refusal or an unknown outcome, which
/// kind of fault an unknown outcome is, and what an exception reveals.
/// </summary>
public sealed class ResellerClubApiClientTests
{
    /// <summary>Builds a client that talks to a handler.</summary>
    /// <param name="handler">The handler that stands for the registrar.</param>
    /// <param name="time">The clock the call deadlines run on, or <see langword="null"/> for the system clock.</param>
    /// <returns>The client.</returns>
    private static ResellerClubApiClient ClientOn(HttpMessageHandler handler, TimeProvider? time = null)
    {
        var endpoint = ResellerClubEndpoint.TryCreate(RegistrarHarness.Connection())
            ?? throw new InvalidOperationException("The sample connection is usable.");
        return new ResellerClubApiClient(
            new HttpClient(handler),
            endpoint,
            new RecordingLogger<ResellerClubApiClient>(),
            time ?? TimeProvider.System);
    }

    /// <summary>Builds a client that talks to a handler.</summary>
    /// <param name="answer">Makes the answer to a request.</param>
    /// <returns>The client.</returns>
    private static ResellerClubApiClient ClientFor(Func<HttpRequestMessage, HttpResponseMessage> answer)
    {
        return ClientOn(new StubHttpHandler(answer));
    }

    /// <summary>Builds a client whose every answer is the same.</summary>
    /// <param name="status">The HTTP status.</param>
    /// <param name="body">The body.</param>
    /// <returns>The client.</returns>
    private static ResellerClubApiClient ClientAnswering(HttpStatusCode status, string body)
    {
        return ClientFor(_ => FakeResellerClub.Reply(status, body));
    }

    /// <summary>A count is read from the number of rows the registrar says it holds.</summary>
    [Fact]
    public async Task CountDomains_ReadsTheRowCount()
    {
        const string body = """{"recsonpage":"1","recsindb":"42","1":{"entity.description":"a.example.test"}}""";
        var client = ClientAnswering(HttpStatusCode.OK, body);

        var result = await client.CountDomainsAsync(CancellationToken.None);

        Assert.Equal(42, result.Value);
    }

    /// <summary>An answer with no count is not understood, so it throws a fault of that kind.</summary>
    [Fact]
    public async Task CountDomains_WithoutACount_ThrowsAMissingCountFault()
    {
        var client = ClientAnswering(HttpStatusCode.OK, "{}");

        var failure = await Assert.ThrowsAsync<ResellerClubApiException>(
            () => client.CountDomainsAsync(CancellationToken.None));

        Assert.Equal(ResellerClubApiFault.MissingCount, failure.Fault);
        Assert.Equal(ResellerClubPaths.DomainSearch, failure.Path);
        Assert.Equal((int)HttpStatusCode.OK, failure.HttpStatus);
    }

    /// <summary>HTTP 401 and 403 are a refusal with access denied.</summary>
    /// <param name="status">The status.</param>
    [Theory]
    [InlineData(HttpStatusCode.Unauthorized)]
    [InlineData(HttpStatusCode.Forbidden)]
    public async Task Calls_RejectedForTheirCredentials_AreAccessDenied(HttpStatusCode status)
    {
        var client = ClientAnswering(status, "{}");

        var result = await client.CountDomainsAsync(CancellationToken.None);

        Assert.Equal(ResellerClubOutcome.Refused, result.Outcome);
        Assert.Equal(RegistrarRefusalReason.AccessDenied, result.Refusal);
    }

    /// <summary>
    /// The one sentence the vendor documents for an address that is not whitelisted is a refusal with access denied,
    /// whether it comes with HTTP 500, as the knowledge base describes every error, or with HTTP 200.
    /// </summary>
    /// <param name="status">The status.</param>
    [Theory]
    [InlineData(HttpStatusCode.InternalServerError)]
    [InlineData(HttpStatusCode.OK)]
    public async Task Calls_WithTheDocumentedWhitelistSentence_AreAccessDenied(HttpStatusCode status)
    {
        var sentence = FakeResellerClub.Failure(FakeResellerClub.NotWhitelistedSentence);
        var client = ClientAnswering(status, sentence);

        var result = await client.CountDomainsAsync(CancellationToken.None);

        Assert.Equal(ResellerClubOutcome.Refused, result.Outcome);
        Assert.Equal(RegistrarRefusalReason.AccessDenied, result.Refusal);
    }

    /// <summary>
    /// A server error without a sentence, a throttled call and a body that is not JSON leave the outcome unknown, each
    /// with its own kind of fault, and nothing of the answer is in the message.
    /// </summary>
    /// <param name="status">The status.</param>
    /// <param name="body">The body.</param>
    /// <param name="fault">The kind of fault.</param>
    [Theory]
    [InlineData(HttpStatusCode.InternalServerError, "{}", ResellerClubApiFault.ServerError)]
    [InlineData(HttpStatusCode.BadGateway, "<html>maintenance</html>", ResellerClubApiFault.ServerError)]
    [InlineData(HttpStatusCode.ServiceUnavailable, "", ResellerClubApiFault.ServerError)]
    [InlineData(HttpStatusCode.TooManyRequests, "{}", ResellerClubApiFault.RateLimited)]
    [InlineData(HttpStatusCode.OK, "<html>maintenance</html>", ResellerClubApiFault.NotJson)]
    [InlineData(HttpStatusCode.OK, "", ResellerClubApiFault.NotJson)]
    [InlineData(HttpStatusCode.NotFound, "{}", ResellerClubApiFault.UnexpectedStatus)]
    public async Task Calls_WithAnUnreliableAnswer_ThrowATypedFault(
        HttpStatusCode status,
        string body,
        ResellerClubApiFault fault)
    {
        var client = ClientAnswering(status, body);

        var failure = await Assert.ThrowsAsync<ResellerClubApiException>(
            () => client.CountDomainsAsync(CancellationToken.None));

        Assert.Equal(fault, failure.Fault);
        Assert.Equal((int)status, failure.HttpStatus);
        Assert.DoesNotContain("maintenance", failure.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(FakeResellerClub.ApiKey, failure.Message, StringComparison.Ordinal);
    }

    /// <summary>
    /// A server error that carries a sentence the plugin does not know is an unrecognised error, not an outage, and the
    /// sentence is not in the message.
    /// </summary>
    [Fact]
    public async Task Calls_WithAServerErrorAndAnUnknownSentence_ThrowAnUnrecognisedErrorFault()
    {
        var sentence = FakeResellerClub.Failure("Authentication failed for this account");
        var client = ClientAnswering(HttpStatusCode.InternalServerError, sentence);

        var failure = await Assert.ThrowsAsync<ResellerClubApiException>(
            () => client.CountDomainsAsync(CancellationToken.None));

        Assert.Equal(ResellerClubApiFault.UnrecognisedError, failure.Fault);
        Assert.Equal((int)HttpStatusCode.InternalServerError, failure.HttpStatus);
        Assert.DoesNotContain("Authentication", failure.Message, StringComparison.Ordinal);
    }

    /// <summary>
    /// An error sentence that is not a documented one is not turned into a refusal, even when it names a reason the
    /// plugin knows: it throws, and the sentence is not in the message.
    /// </summary>
    [Fact]
    public async Task Calls_WithAnUnknownErrorSentence_ThrowAnUnrecognisedErrorFault()
    {
        var sentence = FakeResellerClub.Failure("Insufficient funds in your account");
        var client = ClientAnswering(HttpStatusCode.InternalServerError, sentence);

        var failure = await Assert.ThrowsAsync<ResellerClubApiException>(
            () => client.CountDomainsAsync(CancellationToken.None));

        Assert.Equal(ResellerClubApiFault.UnrecognisedError, failure.Fault);
        Assert.DoesNotContain("funds", failure.Message, StringComparison.Ordinal);
    }

    /// <summary>
    /// The availability of a name the answer does not describe, or describes as something the plugin does not know,
    /// throws.
    /// </summary>
    [Fact]
    public async Task CheckAvailability_WithAnUnknownStatus_ThrowsAnUnknownAvailabilityFault()
    {
        const string body = """{"example.test":{"status":"unknown"}}""";
        var client = ClientAnswering(HttpStatusCode.OK, body);
        var name = ResellerClubDomainName.TryParse("example.test");
        Assert.NotNull(name);

        var failure = await Assert.ThrowsAsync<ResellerClubApiException>(
            () => client.CheckAvailabilityAsync(name, CancellationToken.None));

        Assert.Equal(ResellerClubApiFault.UnknownAvailability, failure.Fault);
    }

    /// <summary>A search that is longer than the pages the plugin reads throws instead of running for ever.</summary>
    [Fact]
    public async Task FindOrderId_WhenTheSearchNeverEnds_ThrowsASearchTooLongFault()
    {
        const string body =
            """{"recsonpage":"1","recsindb":"100000","1":{"entity.description":"x.test","orders.orderid":"5"}}""";
        var client = ClientAnswering(HttpStatusCode.OK, body);

        var failure = await Assert.ThrowsAsync<ResellerClubApiException>(
            () => client.FindOrderIdAsync("held.example.test", CancellationToken.None));

        Assert.Equal(ResellerClubApiFault.SearchTooLong, failure.Fault);
    }

    /// <summary>A search that counts rows but returns none is not understood.</summary>
    [Fact]
    public async Task FindOrderId_WhenAPageHoldsNoRows_ThrowsAnEmptyPageFault()
    {
        var client = ClientAnswering(HttpStatusCode.OK, """{"recsonpage":"0","recsindb":"3"}""");

        var failure = await Assert.ThrowsAsync<ResellerClubApiException>(
            () => client.FindOrderIdAsync("held.example.test", CancellationToken.None));

        Assert.Equal(ResellerClubApiFault.EmptyPage, failure.Fault);
    }

    /// <summary>A row of the very domain that holds no order id is not understood.</summary>
    [Fact]
    public async Task FindOrderId_WhenTheRowHoldsNoOrderId_ThrowsAMissingIdFault()
    {
        const string body = """{"recsonpage":"1","recsindb":"1","1":{"entity.description":"held.example.test"}}""";
        var client = ClientAnswering(HttpStatusCode.OK, body);

        var failure = await Assert.ThrowsAsync<ResellerClubApiException>(
            () => client.FindOrderIdAsync("held.example.test", CancellationToken.None));

        Assert.Equal(ResellerClubApiFault.MissingId, failure.Fault);
    }

    /// <summary>An answer that names no registrar id for a registration is not accepted as a success.</summary>
    [Fact]
    public async Task Register_WithoutAnOrderId_ThrowsAMissingIdFault()
    {
        var client = ClientAnswering(HttpStatusCode.OK, """{"status":"Success"}""");
        var registration = new ResellerClubRegistration(
            "example.test",
            1,
            false,
            false,
            ["ns1.example.test"],
            "1",
            "2");

        var failure = await Assert.ThrowsAsync<ResellerClubApiException>(
            () => client.RegisterAsync(registration, CancellationToken.None));

        Assert.Equal(ResellerClubApiFault.MissingId, failure.Fault);
        Assert.Equal(ResellerClubPaths.DomainRegister, failure.Path);
    }

    /// <summary>A default nameserver answer with no nameserver is not understood.</summary>
    [Fact]
    public async Task GetDefaultNameservers_WithoutAny_ThrowsAMissingNameserversFault()
    {
        var client = ClientAnswering(HttpStatusCode.OK, "{}");

        var failure = await Assert.ThrowsAsync<ResellerClubApiException>(
            () => client.GetDefaultNameserversAsync("1", CancellationToken.None));

        Assert.Equal(ResellerClubApiFault.MissingNameservers, failure.Fault);
    }

    /// <summary>An answer that declares more bytes than the limit is refused before its body is read.</summary>
    [Fact]
    public async Task Calls_WithADeclaredLengthOverTheLimit_ThrowATooLargeFault()
    {
        var client = ClientFor(
            _ => new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new ByteArrayContent(new byte[ResellerClubBodyReader.MaxBytes + 1]),
            });

        var failure = await Assert.ThrowsAsync<ResellerClubApiException>(
            () => client.CountDomainsAsync(CancellationToken.None));

        Assert.Equal(ResellerClubApiFault.TooLarge, failure.Fault);
        Assert.Equal((int)HttpStatusCode.OK, failure.HttpStatus);
    }

    /// <summary>An answer with no declared length is cut off when the bytes that arrive pass the limit.</summary>
    [Fact]
    public async Task Calls_WithMoreBytesThanTheLimitAndNoDeclaredLength_ThrowATooLargeFault()
    {
        var content = new UnknownLengthContent(new byte[ResellerClubBodyReader.MaxBytes + 1]);
        var client = ClientFor(_ => new HttpResponseMessage(HttpStatusCode.InternalServerError) { Content = content });

        var failure = await Assert.ThrowsAsync<ResellerClubApiException>(
            () => client.CountDomainsAsync(CancellationToken.None));

        Assert.Equal(ResellerClubApiFault.TooLarge, failure.Fault);
        Assert.Equal((int)HttpStatusCode.InternalServerError, failure.HttpStatus);
        Assert.True(content.WasRead);
    }

    /// <summary>An answer far longer than usual but within the limit is read, as the cost price list needs.</summary>
    [Fact]
    public async Task Calls_WithALongAnswerWithinTheLimit_AreRead()
    {
        var filler = new string('x', 4 * 1024 * 1024);
        var body = "{\"recsindb\":\"3\",\"filler\":\"" + filler + "\"}";
        var client = ClientAnswering(HttpStatusCode.OK, body);

        var result = await client.CountDomainsAsync(CancellationToken.None);

        Assert.Equal(3, result.Value);
    }

    /// <summary>
    /// An answer that comes from an address which is not a ResellerClub one, as after a redirect, is refused before its
    /// body is read, and the body is never used.
    /// </summary>
    /// <param name="address">The address the answer finally came from.</param>
    [Theory]
    [InlineData("https://attacker.example.test/api/domains/search.json")]
    [InlineData("http://httpapi.com/api/domains/search.json")]
    [InlineData("https://httpapi.com:8443/api/domains/search.json")]
    [InlineData("https://httpapi.com.example.test/api/domains/search.json")]
    public async Task Calls_AnsweredFromAnotherAddress_ThrowAForeignHostFault(string address)
    {
        var content = new UnknownLengthContent("""{"recsindb":"1"}"""u8.ToArray());
        var client = ClientFor(
            _ => new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = content,
                RequestMessage = new HttpRequestMessage(HttpMethod.Get, address),
            });

        var failure = await Assert.ThrowsAsync<ResellerClubApiException>(
            () => client.CountDomainsAsync(CancellationToken.None));

        Assert.Equal(ResellerClubApiFault.ForeignHost, failure.Fault);
        Assert.False(content.WasRead);
        Assert.DoesNotContain("attacker", failure.Message, StringComparison.Ordinal);
    }

    /// <summary>An answer that names no request it answers is not trusted, since its address is unknown.</summary>
    [Fact]
    public async Task Calls_AnsweredWithoutARequestAddress_ThrowAForeignHostFault()
    {
        var client = ClientOn(new BareResponseHandler());

        var failure = await Assert.ThrowsAsync<ResellerClubApiException>(
            () => client.CountDomainsAsync(CancellationToken.None));

        Assert.Equal(ResellerClubApiFault.ForeignHost, failure.Fault);
    }

    /// <summary>
    /// A call that is still unanswered when its deadline passes on the injected clock ends in a timeout fault, not
    /// before, and the fault carries no inner exception.
    /// </summary>
    [Fact]
    public async Task Calls_WithoutAnAnswerForSixtySeconds_ThrowATimeoutFault()
    {
        var time = new FakeTimeProvider();
        var client = ClientOn(new StubHttpHandler(NeverAnswers), time);
        var pending = client.CountDomainsAsync(CancellationToken.None);

        time.Advance(TimeSpan.FromSeconds(59));
        Assert.False(pending.IsCompleted);
        time.Advance(TimeSpan.FromSeconds(1));

        var failure = await Assert.ThrowsAsync<ResellerClubApiException>(() => pending);
        Assert.Equal(ResellerClubApiFault.Timeout, failure.Fault);
        Assert.Equal(ResellerClubApiException.NoHttpStatus, failure.HttpStatus);
        Assert.Null(failure.InnerException);
    }

    /// <summary>A cancellation the caller asked for stays a cancellation and is never turned into a fault.</summary>
    [Fact]
    public async Task Calls_CancelledByTheCaller_StayACancellation()
    {
        var time = new FakeTimeProvider();
        var client = ClientOn(new StubHttpHandler(NeverAnswers), time);
        using var source = new CancellationTokenSource();
        var pending = client.CountDomainsAsync(source.Token);

        await source.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => pending);
    }

    /// <summary>
    /// A connection that fails, or breaks while the answer is read, is a transport fault with no inner exception, so
    /// the text of the failure, which can hold an address, never travels on.
    /// </summary>
    /// <param name="broken">The failure of the connection.</param>
    [Theory]
    [MemberData(nameof(BrokenConnections))]
    public async Task Calls_WithABrokenConnection_ThrowATransportFault(Exception broken)
    {
        var client = ClientFor(_ => throw broken);

        var failure = await Assert.ThrowsAsync<ResellerClubApiException>(
            () => client.CountDomainsAsync(CancellationToken.None));

        Assert.Equal(ResellerClubApiFault.Transport, failure.Fault);
        Assert.Equal(ResellerClubApiException.NoHttpStatus, failure.HttpStatus);
        Assert.Null(failure.InnerException);
        Assert.DoesNotContain("secret.example.test", failure.ToString(), StringComparison.Ordinal);
    }

    /// <summary>The failures a connection can end with.</summary>
    /// <returns>One row for each failure.</returns>
    public static TheoryData<Exception> BrokenConnections()
    {
        return new TheoryData<Exception>
        {
            new HttpRequestException("connection to secret.example.test refused"),
            new IOException("the stream of secret.example.test broke"),
        };
    }

    /// <summary>Answers nothing until the call is cancelled.</summary>
    /// <param name="request">The request.</param>
    /// <param name="ct">The token that ends the wait.</param>
    /// <returns>Never a response.</returns>
    private static async Task<HttpResponseMessage> NeverAnswers(HttpRequestMessage request, CancellationToken ct)
    {
        await Task.Delay(Timeout.InfiniteTimeSpan, ct);
        return new HttpResponseMessage(HttpStatusCode.OK);
    }

    /// <summary>A password the plugin makes for a customer meets the registrar's rules every time.</summary>
    [Fact]
    public void Passwords_MeetTheRules()
    {
        for (var attempt = 0; attempt < 50; attempt++)
        {
            var password = ResellerClubPasswords.Generate();

            Assert.Equal(15, password.Length);
            Assert.Contains(password, char.IsUpper);
            Assert.Contains(password, char.IsLower);
            Assert.Contains(password, char.IsDigit);
        }
    }
}
