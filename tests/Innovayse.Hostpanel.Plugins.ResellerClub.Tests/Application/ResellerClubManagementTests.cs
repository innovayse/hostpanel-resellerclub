using System.Net;
using Hostpanel.Sdk.Plugins.Enums;
using Hostpanel.Sdk.Plugins.Registrar;
using Innovayse.Hostpanel.Plugins.ResellerClub.Tests.Support;

namespace Innovayse.Hostpanel.Plugins.ResellerClub.Tests.Application;

/// <summary>
/// The operations on a domain the account holds: nameservers, switches, the authorization code, the contact and the DNS
/// records.
/// </summary>
public sealed class ResellerClubManagementTests
{
    /// <summary>Gets the harness the test runs on.</summary>
    private RegistrarHarness Harness { get; } = new();

    /// <summary>Adds a domain with a year left.</summary>
    /// <returns>The order.</returns>
    private FakeDomain Held()
    {
        return Harness.Fake.AddDomain("held.example.test", FakeResellerClub.Now.AddYears(1));
    }

    /// <summary>Builds a DNS record for the tests.</summary>
    /// <param name="type">The type.</param>
    /// <param name="host">The host.</param>
    /// <param name="value">The value.</param>
    /// <param name="priority">The priority, or <see langword="null"/>.</param>
    /// <returns>The record, without an id.</returns>
    private static RegistrarDnsRecord Record(
        RegistrarDnsRecordType type,
        string host,
        string value,
        int? priority = null)
    {
        return new RegistrarDnsRecord(null, type, host, value, 300, priority);
    }

    /// <summary>A list that is already the domain's, in other case, is applied already and sends no change.</summary>
    [Fact]
    public async Task SetNameservers_WithTheSameListInOtherCase_IsAlreadyApplied()
    {
        var domain = Held();
        domain.Nameservers = ["ns1.example.test", "ns2.example.test"];

        var result = await Harness.Plugin.SetNameserversAsync(
            new RegistrarNameserversContext(
                RegistrarHarness.Connection(),
                RegistrarHarness.Domain(domain),
                ["NS1.Example.Test.", "ns2.example.test"]),
            CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.AlreadyApplied, result.Outcome);
        Assert.Equal(0, Harness.Fake.Count("domains/modify-ns.json"));
    }

    /// <summary>A name that is not a host name, and an empty list, are refused as invalid nameservers.</summary>
    [Fact]
    public async Task SetNameservers_WithABadListOrNone_IsRefused()
    {
        var domain = Held();
        var connection = RegistrarHarness.Connection();

        var bad = await Harness.Plugin.SetNameserversAsync(
            new RegistrarNameserversContext(
                connection,
                RegistrarHarness.Domain(domain),
                ["ns1.example.test", "not a host"]),
            CancellationToken.None);
        var none = await Harness.Plugin.SetNameserversAsync(
            new RegistrarNameserversContext(connection, RegistrarHarness.Domain(domain), []),
            CancellationToken.None);

        Assert.Equal(RegistrarRefusalReason.NameserverInvalid, bad.Reason);
        Assert.Equal(RegistrarRefusalReason.NameserverInvalid, none.Reason);
        Assert.Equal(0, Harness.Fake.Count("domains/modify-ns.json"));
    }

    /// <summary>A reference that does not match the order the account holds under that name is not found.</summary>
    [Fact]
    public async Task SetAutoRenew_WithAStaleReference_IsNotFound()
    {
        var domain = Held();

        var result = await Harness.Plugin.SetAutoRenewAsync(
            new RegistrarFlagContext(RegistrarHarness.Connection(), new RegistrarDomain(domain.Name, "1"), true),
            CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.NotFound, result.Outcome);
    }

