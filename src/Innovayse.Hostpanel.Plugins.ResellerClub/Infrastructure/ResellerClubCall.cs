namespace Innovayse.Hostpanel.Plugins.ResellerClub.Infrastructure;

/// <summary>One call to send to ResellerClub.</summary>
/// <param name="Path">The path of the call, relative to the API address, such as <c>domains/register.json</c>.</param>
/// <param name="Fields">
/// The fields of the call, without the credentials. A write carries them in the form body, so no personal data or code
/// sits in an address; a read carries them in the query string, as the documented HTTP API requires.
/// </param>
/// <param name="IsRead">
/// <see langword="true"/> for a read, which the documented API takes as a <c>GET</c>; <see langword="false"/> for a
/// write, which is sent as a <c>POST</c>.
/// </param>
internal sealed record ResellerClubCall(string Path, IReadOnlyList<KeyValuePair<string, string>> Fields, bool IsRead = false)
{
    /// <summary>Builds a write from a path and its fields.</summary>
    /// <param name="path">The path of the call.</param>
    /// <param name="fields">The fields of the call.</param>
    /// <returns>The call.</returns>
    public static ResellerClubCall To(string path, params KeyValuePair<string, string>[] fields)
    {
        return new ResellerClubCall(path, fields);
    }

    /// <summary>Builds a read, which is sent as a <c>GET</c>, from a path and its fields.</summary>
    /// <param name="path">The path of the call.</param>
    /// <param name="fields">The fields of the call.</param>
    /// <returns>The call.</returns>
    public static ResellerClubCall Read(string path, params KeyValuePair<string, string>[] fields)
    {
        return new ResellerClubCall(path, fields, true);
    }

    /// <summary>Builds one field of a call.</summary>
    /// <param name="name">The field name.</param>
    /// <param name="value">The field value in clear text.</param>
    /// <returns>The field.</returns>
    public static KeyValuePair<string, string> Field(string name, string value)
    {
        return new KeyValuePair<string, string>(name, value);
    }
}
