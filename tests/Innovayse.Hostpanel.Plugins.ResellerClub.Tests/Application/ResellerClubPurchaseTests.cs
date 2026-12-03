using System.Net;
using Hostpanel.Sdk.Plugins.Enums;
using Hostpanel.Sdk.Plugins.Registrar;
using Innovayse.Hostpanel.Plugins.ResellerClub.Domain;
using Innovayse.Hostpanel.Plugins.ResellerClub.Domain.Enums;
using Innovayse.Hostpanel.Plugins.ResellerClub.Tests.Support;

namespace Innovayse.Hostpanel.Plugins.ResellerClub.Tests.Application;

/// <summary>
/// Registration, transfer and renewal: what is sent, what is charged, and what is refused, repeated or thrown.
/// </summary>
public sealed class ResellerClubPurchaseTests
{
    /// <summary>The path of the registration call.</summary>
    private const string RegisterPath = "domains/register.json";

    /// <summary>Gets the harness the test runs on.</summary>
    private RegistrarHarness Harness { get; } = new();

    /// <summary>
    /// A new registration creates the customer, the contact and the order, and charges the balance once.
    /// </summary>
    [Fact]
    public async Task Register_NewDomain_CreatesCustomerContactAndOrder()
    {
        var result = await Harness.Plugin.RegisterAsync(RegistrarHarness.Register(), CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Succeeded, result.Outcome);
        var held = Harness.Fake.Find("new.example.test");
        Assert.NotNull(held);
        Assert.Equal(held.OrderId, result.Value?.RegistrarRef);
        Assert.Equal(FakeResellerClub.Now.AddYears(2), result.Value?.ExpiresAt);
        Assert.False(result.Value?.RequiresPolling);
        Assert.Equal(1000m - (2 * FakeResellerClub.PricePerYear), Harness.Fake.Balance);
        Assert.Equal(1, Harness.Fake.CustomerCount);
        Assert.Equal(new[] { "ns1.custom.example.test", "ns2.custom.example.test" }, held.Nameservers);
        Assert.True(held.Privacy);
    }

    /// <summary>
    /// A write carries the credentials in its form body and never in an address; a read is a GET, as the documented
    /// HTTP API requires (https://manage.resellerclub.com/kb/answer/753), and carries them in its query string.
    /// </summary>
    [Fact]
    public async Task Register_SendsWritesAsPostsAndReadsAsGets()
    {
        await Harness.Plugin.RegisterAsync(RegistrarHarness.Register(), CancellationToken.None);

        Assert.NotEmpty(Harness.Fake.Requests);
        Assert.Contains(Harness.Fake.Requests, request => request.Method == HttpMethod.Get);
        Assert.Contains(Harness.Fake.Requests, request => request.Method == HttpMethod.Post);
        Assert.All(Harness.Fake.Requests, request =>
        {
            Assert.Equal(FakeResellerClub.ApiKey, request.Field("api-key"));
            Assert.Equal(FakeResellerClub.UserId, request.Field("auth-userid"));
            if (request.Method == HttpMethod.Post)
            {
                Assert.Equal(string.Empty, request.Address.Query);
            }
            else
            {
                Assert.Equal(HttpMethod.Get, request.Method);
                Assert.Contains("api-key=", request.Address.Query, StringComparison.Ordinal);
            }
        });
    }

    /// <summary>A customer that already exists for the e-mail address is reused, not created again.</summary>
    [Fact]
    public async Task Register_ForAnExistingCustomer_ReusesIt()
    {
        Harness.Fake.AddDomain("held.example.test", FakeResellerClub.Now.AddYears(1));

        await Harness.Plugin.RegisterAsync(RegistrarHarness.Register(), CancellationToken.None);

        Assert.Equal(1, Harness.Fake.CustomerCount);
        Assert.Equal(0, Harness.Fake.Count("customers/signup.json"));
    }

    /// <summary>
    /// A domain the account already holds is answered as the earlier attempt, with nothing bought or stored.
    /// </summary>
    [Fact]
    public async Task Register_HeldDomain_IsAlreadyApplied()
    {
        var held = Harness.Fake.AddDomain("new.example.test", FakeResellerClub.Now.AddYears(1));
        var contacts = Harness.Fake.ContactCount;

        var result = await Harness.Plugin.RegisterAsync(RegistrarHarness.Register(), CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.AlreadyApplied, result.Outcome);
        Assert.Equal(held.OrderId, result.Value?.RegistrarRef);
        Assert.Equal(0, Harness.Fake.Count(RegisterPath));
        Assert.Equal(contacts, Harness.Fake.ContactCount);
    }

