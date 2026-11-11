using System.Net;
using Hostpanel.Sdk.Plugins.Enums;
using Innovayse.Hostpanel.Plugins.ResellerClub.Domain;
using Innovayse.Hostpanel.Plugins.ResellerClub.Domain.Enums;
using Innovayse.Hostpanel.Plugins.ResellerClub.Infrastructure;
using Innovayse.Hostpanel.Plugins.ResellerClub.Infrastructure.Configuration;
using Innovayse.Hostpanel.Plugins.ResellerClub.Infrastructure.Exceptions;
using Innovayse.Hostpanel.Plugins.ResellerClub.Tests.Support;

namespace Innovayse.Hostpanel.Plugins.ResellerClub.Tests.Infrastructure;

/// <summary>
/// What the API client makes of the answers of ResellerClub: what is a value, a refusal or an unknown outcome, and what
/// an exception reveals.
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

    /// <summary>A count is read from the number of rows the registrar says it holds.</summary>
    [Fact]
    public async Task CountDomains_ReadsTheRowCount()
    {
        const string body = """{"recsonpage":"1","recsindb":"42","1":{"entity.description":"a.example.test"}}""";
        var client = ClientFor(_ => FakeResellerClub.Reply(HttpStatusCode.OK, body));

        var result = await client.CountDomainsAsync(CancellationToken.None);

        Assert.Equal(42, result.Value);
    }

    /// <summary>An answer with no count is not understood, so it throws.</summary>
    [Fact]
    public async Task CountDomains_WithoutACount_Throws()
    {
        var client = ClientFor(_ => FakeResellerClub.Reply(HttpStatusCode.OK, "{}"));

        await Assert.ThrowsAsync<ResellerClubApiException>(() => client.CountDomainsAsync(CancellationToken.None));
    }

    /// <summary>HTTP 401 and 403 are a refusal with access denied.</summary>
    /// <param name="status">The status.</param>
    [Theory]
    [InlineData(HttpStatusCode.Unauthorized)]
    [InlineData(HttpStatusCode.Forbidden)]
    public async Task Calls_RejectedForTheirCredentials_AreAccessDenied(HttpStatusCode status)
    {
        var client = ClientFor(_ => FakeResellerClub.Reply(status, "{}"));

        var result = await client.CountDomainsAsync(CancellationToken.None);

        Assert.Equal(ResellerClubOutcome.Refused, result.Outcome);
        Assert.Equal(RegistrarRefusalReason.AccessDenied, result.Refusal);
    }

    /// <summary>A server error, a throttled call and a body that is not JSON leave the outcome unknown.</summary>
    /// <param name="status">The status.</param>
    /// <param name="body">The body.</param>
    [Theory]
    [InlineData(HttpStatusCode.InternalServerError, "{}")]
    [InlineData(HttpStatusCode.ServiceUnavailable, """{"status":"ERROR","message":"Authentication failed"}""")]
    [InlineData(HttpStatusCode.TooManyRequests, "{}")]
    [InlineData(HttpStatusCode.OK, "<html>maintenance</html>")]
    [InlineData(HttpStatusCode.OK, "")]
    public async Task Calls_WithAnUnreliableAnswer_Throw(HttpStatusCode status, string body)
    {
        var client = ClientFor(_ => FakeResellerClub.Reply(status, body));

        var failure = await Assert.ThrowsAsync<ResellerClubApiException>(
            () => client.CountDomainsAsync(CancellationToken.None));

        Assert.DoesNotContain("maintenance", failure.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(FakeResellerClub.ApiKey, failure.Message, StringComparison.Ordinal);
    }

    /// <summary>
    /// A refusal the call cannot answer is not turned into a refusal: it throws, and the sentence is not in the
    /// message.
    /// </summary>
    [Fact]
    public async Task Calls_WithARefusalTheyCannotAnswer_Throw()
    {
        var client = ClientFor(
            _ => FakeResellerClub.Reply(
                HttpStatusCode.OK,
                FakeResellerClub.Failure("Insufficient funds in your account")));

        var failure = await Assert.ThrowsAsync<ResellerClubApiException>(
            () => client.CountDomainsAsync(CancellationToken.None));

        Assert.DoesNotContain("funds", failure.Message, StringComparison.Ordinal);
    }

    /// <summary>
    /// The availability of a name the answer does not describe, or describes as something the plugin does not know,
    /// throws.
    /// </summary>
    [Fact]
    public async Task CheckAvailability_WithAnUnknownStatus_Throws()
    {
        const string body = """{"example.test":{"status":"unknown"}}""";
        var client = ClientFor(_ => FakeResellerClub.Reply(HttpStatusCode.OK, body));
        var name = ResellerClubDomainName.TryParse("example.test");
        Assert.NotNull(name);

        await Assert.ThrowsAsync<ResellerClubApiException>(
            () => client.CheckAvailabilityAsync(name, CancellationToken.None));
    }

    /// <summary>A search that is longer than the pages the plugin reads throws instead of running for ever.</summary>
    [Fact]
    public async Task FindOrderId_WhenTheSearchNeverEnds_Throws()
    {
        const string body =
            """{"recsonpage":"1","recsindb":"100000","1":{"entity.description":"x.test","orders.orderid":"5"}}""";
        var client = ClientFor(_ => FakeResellerClub.Reply(HttpStatusCode.OK, body));

        await Assert.ThrowsAsync<ResellerClubApiException>(
            () => client.FindOrderIdAsync("held.example.test", CancellationToken.None));
    }

    /// <summary>A search that counts rows but returns none is not understood.</summary>
    [Fact]
    public async Task FindOrderId_WhenAPageHoldsNoRows_Throws()
    {
        var client = ClientFor(_ => FakeResellerClub.Reply(HttpStatusCode.OK, """{"recsonpage":"0","recsindb":"3"}"""));

        await Assert.ThrowsAsync<ResellerClubApiException>(
            () => client.FindOrderIdAsync("held.example.test", CancellationToken.None));
    }

    /// <summary>An answer that names no registrar id for a registration is not accepted as a success.</summary>
    [Fact]
    public async Task Register_WithoutAnOrderId_Throws()
    {
        var client = ClientFor(_ => FakeResellerClub.Reply(HttpStatusCode.OK, """{"status":"Success"}"""));
        var registration = new ResellerClubRegistration(
            "example.test",
            1,
            false,
            false,
            ["ns1.example.test"],
            "1",
            "2");

        await Assert.ThrowsAsync<ResellerClubApiException>(
            () => client.RegisterAsync(registration, CancellationToken.None));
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
