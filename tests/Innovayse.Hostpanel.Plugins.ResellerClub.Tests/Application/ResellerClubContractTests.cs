using Hostpanel.Sdk.Plugins.Enums;
using Hostpanel.Sdk.Plugins.Registrar;
using Innovayse.Hostpanel.Plugins.ResellerClub.Tests.Support;

namespace Innovayse.Hostpanel.Plugins.ResellerClub.Tests.Application;

/// <summary>
/// The promises of <see cref="IRegistrarOperationsPlugin"/> that the compiler cannot see, checked with the SDK's own
/// <see cref="RegistrarContract"/> against a fake registrar that keeps state, charges a balance and refuses what the
/// real one would refuse (a second registration, a renewal with a stale expiry, a record that is already there).
/// </summary>
public sealed class ResellerClubContractTests
{
    /// <summary>A second contact the contact change tests use; synthetic.</summary>
    private static readonly RegistrarContact OtherContact = new(
        "Grace",
        "Sample",
        "Example Ltd",
        "grace@example.test",
        "+44.2079460000",
        "2 Example Road",
        "Floor 3",
        "Example Town",
        "Example County",
        "AB1 2CD",
        "GB");

    /// <summary>Gets the harness the test runs on.</summary>
    private RegistrarHarness Harness { get; } = new();

    /// <summary>A repeated registration registers once, stores one contact and answers the same reference.</summary>
    [Fact]
    public async Task Register_Repeated_RegistersOnceAndKeepsTheReference()
    {
        var first = await RegistrarContract.AssertRegisterIsIdempotentAsync(
            Harness.Plugin,
            RegistrarHarness.Register(),
            3,
            CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Succeeded, first.Outcome);
        Assert.Equal(Harness.Fake.Find("new.example.test")?.OrderId, first.Value?.RegistrarRef);
        Assert.Equal(1, Harness.Fake.RegisterCalls);
        Assert.Equal(1, Harness.Fake.ContactCount);
    }

    /// <summary>A repeated transfer starts once and keeps answering that the order is unfinished.</summary>
    [Fact]
    public async Task Transfer_Repeated_StartsOnceAndKeepsTheReference()
    {
        Harness.Fake.AddExternalDomain("moved.example.test", "Sample-Auth-9001");
        var context = new RegistrarTransferContext(
            RegistrarHarness.Connection(),
            "moved.example.test",
            "Sample-Auth-9001",
            false,
            FakeResellerClub.SampleContact());

        var first = await RegistrarContract.AssertTransferIsIdempotentAsync(
            Harness.Plugin,
            context,
            3,
            CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Succeeded, first.Outcome);
        Assert.True(first.Value?.RequiresPolling);
        Assert.Equal(1, Harness.Fake.TransferCalls);
    }

    /// <summary>
    /// A repeated renewal renews once: the registrar's own expiry tells the repeat from a second renewal.
    /// </summary>
    [Fact]
    public async Task Renew_Repeated_RenewsOnce()
    {
        var domain = Harness.Fake.AddDomain("held.example.test", FakeResellerClub.Now.AddMonths(6));
        var expiry = domain.ExpiresAt;
        var context = new RegistrarRenewContext(
            RegistrarHarness.Connection(),
            RegistrarHarness.Domain(domain),
            2,
            expiry);

        var first = await RegistrarContract.AssertRenewIsIdempotentAsync(
            Harness.Plugin,
            context,
            3,
            CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Succeeded, first.Outcome);
        Assert.Equal(1, Harness.Fake.RenewCalls);
        Assert.Equal(expiry?.AddYears(2), domain.ExpiresAt);
    }

    /// <summary>
    /// A repeated cancel of a transfer cancels once and then answers applied already, while the order is still listed.
    /// </summary>
    [Fact]
    public async Task CancelTransfer_Repeated_CancelsOnce()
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