    /// <summary>Without nameservers the registrar's own for the customer are used.</summary>
    [Fact]
    public async Task Register_WithoutNameservers_UsesTheRegistrarDefaults()
    {
        await Harness.Plugin.RegisterAsync(RegistrarHarness.Register(nameservers: []), CancellationToken.None);

        Assert.Equal(
            new[] { FakeResellerClub.DefaultNameserver1, FakeResellerClub.DefaultNameserver2 },
            Harness.Fake.Find("new.example.test")?.Nameservers);
    }

    /// <summary>
    /// A balance that is too low is reported as an error reply in a sentence the plugin does not know, so the
    /// registration is refused with <see cref="RegistrarRefusalReason.Other"/> instead of throwing; no order is left
    /// behind.
    /// </summary>
    [Fact]
    public async Task Register_WithTooLittleBalance_IsRefused()
    {
        Harness.Fake.Balance = 5m;

        var result = await Harness.Plugin.RegisterAsync(RegistrarHarness.Register(), CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Refused, result.Outcome);
        Assert.Equal(RegistrarRefusalReason.Other, result.Reason);
        Assert.Null(Harness.Fake.Find("new.example.test"));
    }

    /// <summary>
    /// A contact without a registry form phone number is refused before anything is bought or stored.
    /// </summary>
    [Fact]
    public async Task Register_WithAnIncompleteContact_IsRefusedBeforeAnyPurchase()
    {
        var contact = FakeResellerClub.SampleContact() with { Phone = "5550100" };

        var result = await Harness.Plugin.RegisterAsync(
            RegistrarHarness.Register(contact: contact),
            CancellationToken.None);

        Assert.Equal(RegistrarRefusalReason.ContactInvalid, result.Reason);
        Assert.Equal(0, Harness.Fake.Count(RegisterPath));
        Assert.Equal(0, Harness.Fake.ContactCount);
    }

    /// <summary>A name that is not a host name is refused without a call that buys anything.</summary>
    [Fact]
    public async Task Register_WithAnInvalidName_IsRefused()
    {
        var result = await Harness.Plugin.RegisterAsync(
            RegistrarHarness.Register("not a domain"),
            CancellationToken.None);

        Assert.Equal(RegistrarRefusalReason.DomainUnavailable, result.Reason);
        Assert.Empty(Harness.Fake.Requests);
    }

    /// <summary>
    /// An error reply whose sentence is not a documented one is still a refusal, with
    /// <see cref="RegistrarRefusalReason.Other"/>, and the sentence is not logged.
    /// </summary>
    [Fact]
    public async Task Register_WithAnUnknownSentence_IsRefusedAsOther()
    {
        Harness.Fake.Intercept(
            RegisterPath,
            HttpStatusCode.InternalServerError,
            FakeResellerClub.Failure("Something odd happened"));

        var result = await Harness.Plugin.RegisterAsync(RegistrarHarness.Register(), CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Refused, result.Outcome);
        Assert.Equal(RegistrarRefusalReason.Other, result.Reason);
        Assert.DoesNotContain(Harness.Log.Lines, line => line.Contains("Something odd", StringComparison.Ordinal));
    }

    /// <summary>
    /// A sentence that only echoes the caller's own domain name is not read for a reason, even when the name holds a
    /// word that names one: it is refused as <see cref="RegistrarRefusalReason.Other"/>.
    /// </summary>
    [Fact]
    public async Task Register_WhenTheSentenceEchoesTheCallerInput_DoesNotRefuseOnTheEcho()
    {
        Harness.Fake.Intercept(
            RegisterPath,
            HttpStatusCode.InternalServerError,
            FakeResellerClub.Failure("Request for insufficient-funds.example.test failed"));

        var result = await Harness.Plugin.RegisterAsync(
            RegistrarHarness.Register("insufficient-funds.example.test"),
            CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Refused, result.Outcome);
        Assert.Equal(RegistrarRefusalReason.Other, result.Reason);
    }

