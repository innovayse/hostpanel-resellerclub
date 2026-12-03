using System.Net;
using Hostpanel.Sdk.Plugins.Enums;
using Hostpanel.Sdk.Plugins.Registrar;
using Innovayse.Hostpanel.Plugins.ResellerClub.Domain;
using Innovayse.Hostpanel.Plugins.ResellerClub.Domain.Enums;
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

    /// <summary>A switch whose current state the registrar did not report throws a typed fault, not a guess.</summary>
    [Fact]
    public async Task SetAutoRenew_WhenTheStateIsNotReported_ThrowsAStateNotReportedFault()
    {
        var domain = Held();
        Harness.Fake.Intercept(
            "domains/details.json",
            HttpStatusCode.OK,
            $$"""{"orderid":"{{domain.OrderId}}","domainname":"{{domain.Name}}","currentstatus":"Active"}""");

        var failure = await Assert.ThrowsAsync<ResellerClubApiException>(
            () => Harness.Plugin.SetAutoRenewAsync(
                new RegistrarFlagContext(RegistrarHarness.Connection(), RegistrarHarness.Domain(domain), true),
                CancellationToken.None));

        Assert.Equal(ResellerClubApiFault.StateNotReported, failure.Fault);
    }

    /// <summary>A details answer about another order than the one asked for is not used.</summary>
    [Fact]
    public async Task GetContact_WhenTheAnswerIsForAnotherOrder_Throws()
    {
        var domain = Held();
        Harness.Fake.Intercept(
            "domains/details.json",
            HttpStatusCode.OK,
            """{"orderid":"1","domainname":"other.example.test","currentstatus":"Active"}""");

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

    /// <summary>
    /// A held domain whose code the registrar does not reveal is an unknown state, so the plugin throws a typed fault:
    /// not supported is for a registrar that never reveals a code.
    /// </summary>
    [Fact]
    public async Task GetEppCode_WithoutACode_ThrowsAStateNotReportedFault()
    {
        var domain = Held();
        domain.Secret = string.Empty;

        var failure = await Assert.ThrowsAsync<ResellerClubApiException>(
            () => Harness.Plugin.GetEppCodeAsync(RegistrarHarness.DomainContext(domain), CancellationToken.None));

        Assert.Equal(ResellerClubApiFault.StateNotReported, failure.Fault);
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

    /// <summary>
    /// A change replaces every role and only the registrant can be read back, so even the contact the registrar holds
    /// as the registrant is sent, and never answered as applied already.
    /// </summary>
    [Fact]
    public async Task SetContact_WithTheCurrentContact_IsStillSent()
    {
        var domain = Held();

        var result = await Harness.Plugin.SetContactAsync(
            new RegistrarContactContext(
                RegistrarHarness.Connection(),
                RegistrarHarness.Domain(domain),
                FakeResellerClub.SampleContact()),
            CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Succeeded, result.Outcome);
        Assert.Equal(1, Harness.Fake.Count("domains/modify-contact.json"));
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
    /// A change of the time to live alone is made in place with the registrar's own change call, and it is made once.
    /// </summary>
    [Fact]
    public async Task UpdateDnsRecord_OfTheTimeToLiveOnly_ChangesTheRecordInPlace()
    {
        var domain = Held();
        domain.Zone.Add(new FakeDnsRecord("A", "@", "192.0.2.1", 300, null));
        var current = Record(RegistrarDnsRecordType.A, "@", "192.0.2.1");
        var context = new RegistrarDnsRecordUpdateContext(
            RegistrarHarness.Connection(),
            RegistrarHarness.Domain(domain),
            current,
            current with { Ttl = 900 });

        var first = await Harness.Plugin.UpdateDnsRecordAsync(context, CancellationToken.None);
        var repeat = await Harness.Plugin.UpdateDnsRecordAsync(context, CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Succeeded, first.Outcome);
        Assert.Equal(PanelOperationOutcome.AlreadyApplied, repeat.Outcome);
        Assert.Equal(900, Assert.Single(domain.Zone).Ttl);
        Assert.Equal(1, Harness.Fake.Count("dns/manage/update-ipv4-record.json"));
        Assert.Equal(0, Harness.Fake.Count("dns/manage/add-ipv4-record.json"));
        Assert.Equal(0, Harness.Fake.Count("dns/manage/delete-ipv4-record.json"));
    }

    /// <summary>The priority of a mail record is changed in place too, and the time to live is kept.</summary>
    [Fact]
    public async Task UpdateDnsRecord_OfThePriorityOnly_ChangesTheRecordInPlace()
    {
        var domain = Held();
        domain.Zone.Add(new FakeDnsRecord("MX", "@", "mail.example.test", 600, 10));
        var current = Record(RegistrarDnsRecordType.Mx, "@", "mail.example.test", 10);

        var result = await Harness.Plugin.UpdateDnsRecordAsync(
            new RegistrarDnsRecordUpdateContext(
                RegistrarHarness.Connection(),
                RegistrarHarness.Domain(domain),
                current,
                current with { Ttl = 600, Priority = 20 }),
            CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Succeeded, result.Outcome);
        var stored = Assert.Single(domain.Zone);
        Assert.Equal(20, stored.Priority);
        Assert.Equal(600, stored.Ttl);
    }

    /// <summary>A record that already has the wanted time to live is applied already, with no change call.</summary>
    [Fact]
    public async Task UpdateDnsRecord_WithTheWantedTimeToLive_IsAlreadyApplied()
    {
        var domain = Held();
        domain.Zone.Add(new FakeDnsRecord("A", "@", "192.0.2.1", 900, null));
        var current = Record(RegistrarDnsRecordType.A, "@", "192.0.2.1");

        var result = await Harness.Plugin.UpdateDnsRecordAsync(
            new RegistrarDnsRecordUpdateContext(
                RegistrarHarness.Connection(),
                RegistrarHarness.Domain(domain),
                current,
                current with { Ttl = 900 }),
            CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.AlreadyApplied, result.Outcome);
        Assert.Equal(0, Harness.Fake.Count("dns/manage/update-ipv4-record.json"));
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
    /// A suspended order and a domain in the redemption period exist but cannot be used, so every read and change is
    /// refused as other, and a registration of the same name is refused too and buys nothing.
    /// </summary>
    /// <param name="status">The status the order has.</param>
    [Theory]
    [InlineData("Suspended")]
    [InlineData("Pending Delete Restorable")]
    public async Task OrdersOutOfService_AreRefusedAsOther(string status)
    {
        var domain = Held();
        domain.Status = status;

        var epp = await Harness.Plugin.GetEppCodeAsync(RegistrarHarness.DomainContext(domain), CancellationToken.None);
        var lockChange = await Harness.Plugin.SetRegistrarLockAsync(
            new RegistrarFlagContext(RegistrarHarness.Connection(), RegistrarHarness.Domain(domain), false),
            CancellationToken.None);
        var register = await Harness.Plugin.RegisterAsync(
            RegistrarHarness.Register(domain.Name),
            CancellationToken.None);

        Assert.Equal(RegistrarRefusalReason.Other, epp.Reason);
        Assert.Equal(RegistrarRefusalReason.Other, lockChange.Reason);
        Assert.Equal(RegistrarRefusalReason.Other, register.Reason);
        Assert.Equal(0, Harness.Fake.Count("domains/disable-theft-protection.json"));
        Assert.Equal(0, Harness.Fake.RegisterCalls);
    }

    /// <summary>A deleted or archived order is a domain the account no longer holds, so it is not found.</summary>
    /// <param name="status">The status the order has.</param>
    [Theory]
    [InlineData("Deleted")]
    [InlineData("Archived")]
    public async Task OrdersThatAreGone_AreNotFound(string status)
    {
        var domain = Held();
        domain.Status = status;

        var epp = await Harness.Plugin.GetEppCodeAsync(RegistrarHarness.DomainContext(domain), CancellationToken.None);
        var check = await Harness.Plugin.CheckDomainActiveAsync(
            RegistrarHarness.DomainContext(domain),
            CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.NotFound, epp.Outcome);
        Assert.Equal(PanelOperationOutcome.NotFound, check.Outcome);
    }

    /// <summary>A status the knowledge base does not list is an unknown state, so the plugin throws a fault.</summary>
    [Fact]
    public async Task Orders_WithAnUnlistedStatus_ThrowAnUnknownOrderStatusFault()
    {
        var domain = Held();
        domain.Status = "Frozen";

        var failure = await Assert.ThrowsAsync<ResellerClubApiException>(
            () => Harness.Plugin.CheckDomainActiveAsync(
                RegistrarHarness.DomainContext(domain),
                CancellationToken.None));

        Assert.Equal(ResellerClubApiFault.UnknownOrderStatus, failure.Fault);
    }

    /// <summary>A cancel of a transfer whose order is suspended is refused as other and sends nothing.</summary>
    [Fact]
    public async Task CancelTransfer_OfASuspendedOrder_IsRefusedAsOther()
    {
        var pending = await PendingTransferAsync();
        pending.Status = "Suspended";

        var result = await Harness.Plugin.CancelTransferAsync(
            RegistrarHarness.DomainContext(pending),
            CancellationToken.None);

        Assert.Equal(RegistrarRefusalReason.Other, result.Reason);
        Assert.Equal(0, Harness.Fake.Count("domains/cancel-transfer.json"));
    }

    /// <summary>Starts a transfer in that stays unfinished.</summary>
    /// <returns>The unfinished order.</returns>
    private async Task<FakeDomain> PendingTransferAsync()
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
        var pending = Harness.Fake.Find("moved.example.test");
        Assert.NotNull(pending);
        return pending;
    }

    /// <summary>An incoming transfer that awaits approval is cancelled at the registrar.</summary>
    [Fact]
    public async Task CancelTransfer_OfAPendingTransfer_CancelsIt()
    {
        var pending = await PendingTransferAsync();

        var result = await Harness.Plugin.CancelTransferAsync(
            RegistrarHarness.DomainContext(pending),
            CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Succeeded, result.Outcome);
        Assert.Equal(FakeDomain.DeletedStatus, pending.Status);
        Assert.Equal(1, Harness.Fake.Count("domains/cancel-transfer.json"));
    }

    /// <summary>
    /// A repeated cancel of a transfer whose order is still listed as deleted is applied already and sends nothing.
    /// </summary>
    [Fact]
    public async Task CancelTransfer_Repeated_WhenTheOrderStaysListed_IsAlreadyApplied()
    {
        var pending = await PendingTransferAsync();
        var context = RegistrarHarness.DomainContext(pending);
        await Harness.Plugin.CancelTransferAsync(context, CancellationToken.None);

        var repeat = await Harness.Plugin.CancelTransferAsync(context, CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.AlreadyApplied, repeat.Outcome);
        Assert.Equal(1, Harness.Fake.Count("domains/cancel-transfer.json"));
    }

    /// <summary>
    /// A registrar that removes the order of a cancelled transfer leaves nothing to tell a repeat from a transfer that
    /// never existed, so the repeat is answered not found.
    /// </summary>
    [Fact]
    public async Task CancelTransfer_Repeated_WhenTheOrderIsRemoved_IsNotFound()
    {
        Harness.Fake.CancelRemovesOrder = true;
        var pending = await PendingTransferAsync();
        var context = RegistrarHarness.DomainContext(pending);
        var first = await Harness.Plugin.CancelTransferAsync(context, CancellationToken.None);

        var repeat = await Harness.Plugin.CancelTransferAsync(context, CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Succeeded, first.Outcome);
        Assert.Equal(PanelOperationOutcome.NotFound, repeat.Outcome);
        Assert.Equal(1, Harness.Fake.Count("domains/cancel-transfer.json"));
    }

    /// <summary>A finished domain is no transfer to cancel, so nothing is sent to cancel it.</summary>
    [Fact]
    public async Task CancelTransfer_OfAFinishedDomain_IsRefused()
    {
        var domain = Held();

        var result = await Harness.Plugin.CancelTransferAsync(
            RegistrarHarness.DomainContext(domain),
            CancellationToken.None);

        Assert.Equal(RegistrarRefusalReason.TransferNotAllowed, result.Reason);
        Assert.Equal(0, Harness.Fake.Count("domains/cancel-transfer.json"));
        Assert.NotNull(Harness.Fake.Find(domain.Name));
    }

    /// <summary>
    /// The price list gives one entry per top level domain, with the reseller's cost in the currency it pays in.
    /// </summary>
    [Fact]
    public async Task GetTldPricing_ListsEveryTopLevelDomainWithItsCosts()
    {
        var result = await Harness.Plugin.GetTldPricingAsync(
            new RegistrarPricingContext(RegistrarHarness.Connection()),
            CancellationToken.None);

        var pricing = result.Value;
        Assert.NotNull(pricing);
        Assert.Equal(new[] { "com", "net", "org" }, pricing.Select(entry => entry.Tld).ToArray());
        Assert.All(pricing, entry => Assert.Equal(FakeResellerClub.CurrencyCode, entry.Currency));
        var com = pricing[0];
        Assert.Equal(9.50m, com.Register[1]);
        Assert.Equal(19m, com.Register[2]);
        Assert.Equal(21m, com.Renew[2]);
        Assert.Equal(9m, com.Transfer[1]);
        Assert.Empty(pricing[2].Transfer);
    }

    /// <summary>An account that is not usable gets no price list and nothing is sent.</summary>
    [Fact]
    public async Task GetTldPricing_WithoutAnApiKey_IsRefusedWithoutACall()
    {
        var result = await Harness.Plugin.GetTldPricingAsync(
            new RegistrarPricingContext(RegistrarHarness.Connection(apiKey: null)),
            CancellationToken.None);

        Assert.Equal(RegistrarRefusalReason.AccessDenied, result.Reason);
        Assert.Empty(Harness.Fake.Requests);
    }

    /// <summary>The optional interfaces ResellerClub has no API for are not implemented and not faked.</summary>
    [Fact]
    public void OptionalInterfaces_WithoutAnApi_AreNotImplemented()
    {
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
        var refused = await Harness.Plugin.RenewAsync(
            new RegistrarRenewContext(RegistrarHarness.Connection(), RegistrarHarness.Domain(domain), 1, null),
            CancellationToken.None);
        Assert.Equal(RegistrarRefusalReason.Other, refused.Reason);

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
    /// <summary>
    /// A contact change with role contacts points each role at its own stored contact, and the registrant at the
    /// registrant's.
    /// </summary>
    [Fact]
    public async Task SetContact_WithRoleContacts_SendsAnIdPerRole()
    {
        var domain = Held();
        var billing = FakeResellerClub.SampleContact() with { FirstName = "Grace", Email = "billing@example.test" };
        var context = new RegistrarContactContext(
            RegistrarHarness.Connection(),
            RegistrarHarness.Domain(domain),
            FakeResellerClub.SampleContact()) with
        {
            RoleContacts = new RegistrarRoleContacts(null, null, billing),
        };

        var result = await Harness.Plugin.SetContactAsync(context, CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Succeeded, result.Outcome);
        var sent = Harness.Fake.Requests.Single(request => request.Path == "domains/modify-contact.json");
        Assert.Equal(domain.ContactId, sent.Field("reg-contact-id"));
        Assert.Equal(domain.ContactId, sent.Field("admin-contact-id"));
        Assert.Equal(domain.ContactId, sent.Field("tech-contact-id"));
        Assert.NotEqual(domain.ContactId, sent.Field("billing-contact-id"));
    }

    /// <summary>
    /// A contact change that names role contacts is sent even when the registrant already matches, because the roles
    /// cannot be read back.
    /// </summary>
    [Fact]
    public async Task SetContact_WithRoleContactsAndTheCurrentRegistrant_IsStillSent()
    {
        var domain = Held();
        var technical = FakeResellerClub.SampleContact() with { FirstName = "Grace", Email = "tech@example.test" };
        var context = new RegistrarContactContext(
            RegistrarHarness.Connection(),
            RegistrarHarness.Domain(domain),
            FakeResellerClub.SampleContact()) with
        {
            RoleContacts = new RegistrarRoleContacts(null, technical, null),
        };

        var result = await Harness.Plugin.SetContactAsync(context, CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Succeeded, result.Outcome);
        Assert.Equal(1, Harness.Fake.Count("domains/modify-contact.json"));
    }

    /// <summary>A role contact that cannot be stored is refused before anything is sent.</summary>
    [Fact]
    public async Task SetContact_WithAnIncompleteRoleContact_IsRefused()
    {
        var domain = Held();
        var broken = FakeResellerClub.SampleContact() with { Country = "United States" };
        var context = new RegistrarContactContext(
            RegistrarHarness.Connection(),
            RegistrarHarness.Domain(domain),
            FakeResellerClub.SampleContact()) with
        {
            RoleContacts = new RegistrarRoleContacts(broken, null, null),
        };

        var result = await Harness.Plugin.SetContactAsync(context, CancellationToken.None);

        Assert.Equal(RegistrarRefusalReason.ContactInvalid, result.Reason);
        Assert.Empty(Harness.Fake.Requests);
    }

    /// <summary>A contact change with registry specific attributes is refused before a request is sent.</summary>
    [Fact]
    public async Task SetContact_WithExtendedAttributes_IsRefused()
    {
        var domain = Held();
        var context = new RegistrarContactContext(
            RegistrarHarness.Connection(),
            RegistrarHarness.Domain(domain),
            FakeResellerClub.SampleContact()) with
        {
            ExtendedAttributes = new Dictionary<string, string> { ["purpose"] = "P1" },
        };

        var result = await Harness.Plugin.SetContactAsync(context, CancellationToken.None);

        Assert.Equal(RegistrarRefusalReason.Other, result.Reason);
        Assert.Empty(Harness.Fake.Requests);
    }

}
