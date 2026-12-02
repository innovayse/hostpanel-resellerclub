using Hostpanel.Sdk.Plugins.Registrar;
using Innovayse.Hostpanel.Plugins.ResellerClub.Infrastructure.Configuration;
using Innovayse.Hostpanel.Plugins.ResellerClub.Tests.Support;

namespace Innovayse.Hostpanel.Plugins.ResellerClub.Tests.Infrastructure;

/// <summary>Where the plugin sends its calls and how it signs them.</summary>
public sealed class ResellerClubEndpointTests
{
    /// <summary>The live API is the default and the test API is used when the admin asks for it.</summary>
    [Fact]
    public void TryCreate_ChoosesTheAddressByTheMode()
    {
        var live = ResellerClubEndpoint.TryCreate(RegistrarHarness.Connection());
        var test = ResellerClubEndpoint.TryCreate(RegistrarHarness.Connection(testMode: true));

        Assert.Equal(ResellerClubEndpoint.LiveAddress, live?.BaseAddress.ToString());
        Assert.Equal(ResellerClubEndpoint.TestAddress, test?.BaseAddress.ToString());
    }

    /// <summary>
    /// A saved address on one of the vendor's hosts wins and gets its trailing slash, in any case of its letters.
    /// </summary>
    [Fact]
    public void TryCreate_UsesASavedVendorAddress()
    {
        var saved = ResellerClubEndpoint.TryCreate(RegistrarHarness.Connection(apiUrl: "https://test.httpapi.com/api"));
        var upper = ResellerClubEndpoint.TryCreate(RegistrarHarness.Connection(apiUrl: "https://HTTPAPI.com/api/"));

        Assert.Equal("https://test.httpapi.com/api/", saved?.BaseAddress.ToString());
        Assert.Equal(
            "https://test.httpapi.com/api/domains/search.json",
            saved?.AddressOf("domains/search.json").ToString());
        Assert.NotNull(upper);
    }

    /// <summary>
    /// The API key only ever reaches the vendor's own hosts over https: another host, a look alike host, a plain http
    /// address, another port, credentials, a query, a fragment and text that is no address make the account unusable.
    /// </summary>
    /// <param name="address">The saved address.</param>
    [Theory]
    [InlineData("https://api.example.test/api/")]
    [InlineData("https://httpapi.com.example.test/api/")]
    [InlineData("https://example-httpapi.com/api/")]
    [InlineData("https://sub.httpapi.com/api/")]
    [InlineData("http://httpapi.com/api/")]
    [InlineData("http://test.httpapi.com/api/")]
    [InlineData("ftp://httpapi.com/api/")]
    [InlineData("https://httpapi.com:8443/api/")]
    [InlineData("https://user:pass@httpapi.com/api/")]
    [InlineData("https://httpapi.com/api/?key=1")]
    [InlineData("https://httpapi.com/api/#fragment")]
    [InlineData("not a url")]
    public void TryCreate_RefusesAnAddressThatIsNotAVendorHttpsAddress(string address)
    {
        Assert.Null(ResellerClubEndpoint.TryCreate(RegistrarHarness.Connection(apiUrl: address)));
    }

    /// <summary>
    /// The rule that judges a saved address also judges the address an answer came from: only an https address on one
    /// of the vendor's hosts, on the default port and without credentials, query or fragment passes.
    /// </summary>
    /// <param name="address">The address.</param>
    /// <param name="expected">Whether the address is a vendor address.</param>
    [Theory]
    [InlineData("https://httpapi.com/api/domains/search.json", true)]
    [InlineData("https://test.httpapi.com/api/domains/search.json", true)]
    [InlineData("https://HTTPAPI.com/api/domains/search.json", true)]
    [InlineData("https://domaincheck.httpapi.com/api/domains/available.json", false)]
    [InlineData("http://httpapi.com/api/domains/search.json", false)]
    [InlineData("https://httpapi.com:8443/api/domains/search.json", false)]
    [InlineData("https://httpapi.com/api/domains/search.json?key=1", false)]
    [InlineData("https://user@httpapi.com/api/domains/search.json", false)]
    [InlineData("https://attacker.example.test/api/domains/search.json", false)]
    public void IsVendorAddress_JudgesAnAddress(string address, bool expected)
    {
        Assert.Equal(expected, ResellerClubEndpoint.IsVendorAddress(new Uri(address)));
    }

    /// <summary>An account without its id or its key has no endpoint.</summary>
    [Fact]
    public void TryCreate_NeedsTheIdAndTheKey()
    {
        Assert.Null(ResellerClubEndpoint.TryCreate(RegistrarHarness.Connection(accountName: " ")));
        Assert.Null(ResellerClubEndpoint.TryCreate(RegistrarHarness.Connection(apiKey: null)));
    }

    /// <summary>The credentials lead the fields of a call, and the description of the endpoint hides them.</summary>
    [Fact]
    public void Sign_PutsTheCredentialsFirst_AndToStringHidesThem()
    {
        var endpoint = ResellerClubEndpoint.TryCreate(RegistrarHarness.Connection());
        Assert.NotNull(endpoint);

        var signed = endpoint.Sign([new KeyValuePair<string, string>("domain-name", "example.test")]);

        Assert.Equal(new[] { "auth-userid", "api-key", "domain-name" }, signed.Select(field => field.Key).ToArray());
        Assert.DoesNotContain(FakeResellerClub.ApiKey, endpoint.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain(FakeResellerClub.UserId, endpoint.ToString(), StringComparison.Ordinal);
        RegistrarContract.AssertHidesSecrets(
            RegistrarHarness.Connection(),
            FakeResellerClub.ApiKey,
            FakeResellerClub.UserId);
    }

    /// <summary>A read address carries the signed fields in an escaped query string and keeps the API path.</summary>
    [Fact]
    public void ReadAddressOf_PutsTheSignedFieldsInTheQueryString()
    {
        var endpoint = ResellerClubEndpoint.TryCreate(RegistrarHarness.Connection());
        Assert.NotNull(endpoint);

        var address = endpoint.ReadAddressOf(
            "domains/search.json",
            [new KeyValuePair<string, string>("domain-name", "a b&c=d.test")]);

        Assert.Equal("/api/domains/search.json", address.AbsolutePath);
        var query = System.Web.HttpUtility.ParseQueryString(address.Query);
        Assert.Equal(FakeResellerClub.UserId, query["auth-userid"]);
        Assert.Equal(FakeResellerClub.ApiKey, query["api-key"]);
        Assert.Equal("a b&c=d.test", query["domain-name"]);
        Assert.Equal(3, query.Count);
    }
}
