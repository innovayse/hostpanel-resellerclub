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
    /// A saved address wins, gets its trailing slash, and an address that cannot be used makes the account unusable.
    /// </summary>
    [Fact]
    public void TryCreate_UsesASavedAddressOnlyWhenItIsUsable()
    {
        var saved = ResellerClubEndpoint.TryCreate(RegistrarHarness.Connection(apiUrl: "https://api.example.test/api"));

        Assert.Equal("https://api.example.test/api/", saved?.BaseAddress.ToString());
        Assert.Equal(
            "https://api.example.test/api/domains/search.json",
            saved?.AddressOf("domains/search.json").ToString());
        Assert.Null(ResellerClubEndpoint.TryCreate(RegistrarHarness.Connection(apiUrl: "ftp://api.example.test/")));
        Assert.Null(
            ResellerClubEndpoint.TryCreate(RegistrarHarness.Connection(apiUrl: "https://user:pass@api.example.test/")));
        Assert.Null(
            ResellerClubEndpoint.TryCreate(RegistrarHarness.Connection(apiUrl: "https://api.example.test/?key=1")));
        Assert.Null(ResellerClubEndpoint.TryCreate(RegistrarHarness.Connection(apiUrl: "not a url")));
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
}
