using Hostpanel.Sdk.Plugins.Registrar;
using Innovayse.Hostpanel.Plugins.ResellerClub.Application;
using Microsoft.Extensions.Configuration;

namespace Innovayse.Hostpanel.Plugins.ResellerClub.Tests.Support;

/// <summary>
/// The plugin wired the way the host wires it, with the real classes and only the outside faked: a fake registrar
/// behind a fake transport and a recording logger. It also builds the connections and the contexts the tests send.
/// </summary>
internal sealed class RegistrarHarness
{
    /// <summary>Initializes the harness with an empty reseller account that holds a balance of 1000.</summary>
    /// <param name="time">The clock the call deadlines run on, or <see langword="null"/> for the system clock.</param>
    public RegistrarHarness(TimeProvider? time = null)
    {
        Fake = new FakeResellerClub();
        Transport = new FakePanelTransport(Fake);
        Log = new RecordingLogger<ResellerClubRegistrarPlugin>();
        Plugin = new ResellerClubRegistrarPlugin(
            new ConfigurationBuilder().Build(),
            Log,
            Transport,
            time ?? TimeProvider.System);
    }

    /// <summary>Gets the fake registrar.</summary>
    public FakeResellerClub Fake { get; }

    /// <summary>Gets the fake transport.</summary>
    public FakePanelTransport Transport { get; }

    /// <summary>Gets the logger the plugin writes to.</summary>
    public RecordingLogger<ResellerClubRegistrarPlugin> Log { get; }

    /// <summary>Gets the plugin under test.</summary>
    public ResellerClubRegistrarPlugin Plugin { get; }

    /// <summary>Builds the saved account of the fake registrar.</summary>
    /// <param name="accountName">
    /// The reseller id to use; the fake accepts <see cref="FakeResellerClub.UserId"/>.
    /// </param>
    /// <param name="apiKey">The API key to use; the fake accepts <see cref="FakeResellerClub.ApiKey"/>.</param>
    /// <param name="apiUrl">The saved API address, or <see langword="null"/> for the default.</param>
    /// <param name="testMode">The saved test switch.</param>
    /// <returns>The connection.</returns>
    public static RegistrarConnection Connection(
        string? accountName = FakeResellerClub.UserId,
        string? apiKey = FakeResellerClub.ApiKey,
        string? apiUrl = null,
        bool testMode = false)
    {
        return new RegistrarConnection(accountName, apiKey, apiUrl, null, testMode);
    }

    /// <summary>Builds the host's reference to a domain the fake holds.</summary>
    /// <param name="domain">The order.</param>
    /// <returns>The domain, with the order id as the reference.</returns>
    public static RegistrarDomain Domain(FakeDomain domain)
    {
        return new RegistrarDomain(domain.Name, domain.OrderId);
    }

    /// <summary>Builds the context of an operation on a domain the fake holds.</summary>
    /// <param name="domain">The order.</param>
    /// <returns>The context.</returns>
    public static RegistrarDomainContext DomainContext(FakeDomain domain)
    {
        return new RegistrarDomainContext(Connection(), Domain(domain));
    }

    /// <summary>Builds the context of an operation on a domain the fake does not hold.</summary>
    /// <returns>The context.</returns>
    public static RegistrarDomainContext UnknownDomain()
    {
        return new RegistrarDomainContext(Connection(), new RegistrarDomain("missing.example.test", "999999"));
    }

    /// <summary>Builds a registration of a new domain.</summary>
    /// <param name="name">The domain name.</param>
    /// <param name="years">The registration period.</param>
    /// <param name="nameservers">
    /// The nameservers; <see langword="null"/> for the sample pair, an empty list for the registrar's own.
    /// </param>
    /// <param name="contact">The registrant; <see langword="null"/> for the sample contact.</param>
    /// <returns>The context.</returns>
    public static RegistrarRegisterContext Register(
        string name = "new.example.test",
        int years = 2,
        IReadOnlyList<string>? nameservers = null,
        RegistrarContact? contact = null)
    {
        return new RegistrarRegisterContext(
            Connection(),
            name,
            years,
            true,
            false,
            nameservers ?? new[] { "ns1.custom.example.test", "ns2.custom.example.test" },
            contact ?? FakeResellerClub.SampleContact());
    }
}