        var first = await RegistrarContract.AssertCancelTransferIsIdempotentAsync(
            Harness.Plugin,
            RegistrarHarness.DomainContext(pending),
            3,
            CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Succeeded, first.Outcome);
        Assert.Equal(FakeDomain.DeletedStatus, pending.Status);
        Assert.Equal(1, Harness.Fake.Count("domains/cancel-transfer.json"));
    }

    /// <summary>A repeated nameserver change changes once.</summary>
    [Fact]
    public async Task SetNameservers_Repeated_ChangesOnce()
    {
        var domain = Harness.Fake.AddDomain("held.example.test", FakeResellerClub.Now.AddYears(1));
        var context = new RegistrarNameserversContext(
            RegistrarHarness.Connection(),
            RegistrarHarness.Domain(domain),
            ["ns1.example.test", "ns2.example.test"]);

        var first = await RegistrarContract.AssertSetNameserversIsIdempotentAsync(
            Harness.Plugin,
            context,
            3,
            CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Succeeded, first.Outcome);
        Assert.Equal(new[] { "ns1.example.test", "ns2.example.test" }, domain.Nameservers);
        Assert.Equal(1, Harness.Fake.Count("domains/modify-ns.json"));
    }

    /// <summary>A repeated automatic renewal switch switches once.</summary>
    [Fact]
    public async Task SetAutoRenew_Repeated_SwitchesOnce()
    {
        var domain = Harness.Fake.AddDomain("held.example.test", FakeResellerClub.Now.AddYears(1));

        var first = await RegistrarContract.AssertSetAutoRenewIsIdempotentAsync(
            Harness.Plugin,
            new RegistrarFlagContext(RegistrarHarness.Connection(), RegistrarHarness.Domain(domain), true),
            3,
            CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Succeeded, first.Outcome);
        Assert.True(domain.Recurring);
        Assert.Equal(1, Harness.Fake.Count("domains/modify-auto-renewal-status.json"));
    }

    /// <summary>A repeated WHOIS privacy switch switches once.</summary>
    [Fact]
    public async Task SetWhoisPrivacy_Repeated_SwitchesOnce()
    {
        var domain = Harness.Fake.AddDomain("held.example.test", FakeResellerClub.Now.AddYears(1));

        var first = await RegistrarContract.AssertSetWhoisPrivacyIsIdempotentAsync(
            Harness.Plugin,
            new RegistrarFlagContext(RegistrarHarness.Connection(), RegistrarHarness.Domain(domain), true),
            3,
            CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Succeeded, first.Outcome);
        Assert.True(domain.Privacy);
        Assert.Equal(1, Harness.Fake.Count("domains/modify-privacy-protection.json"));
    }

    /// <summary>A repeated registrar lock switch switches once.</summary>
    [Fact]
    public async Task SetRegistrarLock_Repeated_SwitchesOnce()
    {
        var domain = Harness.Fake.AddDomain("held.example.test", FakeResellerClub.Now.AddYears(1));

        var first = await RegistrarContract.AssertSetRegistrarLockIsIdempotentAsync(
            Harness.Plugin,
            new RegistrarFlagContext(RegistrarHarness.Connection(), RegistrarHarness.Domain(domain), false),
            3,
            CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Succeeded, first.Outcome);
        Assert.False(domain.Locked);
        Assert.Equal(1, Harness.Fake.Count("domains/disable-theft-protection.json"));
    }

    /// <summary>A repeated preparation of an outgoing transfer unlocks the domain once.</summary>
    [Fact]
    public async Task InitiateOutgoingTransfer_Repeated_UnlocksOnce()
    {
        var domain = Harness.Fake.AddDomain("held.example.test", FakeResellerClub.Now.AddYears(1));

        var first = await RegistrarContract.AssertInitiateOutgoingTransferIsIdempotentAsync(
            Harness.Plugin,
            RegistrarHarness.DomainContext(domain),
            3,
            CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Succeeded, first.Outcome);
        Assert.False(domain.Locked);
        Assert.Equal(1, Harness.Fake.Count("domains/disable-theft-protection.json"));
    }

    /// <summary>
    /// A repeated contact change stores one new contact: the contact read back is the one that was sent.
    /// </summary>
    [Fact]
    public async Task SetContact_Repeated_StoresOneContact()
    {
        var domain = Harness.Fake.AddDomain("held.example.test", FakeResellerClub.Now.AddYears(1));
        var contactsBefore = Harness.Fake.ContactCount;

        var first = await RegistrarContract.AssertSetContactIsIdempotentAsync(
            Harness.Plugin,
            new RegistrarContactContext(RegistrarHarness.Connection(), RegistrarHarness.Domain(domain), OtherContact),
            3,
            CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Succeeded, first.Outcome);
        Assert.Equal(contactsBefore + 1, Harness.Fake.ContactCount);
        Assert.Equal(1, Harness.Fake.Count("domains/modify-contact.json"));
    }

    /// <summary>A repeated record addition adds the record once.</summary>
    [Fact]
    public async Task AddDnsRecord_Repeated_AddsOnce()
    {
        var domain = Harness.Fake.AddDomain("held.example.test", FakeResellerClub.Now.AddYears(1));
        var record = new RegistrarDnsRecord(null, RegistrarDnsRecordType.A, "@", "192.0.2.1", 300, null);

        var first = await RegistrarContract.AssertAddDnsRecordIsIdempotentAsync(
            Harness.Plugin,
            new RegistrarDnsRecordContext(RegistrarHarness.Connection(), RegistrarHarness.Domain(domain), record),
            3,
            CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Succeeded, first.Outcome);
        Assert.Single(domain.Zone);
    }

    /// <summary>
    /// A repeated record update succeeds every time although the record no longer matches the old content.
    /// </summary>
    [Fact]
    public async Task UpdateDnsRecord_Repeated_ChangesOnce()
    {
        var domain = Harness.Fake.AddDomain("held.example.test", FakeResellerClub.Now.AddYears(1));
        domain.Zone.Add(new FakeDnsRecord("A", "@", "192.0.2.1", 300, null));
        var current = new RegistrarDnsRecord(null, RegistrarDnsRecordType.A, "@", "192.0.2.1", 300, null);

        var first = await RegistrarContract.AssertUpdateDnsRecordIsIdempotentAsync(
            Harness.Plugin,
            new RegistrarDnsRecordUpdateContext(
                RegistrarHarness.Connection(),
                RegistrarHarness.Domain(domain),
                current,
                current with { Value = "192.0.2.2" }),
            3,
            CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Succeeded, first.Outcome);
        Assert.Equal("192.0.2.2", Assert.Single(domain.Zone).Value);
    }

    /// <summary>
    /// A repeated record removal succeeds every time, and never answers not found for a record that is gone.
    /// </summary>
    [Fact]
    public async Task DeleteDnsRecord_Repeated_RemovesOnce()
    {
        var domain = Harness.Fake.AddDomain("held.example.test", FakeResellerClub.Now.AddYears(1));
        domain.Zone.Add(new FakeDnsRecord("A", "@", "192.0.2.1", 300, null));
        var record = new RegistrarDnsRecord(null, RegistrarDnsRecordType.A, "@", "192.0.2.1", 300, null);

        var first = await RegistrarContract.AssertDeleteDnsRecordIsIdempotentAsync(
            Harness.Plugin,
            new RegistrarDnsRecordRemovalContext(
                RegistrarHarness.Connection(),
                RegistrarHarness.Domain(domain),
                record),
            3,
            CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Succeeded, first.Outcome);
        Assert.Empty(domain.Zone);
    }

    /// <summary>
    /// Every read of a domain the registrar holds answers a value, and the operations the plugin does not offer answer
    /// not supported.
    /// </summary>
    [Fact]
    public async Task Reads_OfAHeldDomain_AnswerValues()
    {
        var domain = Harness.Fake.AddDomain("held.example.test", FakeResellerClub.Now.AddYears(1));

        await RegistrarContract.AssertReadsAnswerValuesAsync(
            Harness.Plugin,
            RegistrarHarness.DomainContext(domain),
            CancellationToken.None);
    }

    /// <summary>
    /// Every read and every change on a domain the registrar does not hold answers not found, and none of them throws.
    /// </summary>
    [Fact]
    public async Task UnknownDomain_IsNotFoundEverywhere()
    {
        await RegistrarContract.AssertUnknownDomainIsNotFoundAsync(
            Harness.Plugin,
            RegistrarHarness.UnknownDomain(),
            CancellationToken.None);
    }

    /// <summary>The connection test answers connected with the number of domains, and never throws.</summary>
    [Fact]
    public async Task TestConnection_WithValidCredentials_AnswersConnected()
    {
        Harness.Fake.AddDomain("one.example.test", FakeResellerClub.Now.AddYears(1));
        Harness.Fake.AddDomain("two.example.test", FakeResellerClub.Now.AddYears(1));

        var result = await RegistrarContract.AssertTestConnectionAnswersAsync(
            Harness.Plugin,
            new RegistrarTestConnectionContext(RegistrarHarness.Connection()),
            CancellationToken.None);

        Assert.Equal(PanelConnectionOutcome.Connected, result.Outcome);
        Assert.Equal(2, result.AccountCount);
        Assert.Null(result.Version);
    }
}