    /// <summary>An address that is not whitelisted is refused with access denied.</summary>
    [Fact]
    public async Task Register_FromAnAddressThatIsNotWhitelisted_IsRefusedWithAccessDenied()
    {
        Harness.Fake.Intercept(
            RegisterPath,
            HttpStatusCode.InternalServerError,
            FakeResellerClub.Failure(FakeResellerClub.NotWhitelistedSentence));

        var result = await Harness.Plugin.RegisterAsync(RegistrarHarness.Register(), CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Refused, result.Outcome);
        Assert.Equal(RegistrarRefusalReason.AccessDenied, result.Reason);
    }

    /// <summary>
    /// A registration whose connection failed after the contact was stored finds that contact again on the retry, so
    /// repeats do not pile up unused contacts. The failure is a typed transport fault, not the connection's own error.
    /// </summary>
    [Fact]
    public async Task Register_RetriedAfterAFailedPurchaseCall_ReusesTheStoredContact()
    {
        var failed = false;
        Harness.Fake.Interceptor = request =>
        {
            if (request.Path != RegisterPath || failed)
            {
                return null;
            }

            failed = true;
            throw new HttpRequestException("connection lost");
        };

        var failure = await Assert.ThrowsAsync<ResellerClubApiException>(
            () => Harness.Plugin.RegisterAsync(RegistrarHarness.Register(), CancellationToken.None));
        var retry = await Harness.Plugin.RegisterAsync(RegistrarHarness.Register(), CancellationToken.None);

        Assert.Equal(ResellerClubApiFault.Transport, failure.Fault);
        Assert.Equal(PanelOperationOutcome.Succeeded, retry.Outcome);
        Assert.Equal(1, Harness.Fake.ContactCount);
        Assert.Equal(1, Harness.Fake.CustomerCount);
        Assert.Equal(1, Harness.Fake.RegisterCalls);
    }

    /// <summary>A server error leaves the outcome unknown, so it throws and the host retries.</summary>
    [Fact]
    public async Task Register_WhenTheServerFails_Throws()
    {
        Harness.Fake.Intercept(RegisterPath, HttpStatusCode.BadGateway, "<html>bad gateway</html>");

        var failure = await Assert.ThrowsAsync<ResellerClubApiException>(
            () => Harness.Plugin.RegisterAsync(RegistrarHarness.Register(), CancellationToken.None));

        Assert.Equal(ResellerClubApiFault.ServerError, failure.Fault);
        Assert.DoesNotContain(FakeResellerClub.ApiKey, failure.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("bad gateway", failure.Message, StringComparison.Ordinal);
    }

    /// <summary>A cancelled call throws instead of answering.</summary>
    [Fact]
    public async Task Register_WhenCancelled_Throws()
    {
        using var source = new CancellationTokenSource();
        await source.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => Harness.Plugin.RegisterAsync(RegistrarHarness.Register(), source.Token));
    }

    /// <summary>
    /// An account without a key refuses with access denied and sends nothing, so it can never answer a success it did
    /// not get.
    /// </summary>
    [Fact]
    public async Task Register_WithoutAnApiKey_IsRefusedWithoutACall()
    {
        var context = RegistrarHarness.Register() with { Connection = RegistrarHarness.Connection(apiKey: null) };

        var result = await Harness.Plugin.RegisterAsync(context, CancellationToken.None);

        Assert.Equal(RegistrarRefusalReason.AccessDenied, result.Reason);
        Assert.Empty(Harness.Fake.Requests);
        Assert.Equal(0, Harness.Transport.ClientsCreated);
    }

    /// <summary>Credentials the registrar rejects (HTTP 401) are a refusal with access denied.</summary>
    [Fact]
    public async Task Register_WithAWrongKey_IsRefusedWithAccessDenied()
    {
        var wrongKey = RegistrarHarness.Connection(apiKey: "wrong-key-0000");
        var context = RegistrarHarness.Register() with { Connection = wrongKey };

        var result = await Harness.Plugin.RegisterAsync(context, CancellationToken.None);

        Assert.Equal(RegistrarRefusalReason.AccessDenied, result.Reason);
        Assert.Equal(0, Harness.Fake.RegisterCalls);
    }

