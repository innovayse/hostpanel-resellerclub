using System.Net;
using Hostpanel.Sdk.Plugins.Enums;
using Innovayse.Hostpanel.Plugins.ResellerClub.Domain;
using Innovayse.Hostpanel.Plugins.ResellerClub.Domain.Enums;
using Innovayse.Hostpanel.Plugins.ResellerClub.Infrastructure;
using Innovayse.Hostpanel.Plugins.ResellerClub.Infrastructure.Configuration;
using Innovayse.Hostpanel.Plugins.ResellerClub.Infrastructure.Enums;
using Innovayse.Hostpanel.Plugins.ResellerClub.Infrastructure.Exceptions;
using Innovayse.Hostpanel.Plugins.ResellerClub.Tests.Support;

namespace Innovayse.Hostpanel.Plugins.ResellerClub.Tests.Infrastructure;

/// <summary>
/// What the API client makes of the answers of ResellerClub: what is a value, a refusal or an unknown outcome, which
/// kind of fault an unknown outcome is, and what an exception reveals.
/// </summary>
public sealed class ResellerClubApiClientTests
{
    /// <summary>Builds a client that talks to a handler.</summary>
    /// <param name="answer">Makes the answer to a request.</param>
    /// <returns>The client.</returns>
    private static ResellerClubApiClient ClientFor(Func<HttpRequestMessage, HttpResponseMessage> answer)
    {
        var endpoint = ResellerClubEndpoint.TryCreate(RegistrarHarness.Connection())
            ?? throw new InvalidOperationException("The sample connection is usable.");
        return new ResellerClubApiClient(
            new HttpClient(new StubHttpHandler(answer)),
            endpoint,
            new RecordingLogger<ResellerClubApiClient>());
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
    /// whatever the HTTP status says.
    /// </summary>
    [Fact]
    public async Task Calls_WithTheDocumentedWhitelistSentence_AreAccessDenied()
    {
        var sentence = FakeResellerClub.Failure(FakeResellerClub.NotWhitelistedSentence);
        var client = ClientAnswering(HttpStatusCode.OK, sentence);

        var result = await client.CountDomainsAsync(CancellationToken.None);

        Assert.Equal(ResellerClubOutcome.Refused, result.Outcome);
        Assert.Equal(RegistrarRefusalReason.AccessDenied, result.Refusal);
    }

    /// <summary>
    /// A server error, a throttled call and a body that is not JSON leave the outcome unknown, each with its own kind
    /// of fault, and nothing of the answer is in the message.
    /// </summary>
    /// <param name="status">The status.</param>
    /// <param name="body">The body.</param>
    /// <param name="fault">The kind of fault.</param>
    [Theory]
    [InlineData(HttpStatusCode.InternalServerError, "{}", ResellerClubApiFault.UnexpectedStatus)]
    [InlineData(
        HttpStatusCode.ServiceUnavailable,
        """{"status":"ERROR","message":"Authentication failed"}""",
        ResellerClubApiFault.UnexpectedStatus)]
    [InlineData(HttpStatusCode.TooManyRequests, "{}", ResellerClubApiFault.UnexpectedStatus)]
    [InlineData(HttpStatusCode.OK, "<html>maintenance</html>", ResellerClubApiFault.NotJson)]
    [InlineData(HttpStatusCode.OK, "", ResellerClubApiFault.NotJson)]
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
        Assert.DoesNotContain("Authentication", failure.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(FakeResellerClub.ApiKey, failure.Message, StringComparison.Ordinal);
    }

    /// <summary>
    /// An error sentence that is not a documented one is not turned into a refusal, even when it names a reason the
    /// plugin knows: it throws, and the sentence is not in the message.
    /// </summary>
    [Fact]
    public async Task Calls_WithAnUnknownErrorSentence_ThrowAnUnrecognisedErrorFault()
    {
        var client = ClientAnswering(HttpStatusCode.OK, FakeResellerClub.Failure("Insufficient funds in your account"));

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