    /// <summary>A switch whose current state the registrar did not report throws instead of guessing.</summary>
    [Fact]
    public async Task SetAutoRenew_WhenTheStateIsNotReported_Throws()
    {
        var domain = Held();
        Harness.Fake.Interceptor = request => request.Path == "domains/details.json"
            ? FakeResellerClub.Reply(
                HttpStatusCode.OK,
                $$"""{"orderid":"{{domain.OrderId}}","domainname":"{{domain.Name}}","currentstatus":"Active"}""")
            : null;

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => Harness.Plugin.SetAutoRenewAsync(
                new RegistrarFlagContext(RegistrarHarness.Connection(), RegistrarHarness.Domain(domain), true),
                CancellationToken.None));
    }

    /// <summary>A details answer about another order than the one asked for is not used.</summary>
    [Fact]
    public async Task GetContact_WhenTheAnswerIsForAnotherOrder_Throws()
    {
        var domain = Held();
        Harness.Fake.Interceptor = request => request.Path == "domains/details.json"
            ? FakeResellerClub.Reply(
                HttpStatusCode.OK,
                """{"orderid":"1","domainname":"other.example.test","currentstatus":"Active"}""")
            : null;

        await Assert.ThrowsAnyAsync<Exception>(
            () => Harness.Plugin.GetContactAsync(RegistrarHarness.DomainContext(domain), CancellationToken.None));
    }

    /// <summary>The authorization code is read from the registrar and prints masked.</summary>
    [Fact]
    public async Task GetEppCode_ReturnsTheCodeAndHidesItWhenPrinted()
    {
        var domain = Held();

        var result = await Harness.Plugin.GetEppCodeAsync(
            RegistrarHarness.DomainContext(domain),
            CancellationToken.None);

        Assert.Equal(domain.Secret, result.Value?.Code);
        RegistrarContract.AssertHidesSecrets(result, domain.Secret);
    }

    /// <summary>A domain with no code to reveal answers not supported.</summary>
    [Fact]
    public async Task GetEppCode_WithoutACode_IsNotSupported()
    {
        var domain = Held();
        domain.Secret = string.Empty;

        var result = await Harness.Plugin.GetEppCodeAsync(
            RegistrarHarness.DomainContext(domain),
            CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.NotSupported, result.Outcome);
    }

    /// <summary>The registrant is read back in the host's shape, with the phone number in registry form.</summary>
    [Fact]
    public async Task GetContact_ReadsTheRegistrant()
    {
        var domain = Held();

        var result = await Harness.Plugin.GetContactAsync(
            RegistrarHarness.DomainContext(domain),
            CancellationToken.None);

        var contact = result.Value;
        Assert.NotNull(contact);
        Assert.Equal("Ada", contact.FirstName);
        Assert.Equal("Sample", contact.LastName);
        Assert.Equal("+1.5550100", contact.Phone);
        Assert.Equal("US", contact.Country);
        RegistrarContract.AssertHidesSecrets(result, "owner@example.test", "1 Example Street");
    }

    /// <summary>
    /// A contact change sends the name as one field, the country in capitals and the phone number split in two.
    /// </summary>
    [Fact]
    public async Task SetContact_SendsTheContactInRegistrarShape()
    {
        var domain = Held();
        var contact = FakeResellerClub.SampleContact() with
        {
            FirstName = "Grace",
            Country = "gb",
            Phone = "+44.2079460000",
            Organization = "Example Ltd",
        };

        var result = await Harness.Plugin.SetContactAsync(
            new RegistrarContactContext(RegistrarHarness.Connection(), RegistrarHarness.Domain(domain), contact),
            CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Succeeded, result.Outcome);
        var stored = Harness.Fake.ContactOf(domain.ContactId);
        Assert.NotNull(stored);
        Assert.Equal("Grace Sample", stored["name"]);
        Assert.Equal("GB", stored["country"]);
        Assert.Equal("44", stored["phone-cc"]);
        Assert.Equal("2079460000", stored["phone"]);
        Assert.Equal("Example Ltd", stored["company"]);
    }

    /// <summary>The contact the registrar already holds is applied already, and no contact is stored.</summary>
    [Fact]
    public async Task SetContact_WithTheCurrentContact_IsAlreadyApplied()
    {
        var domain = Held();
        var contacts = Harness.Fake.ContactCount;

        var result = await Harness.Plugin.SetContactAsync(
            new RegistrarContactContext(
                RegistrarHarness.Connection(),
                RegistrarHarness.Domain(domain),
                FakeResellerClub.SampleContact()),
            CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.AlreadyApplied, result.Outcome);
        Assert.Equal(contacts, Harness.Fake.ContactCount);
    }

    /// <summary>A contact without a country code is refused before anything is sent.</summary>
    [Fact]
    public async Task SetContact_WithAnIncompleteContact_IsRefused()
    {
        var domain = Held();

        var result = await Harness.Plugin.SetContactAsync(
            new RegistrarContactContext(
                RegistrarHarness.Connection(),
                RegistrarHarness.Domain(domain),
                FakeResellerClub.SampleContact() with { Country = "United States" }),
            CancellationToken.None);

        Assert.Equal(RegistrarRefusalReason.ContactInvalid, result.Reason);
        Assert.Empty(Harness.Fake.Requests);
    }

    /// <summary>
    /// The zone is read type by type and a record is listed with its host, value, time to live and priority.
    /// </summary>
    [Fact]
    public async Task GetDnsRecords_ListsEveryRecordOfEverySupportedType()
    {
        var domain = Held();
        domain.Zone.Add(new FakeDnsRecord("A", "@", "192.0.2.1", 300, null));
        domain.Zone.Add(new FakeDnsRecord("MX", "@", "mail.example.test", 600, 10));

        var result = await Harness.Plugin.GetDnsRecordsAsync(
            RegistrarHarness.DomainContext(domain),
            CancellationToken.None);

        var records = result.Value;
        Assert.NotNull(records);
        Assert.Equal(2, records.Count);
        Assert.Contains(
            records,
            record => record.Type == RegistrarDnsRecordType.Mx && record.Priority == 10 && record.Ttl == 600);
    }

    /// <summary>A mail record is added with its priority, and one without a priority is refused.</summary>
    [Fact]
    public async Task AddDnsRecord_Mx_NeedsAPriority()
    {
        var domain = Held();
        var connection = RegistrarHarness.Connection();

        var bad = await Harness.Plugin.AddDnsRecordAsync(
            new RegistrarDnsRecordContext(
                connection,
                RegistrarHarness.Domain(domain),
                Record(RegistrarDnsRecordType.Mx, "@", "mail.example.test")),
            CancellationToken.None);
        var good = await Harness.Plugin.AddDnsRecordAsync(
            new RegistrarDnsRecordContext(
                connection,
                RegistrarHarness.Domain(domain),
                Record(RegistrarDnsRecordType.Mx, "@", "mail.example.test", 10)),
            CancellationToken.None);

        Assert.Equal(RegistrarRefusalReason.DnsRecordInvalid, bad.Reason);
        Assert.Equal(PanelOperationOutcome.Succeeded, good.Outcome);
        Assert.Equal(10, Assert.Single(domain.Zone).Priority);
    }

    /// <summary>A service record cannot be written without inventing its weight and port, so it is refused.</summary>
    [Fact]
    public async Task AddDnsRecord_Srv_IsRefused()
    {
        var domain = Held();

        var result = await Harness.Plugin.AddDnsRecordAsync(
            new RegistrarDnsRecordContext(
                RegistrarHarness.Connection(),
                RegistrarHarness.Domain(domain),
                Record(RegistrarDnsRecordType.Srv, "_sip._tcp", "sip.example.test", 10)),
            CancellationToken.None);

        Assert.Equal(RegistrarRefusalReason.DnsRecordInvalid, result.Reason);
        Assert.Empty(domain.Zone);
    }

    /// <summary>
    /// A change of the time to live alone is not supported, because no call to do it in place is known.
    /// </summary>
    [Fact]
    public async Task UpdateDnsRecord_OfTheTimeToLiveOnly_IsNotSupported()
    {
        var domain = Held();
        domain.Zone.Add(new FakeDnsRecord("A", "@", "192.0.2.1", 300, null));
        var current = Record(RegistrarDnsRecordType.A, "@", "192.0.2.1");

        var result = await Harness.Plugin.UpdateDnsRecordAsync(
            new RegistrarDnsRecordUpdateContext(
                RegistrarHarness.Connection(),
                RegistrarHarness.Domain(domain),
                current,
                current with { Ttl = 900 }),
            CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.NotSupported, result.Outcome);
        Assert.Equal(300, Assert.Single(domain.Zone).Ttl);
    }

    /// <summary>A record that is in neither the old nor the new form is not found.</summary>
    [Fact]
    public async Task UpdateDnsRecord_OfAMissingRecord_IsNotFound()
    {
        var domain = Held();
        var current = Record(RegistrarDnsRecordType.A, "www", "192.0.2.1");

        var result = await Harness.Plugin.UpdateDnsRecordAsync(
            new RegistrarDnsRecordUpdateContext(
                RegistrarHarness.Connection(),
                RegistrarHarness.Domain(domain),
                current,
                current with { Value = "192.0.2.9" }),
            CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.NotFound, result.Outcome);
    }

    /// <summary>
    /// The operations ResellerClub has no reliable call for answer not supported without any request, and the optional
    /// interfaces are not implemented.
    /// </summary>
    [Fact]
    public async Task UnavailableOperations_AreNotSupportedAndNotFaked()
    {
        var domain = Held();
        var requests = Harness.Fake.Requests.Count;

        var cancel = await Harness.Plugin.CancelTransferAsync(
            RegistrarHarness.DomainContext(domain),
            CancellationToken.None);
        var pricing = await Harness.Plugin.GetTldPricingAsync(
            new RegistrarPricingContext(RegistrarHarness.Connection()),
            CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.NotSupported, cancel.Outcome);
        Assert.Equal(PanelOperationOutcome.NotSupported, pricing.Outcome);
        Assert.Equal(requests, Harness.Fake.Requests.Count);
        Assert.IsNotAssignableFrom<IRegistrarEmailForwardingPlugin>(Harness.Plugin);
        Assert.IsNotAssignableFrom<IRegistrarWhoisPlugin>(Harness.Plugin);
        Assert.IsNotAssignableFrom<IRegistrarDnsManagementPlugin>(Harness.Plugin);
    }

    /// <summary>
    /// No log line of a whole flow holds the API key, the reseller id, the authorization code or a contact detail.
    /// </summary>
    [Fact]
    public async Task Logs_NeverHoldASecret()
    {
        var domain = Held();
        await Harness.Plugin.RegisterAsync(RegistrarHarness.Register(), CancellationToken.None);
        await Harness.Plugin.GetEppCodeAsync(RegistrarHarness.DomainContext(domain), CancellationToken.None);
        await Harness.Plugin.RenewAsync(
            new RegistrarRenewContext(RegistrarHarness.Connection(), RegistrarHarness.Domain(domain), 1, null),
            CancellationToken.None);
        Harness.Fake.Balance = 0m;
        await Harness.Plugin.RenewAsync(
            new RegistrarRenewContext(RegistrarHarness.Connection(), RegistrarHarness.Domain(domain), 1, null),
            CancellationToken.None);

        var secrets = new[]
        {
            FakeResellerClub.ApiKey,
            FakeResellerClub.UserId,
            domain.Secret,
            "owner@example.test",
            "1 Example Street",
        };
        Assert.NotEmpty(Harness.Log.Lines);
        Assert.All(
            Harness.Log.Lines,
            line => Assert.All(secrets, secret => Assert.DoesNotContain(secret, line, StringComparison.Ordinal)));
        RegistrarContract.AssertHidesSecrets(
            RegistrarHarness.Connection(),
            FakeResellerClub.ApiKey,
            FakeResellerClub.UserId);
    }
}