    /// <summary>A transfer with the right code starts an order that is not finished yet.</summary>
    [Fact]
    public async Task Transfer_WithTheRightCode_StartsAnUnfinishedOrder()
    {
        Harness.Fake.AddExternalDomain("moved.example.test", "Sample-Auth-9001");
        var context = new RegistrarTransferContext(
            RegistrarHarness.Connection(),
            "moved.example.test",
            "Sample-Auth-9001",
            false,
            FakeResellerClub.SampleContact());

        var result = await Harness.Plugin.TransferAsync(context, CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Succeeded, result.Outcome);
        Assert.True(result.Value?.RequiresPolling);
        Assert.Null(result.Value?.ExpiresAt);
        Assert.Equal(1000m - FakeResellerClub.PricePerYear, Harness.Fake.Balance);
    }

    /// <summary>
    /// A rejected code is reported in a sentence the plugin does not know, so the transfer is refused with
    /// <see cref="RegistrarRefusalReason.Other"/>, and the code appears in no result, no log line and no address.
    /// </summary>
    [Fact]
    public async Task Transfer_WithAWrongCode_IsRefusedAndTheCodeIsNotReported()
    {
        Harness.Fake.AddExternalDomain("moved.example.test", "Sample-Auth-9001");
        var context = new RegistrarTransferContext(
            RegistrarHarness.Connection(),
            "moved.example.test",
            "Wrong-Auth-0000",
            false,
            FakeResellerClub.SampleContact());

        var result = await Harness.Plugin.TransferAsync(context, CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Refused, result.Outcome);
        Assert.Equal(RegistrarRefusalReason.Other, result.Reason);
        Assert.DoesNotContain("Wrong-Auth-0000", result.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain(Harness.Log.Lines, line => line.Contains("Wrong-Auth-0000", StringComparison.Ordinal));
        Assert.DoesNotContain(
            Harness.Fake.Requests,
            request => request.Address.ToString().Contains("Wrong-Auth-0000", StringComparison.Ordinal));
        RegistrarContract.AssertHidesSecrets(context, "Wrong-Auth-0000", FakeResellerClub.ApiKey);
    }

    /// <summary>An empty code is refused as invalid without a call.</summary>
    [Fact]
    public async Task Transfer_WithoutACode_IsRefused()
    {
        var context = new RegistrarTransferContext(
            RegistrarHarness.Connection(),
            "moved.example.test",
            " ",
            false,
            FakeResellerClub.SampleContact());

        var result = await Harness.Plugin.TransferAsync(context, CancellationToken.None);

        Assert.Equal(RegistrarRefusalReason.EppCodeInvalid, result.Reason);
        Assert.Equal(0, Harness.Fake.TransferCalls);
    }

    /// <summary>
    /// The check on a pending order keeps asking until the registrar finishes it, then answers the expiry.
    /// </summary>
    [Fact]
    public async Task CheckDomainActive_FollowsAPendingTransferToItsEnd()
    {
        Harness.Fake.AddExternalDomain("moved.example.test", "Sample-Auth-9001");
        await Harness.Plugin.TransferAsync(
            new RegistrarTransferContext(
                RegistrarHarness.Connection(),
                "moved.example.test",
                "Sample-Auth-9001",
                false,
                FakeResellerClub.SampleContact()),
            CancellationToken.None);
        var domain = Harness.Fake.Find("moved.example.test");
        Assert.NotNull(domain);

        var pending = await Harness.Plugin.CheckDomainActiveAsync(
            RegistrarHarness.DomainContext(domain),
            CancellationToken.None);
        domain.Status = FakeDomain.ActiveStatus;
        domain.ExpiresAt = FakeResellerClub.Now.AddYears(1);
        var done = await Harness.Plugin.CheckDomainActiveAsync(
            RegistrarHarness.DomainContext(domain),
            CancellationToken.None);

        Assert.True(pending.Value?.RequiresPolling);
        Assert.False(done.Value?.RequiresPolling);
        Assert.Equal(domain.ExpiresAt, done.Value?.ExpiresAt);
    }

    /// <summary>
    /// A renewal whose expiry the registrar already has at or past the wanted one is not applied again.
    /// </summary>
    [Fact]
    public async Task Renew_WhenTheRegistrarIsAlreadyAhead_IsAlreadyApplied()
    {
        var domain = Harness.Fake.AddDomain("held.example.test", FakeResellerClub.Now.AddYears(2));
        var context = new RegistrarRenewContext(
            RegistrarHarness.Connection(),
            RegistrarHarness.Domain(domain),
            1,
            FakeResellerClub.Now.AddYears(1));

        var result = await Harness.Plugin.RenewAsync(context, CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.AlreadyApplied, result.Outcome);
        Assert.Equal(0, Harness.Fake.RenewCalls);
        Assert.Equal(1000m, Harness.Fake.Balance);
    }

    /// <summary>
    /// A renewal names the registrar's own expiry, which is how the registrar itself refuses a second renewal.
    /// </summary>
    [Fact]
    public async Task Renew_SendsTheRegistrarsOwnExpiry()
    {
        var domain = Harness.Fake.AddDomain("held.example.test", FakeResellerClub.Now.AddMonths(3));
        var expiry = domain.ExpiresAt?.ToUnixTimeSeconds().ToString(System.Globalization.CultureInfo.InvariantCulture);

        await Harness.Plugin.RenewAsync(
            new RegistrarRenewContext(RegistrarHarness.Connection(), RegistrarHarness.Domain(domain), 1, null),
            CancellationToken.None);

        Assert.Equal(
            expiry,
            Harness.Fake.Requests.Single(request => request.Path == "domains/renew.json").Field("exp-date"));
    }

    /// <summary>A renewal with too little balance is an unknown sentence: it is refused and the expiry stays.</summary>
    [Fact]
    public async Task Renew_WithTooLittleBalance_IsRefused()
    {
        var domain = Harness.Fake.AddDomain("held.example.test", FakeResellerClub.Now.AddMonths(3));
        var expiry = domain.ExpiresAt;
        Harness.Fake.Balance = 1m;

        var result = await Harness.Plugin.RenewAsync(
            new RegistrarRenewContext(RegistrarHarness.Connection(), RegistrarHarness.Domain(domain), 1, expiry),
            CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Refused, result.Outcome);
        Assert.Equal(RegistrarRefusalReason.Other, result.Reason);
        Assert.Equal(expiry, domain.ExpiresAt);
    }

    /// <summary>
    /// An order that has no expiry yet cannot be renewed: the plugin throws a typed fault instead of guessing.
    /// </summary>
    [Fact]
    public async Task Renew_WithoutAnExpiry_ThrowsAStateNotReportedFault()
    {
        var domain = Harness.Fake.AddDomain("held.example.test", null);

        var failure = await Assert.ThrowsAsync<ResellerClubApiException>(
            () => Harness.Plugin.RenewAsync(
                new RegistrarRenewContext(RegistrarHarness.Connection(), RegistrarHarness.Domain(domain), 1, null),
                CancellationToken.None));

        Assert.Equal(ResellerClubApiFault.StateNotReported, failure.Fault);
        Assert.Equal(0, Harness.Fake.RenewCalls);
    }

    /// <summary>
    /// The renewal passes the automatic renewal setting the order read shows, whatever it is, and leaves it as it was.
    /// </summary>
    /// <param name="autoRenew">The setting the order has.</param>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Renew_SendsTheOrdersOwnAutoRenewSetting(bool autoRenew)
    {
        var domain = Harness.Fake.AddDomain("held.example.test", FakeResellerClub.Now.AddMonths(3));
        domain.Recurring = autoRenew;

        await Harness.Plugin.RenewAsync(
            new RegistrarRenewContext(RegistrarHarness.Connection(), RegistrarHarness.Domain(domain), 1, null),
            CancellationToken.None);

        var sent = Harness.Fake.Requests.Single(request => request.Path == "domains/renew.json");
        Assert.Equal(autoRenew ? "true" : "false", sent.Field("auto-renew"));
        Assert.Equal(autoRenew, domain.Recurring);
        Assert.Equal(1, Harness.Fake.RenewCalls);
    }

    /// <summary>
    /// An order that does not report its automatic renewal setting cannot be renewed without changing it by guess, so
    /// the plugin throws before it buys anything.
    /// </summary>
    [Fact]
    public async Task Renew_WhenTheAutoRenewSettingIsNotReported_ThrowsAStateNotReportedFault()
    {
        var domain = Harness.Fake.AddDomain("held.example.test", FakeResellerClub.Now.AddMonths(3));
        Harness.Fake.Intercept(
            "domains/details.json",
            HttpStatusCode.OK,
            $$"""
            {"orderid":"{{domain.OrderId}}","domainname":"{{domain.Name}}",
            "currentstatus":"Active","endtime":"1800000000"}
            """);

        var failure = await Assert.ThrowsAsync<ResellerClubApiException>(
            () => Harness.Plugin.RenewAsync(
                new RegistrarRenewContext(RegistrarHarness.Connection(), RegistrarHarness.Domain(domain), 1, null),
                CancellationToken.None));

        Assert.Equal(ResellerClubApiFault.StateNotReported, failure.Fault);
        Assert.Equal(0, Harness.Fake.Count("domains/renew.json"));
    }

    /// <summary>
    /// A renewal the registrar accepts but whose expiry does not move is not reported as done: the plugin throws a
    /// typed fault so the host looks again.
    /// </summary>
    [Fact]
    public async Task Renew_WhenTheExpiryDoesNotMove_ThrowsARenewalNotVisibleFault()
    {
        var domain = Harness.Fake.AddDomain("held.example.test", FakeResellerClub.Now.AddMonths(3));
        Harness.Fake.Intercept("domains/renew.json", HttpStatusCode.OK, """{"status":"Success"}""");

        var failure = await Assert.ThrowsAsync<ResellerClubApiException>(
            () => Harness.Plugin.RenewAsync(
                new RegistrarRenewContext(RegistrarHarness.Connection(), RegistrarHarness.Domain(domain), 1, null),
                CancellationToken.None));

        Assert.Equal(ResellerClubApiFault.RenewalNotVisible, failure.Fault);
    }

    /// <summary>A host reference that points at another order id is not the domain the account holds.</summary>
    [Fact]
    public async Task Renew_WithAStaleReference_IsNotFound()
    {
        var domain = Harness.Fake.AddDomain("held.example.test", FakeResellerClub.Now.AddMonths(3));
        var context = new RegistrarRenewContext(
            RegistrarHarness.Connection(),
            new RegistrarDomain(domain.Name, "1"),
            1,
            null);

        var result = await Harness.Plugin.RenewAsync(context, CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.NotFound, result.Outcome);
    }

    /// <summary>
    /// The availability check answers free and taken, and refuses a top level domain the registrar does not sell with
    /// <see cref="RegistrarRefusalReason.Other"/>, because the registrar words that in a sentence the plugin does not know.
    /// </summary>
    [Fact]
    public async Task CheckAvailability_AnswersFreeAndTaken_AndRefusesAnUnsupportedTld()
    {
        Harness.Fake.TakenElsewhere.Add("taken.example.test");
        Harness.Fake.UnsupportedTlds.Add("nope");
        var connection = RegistrarHarness.Connection();

        var free = await Harness.Plugin.CheckAvailabilityAsync(
            new RegistrarAvailabilityContext(connection, "free.example.test"),
            CancellationToken.None);
        var taken = await Harness.Plugin.CheckAvailabilityAsync(
            new RegistrarAvailabilityContext(connection, "taken.example.test"),
            CancellationToken.None);

        Assert.True(free.Value?.IsAvailable);
        Assert.False(taken.Value?.IsAvailable);
        var unsupported = await Harness.Plugin.CheckAvailabilityAsync(
            new RegistrarAvailabilityContext(connection, "free.nope"),
            CancellationToken.None);
        Assert.Equal(PanelOperationOutcome.Refused, unsupported.Outcome);
        Assert.Equal(RegistrarRefusalReason.Other, unsupported.Reason);
    }

    /// <summary>
    /// The connection test answers an outcome for credentials that are missing, wrong or unreachable, and never throws.
    /// </summary>
    [Fact]
    public async Task TestConnection_AnswersAnOutcomeForEveryFailure()
    {
        var missing = await Harness.Plugin.TestConnectionAsync(
            new RegistrarTestConnectionContext(RegistrarHarness.Connection(accountName: null)),
            CancellationToken.None);
        var wrong = await Harness.Plugin.TestConnectionAsync(
            new RegistrarTestConnectionContext(RegistrarHarness.Connection(apiKey: "wrong-key-0000")),
            CancellationToken.None);
        Harness.Fake.Interceptor = _ => throw new HttpRequestException("connection refused");
        var down = await RegistrarContract.AssertTestConnectionAnswersAsync(
            Harness.Plugin,
            new RegistrarTestConnectionContext(RegistrarHarness.Connection()),
            CancellationToken.None);

        Assert.Equal(PanelConnectionOutcome.NotConfigured, missing.Outcome);
        Assert.Equal(PanelConnectionOutcome.AuthenticationFailed, wrong.Outcome);
        Assert.Equal(PanelConnectionOutcome.Unreachable, down.Outcome);
        Assert.DoesNotContain(Harness.Log.Lines, line => line.Contains("connection refused", StringComparison.Ordinal));
    }

    /// <summary>
    /// The connection test counts with a page of 10 rows, the fewest the order search accepts, and reads the total of
    /// the answer, not the rows on the page.
    /// </summary>
    [Fact]
    public async Task TestConnection_CountsWithTheSmallestPageTheApiAccepts()
    {
        for (var index = 0; index < 12; index++)
        {
            Harness.Fake.AddDomain($"count{index}.example.test", FakeResellerClub.Now.AddYears(1));
        }

        var result = await Harness.Plugin.TestConnectionAsync(
            new RegistrarTestConnectionContext(RegistrarHarness.Connection()),
            CancellationToken.None);

        var sent = Harness.Fake.Requests.Single(request => request.Path == "domains/search.json");
        Assert.Equal("10", sent.Field("no-of-records"));
        Assert.Equal(12, result.AccountCount);
    }
    /// <summary>A registration with an administrative contact stores a second contact and sends its own id.</summary>
    [Fact]
    public async Task Register_WithAnAdministrativeContact_StoresASecondContactAndSendsItsId()
    {
        var admin = FakeResellerClub.SampleContact() with { FirstName = "Grace", Email = "admin@example.test" };
        var context = RegistrarHarness.Register() with { RoleContacts = new RegistrarRoleContacts(admin, null, null) };

        var result = await Harness.Plugin.RegisterAsync(context, CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Succeeded, result.Outcome);
        Assert.Equal(2, Harness.Fake.ContactCount);
        var sent = Harness.Fake.Requests.Single(request => request.Path == RegisterPath);
        Assert.NotEqual(sent.Field("reg-contact-id"), sent.Field("admin-contact-id"));
        Assert.Equal(sent.Field("reg-contact-id"), sent.Field("tech-contact-id"));
        Assert.Equal(sent.Field("reg-contact-id"), sent.Field("billing-contact-id"));
    }

    /// <summary>A registration without role contacts stores one contact and uses its id for every role.</summary>
    [Fact]
    public async Task Register_WithoutRoleContacts_UsesOneContactForEveryRole()
    {
        await Harness.Plugin.RegisterAsync(RegistrarHarness.Register(), CancellationToken.None);

        Assert.Equal(1, Harness.Fake.ContactCount);
        var sent = Harness.Fake.Requests.Single(request => request.Path == RegisterPath);
        var id = sent.Field("reg-contact-id");
        Assert.NotNull(id);
        Assert.Equal(id, sent.Field("admin-contact-id"));
        Assert.Equal(id, sent.Field("tech-contact-id"));
        Assert.Equal(id, sent.Field("billing-contact-id"));
    }

    /// <summary>A role contact equal to the registrant shares its stored contact.</summary>
    [Fact]
    public async Task Register_WithARoleContactEqualToTheRegistrant_StoresOneContact()
    {
        var context = RegistrarHarness.Register() with
        {
            RoleContacts = new RegistrarRoleContacts(null, FakeResellerClub.SampleContact(), null),
        };

        await Harness.Plugin.RegisterAsync(context, CancellationToken.None);

        Assert.Equal(1, Harness.Fake.ContactCount);
    }

    /// <summary>A role contact that cannot be stored refuses the registration before anything is stored.</summary>
    [Fact]
    public async Task Register_WithAnIncompleteRoleContact_IsRefusedBeforeAnythingIsStored()
    {
        var broken = FakeResellerClub.SampleContact() with { Country = "United States" };
        var context = RegistrarHarness.Register() with { RoleContacts = new RegistrarRoleContacts(null, broken, null) };

        var result = await Harness.Plugin.RegisterAsync(context, CancellationToken.None);

        Assert.Equal(RegistrarRefusalReason.ContactInvalid, result.Reason);
        Assert.Equal(0, Harness.Fake.CustomerCount);
        Assert.Equal(0, Harness.Fake.ContactCount);
        Assert.Equal(0, Harness.Fake.RegisterCalls);
    }

    /// <summary>
    /// A registration that carries registry specific attributes is refused, because the plugin cannot send them, and
    /// nothing is stored or bought.
    /// </summary>
    [Fact]
    public async Task Register_WithExtendedAttributes_IsRefusedAndNothingIsBought()
    {
        var context = RegistrarHarness.Register() with
        {
            ExtendedAttributes = new Dictionary<string, string> { ["purpose"] = "P1" },
        };

        var result = await Harness.Plugin.RegisterAsync(context, CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Refused, result.Outcome);
        Assert.Equal(RegistrarRefusalReason.Other, result.Reason);
        Assert.Equal(0, Harness.Fake.CustomerCount);
        Assert.Equal(0, Harness.Fake.ContactCount);
        Assert.Equal(0, Harness.Fake.RegisterCalls);
    }

    /// <summary>A transfer with a technical contact sends that contact's own id for the technical role only.</summary>
    [Fact]
    public async Task Transfer_WithATechnicalContact_SendsItsOwnId()
    {
        Harness.Fake.AddExternalDomain("moved.example.test", "Sample-Auth-9001");
        var technical = FakeResellerClub.SampleContact() with { FirstName = "Grace", Email = "tech@example.test" };
        var context = new RegistrarTransferContext(
            RegistrarHarness.Connection(),
            "moved.example.test",
            "Sample-Auth-9001",
            false,
            FakeResellerClub.SampleContact()) with
        {
            RoleContacts = new RegistrarRoleContacts(null, technical, null),
        };

        var result = await Harness.Plugin.TransferAsync(context, CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Succeeded, result.Outcome);
        Assert.Equal(2, Harness.Fake.ContactCount);
        var sent = Harness.Fake.Requests.Single(request => request.Path == "domains/transfer.json");
        Assert.NotEqual(sent.Field("reg-contact-id"), sent.Field("tech-contact-id"));
        Assert.Equal(sent.Field("reg-contact-id"), sent.Field("admin-contact-id"));
        Assert.Equal(sent.Field("reg-contact-id"), sent.Field("billing-contact-id"));
    }

    /// <summary>A transfer that carries registry specific attributes is refused and nothing is bought.</summary>
    [Fact]
    public async Task Transfer_WithExtendedAttributes_IsRefusedAndNothingIsBought()
    {
        Harness.Fake.AddExternalDomain("moved.example.test", "Sample-Auth-9001");
        var context = new RegistrarTransferContext(
            RegistrarHarness.Connection(),
            "moved.example.test",
            "Sample-Auth-9001",
            false,
            FakeResellerClub.SampleContact()) with
        {
            ExtendedAttributes = new Dictionary<string, string> { ["purpose"] = "P1" },
        };

        var result = await Harness.Plugin.TransferAsync(context, CancellationToken.None);

        Assert.Equal(RegistrarRefusalReason.Other, result.Reason);
        Assert.Equal(0, Harness.Fake.CustomerCount);
        Assert.Equal(0, Harness.Fake.TransferCalls);
    }

    /// <summary>
    /// The availability check says why a name cannot be registered: a taken name is registered, a name that is not a
    /// domain name is invalid, and a free name has no reason.
    /// </summary>
    [Fact]
    public async Task CheckAvailability_SaysWhyANameIsNotAvailable()
    {
        Harness.Fake.TakenElsewhere.Add("taken.example.test");
        Harness.Fake.AddDomain("ours.example.test", FakeResellerClub.Now.AddYears(1));
        var connection = RegistrarHarness.Connection();

        var free = await Harness.Plugin.CheckAvailabilityAsync(
            new RegistrarAvailabilityContext(connection, "free.example.test"),
            CancellationToken.None);
        var elsewhere = await Harness.Plugin.CheckAvailabilityAsync(
            new RegistrarAvailabilityContext(connection, "taken.example.test"),
            CancellationToken.None);
        var ours = await Harness.Plugin.CheckAvailabilityAsync(
            new RegistrarAvailabilityContext(connection, "ours.example.test"),
            CancellationToken.None);
        var invalid = await Harness.Plugin.CheckAvailabilityAsync(
            new RegistrarAvailabilityContext(connection, "not a name"),
            CancellationToken.None);

        Assert.Null(free.Value?.Reason);
        Assert.Equal(RegistrarAvailabilityReason.Registered, elsewhere.Value?.Reason);
        Assert.Equal(RegistrarAvailabilityReason.Registered, ours.Value?.Reason);
        Assert.Equal(RegistrarAvailabilityReason.InvalidName, invalid.Value?.Reason);
        Assert.False(invalid.Value?.IsAvailable);
    }

}
