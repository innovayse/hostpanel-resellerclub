using Hostpanel.Sdk.Plugins.Registrar;

namespace Innovayse.Hostpanel.Plugins.ResellerClub.Infrastructure.Configuration;

/// <summary>
/// Where the ResellerClub API answers and the credentials every call is signed with. The reseller id and the API key
/// travel in the form body of every call, never in an address, so neither is written to a proxy or an access log.
/// Neither appears in <see cref="ToString"/>. The API key only ever reaches ResellerClub's own two hosts: an address
/// the admin saved is used only when it is an https address on one of them.
/// </summary>
internal sealed class ResellerClubEndpoint
{
    /// <summary>The address of the live API.</summary>
    public const string LiveAddress = "https://httpapi.com/api/";

    /// <summary>The address of the test API, which moves no money.</summary>
    public const string TestAddress = "https://test.httpapi.com/api/";

    /// <summary>
    /// The character an API address ends with, so a relative path is appended to it and does not replace its last
    /// segment.
    /// </summary>
    private const char PathSeparator = '/';

    /// <summary>The hosts of ResellerClub's own API, the only ones a call may be sent to.</summary>
    private static readonly string[] VendorHosts = [new Uri(LiveAddress).Host, new Uri(TestAddress).Host];

    /// <summary>The reseller's id.</summary>
    private readonly string _userId;

    /// <summary>The reseller's API key, kept private so only <see cref="Sign"/> can read it.</summary>
    private readonly string _apiKey;

    /// <summary>Initializes the endpoint.</summary>
    /// <param name="baseAddress">The address of the API, ending with a slash.</param>
    /// <param name="userId">The reseller's id.</param>
    /// <param name="apiKey">The reseller's API key.</param>
    private ResellerClubEndpoint(Uri baseAddress, string userId, string apiKey)
    {
        BaseAddress = baseAddress;
        _userId = userId;
        _apiKey = apiKey;
    }

    /// <summary>Gets the address of the API, ending with a slash.</summary>
    public Uri BaseAddress { get; }

    /// <summary>Builds the endpoint of the account the host saved.</summary>
    /// <param name="connection">
    /// The saved account: the reseller id, the API key, an optional address and the test switch.
    /// </param>
    /// <returns>
    /// The endpoint, or <see langword="null"/> when the id or the key is missing or the saved address is not an https
    /// address on a ResellerClub host.
    /// </returns>
    public static ResellerClubEndpoint? TryCreate(RegistrarConnection connection)
    {
        if (string.IsNullOrWhiteSpace(connection.AccountName) || string.IsNullOrWhiteSpace(connection.ApiKey))
        {
            return null;
        }

        var address = string.IsNullOrWhiteSpace(connection.ApiUrl)
            ? connection.TestMode ? TestAddress : LiveAddress
            : connection.ApiUrl.Trim();
        if (!address.EndsWith(PathSeparator))
        {
            address += PathSeparator;
        }

        if (!Uri.TryCreate(address, UriKind.Absolute, out var baseAddress) || !IsVendorAddress(baseAddress))
        {
            return null;
        }

        return new ResellerClubEndpoint(baseAddress, connection.AccountName.Trim(), connection.ApiKey.Trim());
    }

    /// <summary>Builds the address of a call.</summary>
    /// <param name="path">The path of the call, relative to the API address.</param>
    /// <returns>The absolute address.</returns>
    public Uri AddressOf(string path)
    {
        return new Uri(BaseAddress, path);
    }

    /// <summary>Builds the address of a read: the path with the signed fields as its query string.</summary>
    /// <param name="path">The path of the call, relative to the API address.</param>
    /// <param name="fields">The fields of the call, without the credentials.</param>
    /// <returns>The absolute address. It holds the credentials, so it must never be logged or shown.</returns>
    public Uri ReadAddressOf(string path, IEnumerable<KeyValuePair<string, string>> fields)
    {
        var query = string.Join(
            '&',
            Sign(fields).Select(field => $"{Uri.EscapeDataString(field.Key)}={Uri.EscapeDataString(field.Value)}"));
        return new UriBuilder(AddressOf(path)) { Query = query }.Uri;
    }

    /// <summary>Adds the credentials to the fields of a call.</summary>
    /// <param name="fields">The fields of the call.</param>
    /// <returns>The credentials first, then the fields; the list is a form body, so it holds secrets.</returns>
    public IReadOnlyList<KeyValuePair<string, string>> Sign(IEnumerable<KeyValuePair<string, string>> fields)
    {
        var signed = new List<KeyValuePair<string, string>>
        {
            new(ResellerClubFields.AuthUserId, _userId),
            new(ResellerClubFields.ApiKey, _apiKey),
        };
        signed.AddRange(fields);
        return signed;
    }

    /// <summary>
    /// Describes the endpoint without its credentials, so a log line or a failed assertion cannot leak them.
    /// </summary>
    /// <returns>The description.</returns>
    public override string ToString()
    {
        return $"ResellerClubEndpoint {{ BaseAddress = {BaseAddress}, UserId = ***, ApiKey = *** }}";
    }

    /// <summary>
    /// Tells whether an address is one the API key may be sent to: https, on the default port, on one of the vendor's
    /// hosts exactly, with no credentials, query or fragment in it. It judges a saved address when the
    /// endpoint is built.
    /// </summary>
    /// <param name="address">The absolute address.</param>
    /// <returns><see langword="true"/> when the address is a ResellerClub API address.</returns>
    public static bool IsVendorAddress(Uri address)
    {
        return address.Scheme == Uri.UriSchemeHttps
            && address.IsDefaultPort
            && VendorHosts.Contains(address.Host, StringComparer.OrdinalIgnoreCase)
            && address.UserInfo.Length == 0
            && address.Query.Length == 0
            && address.Fragment.Length == 0;
    }
}
