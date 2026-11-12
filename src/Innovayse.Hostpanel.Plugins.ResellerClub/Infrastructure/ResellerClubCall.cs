namespace Innovayse.Hostpanel.Plugins.ResellerClub.Infrastructure;

/// <summary>One call to send to ResellerClub.</summary>
/// <param name="Path">The path of the call, relative to the API address, such as <c>domains/register.json</c>.</param>
/// <param name="Fields">
/// The fields of the call, without the credentials; they go in the form body, so no personal data or code ever sits in
/// an address.
/// </param>
internal sealed record ResellerClubCall(string Path, IReadOnlyList<KeyValuePair<string, string>> Fields)
{
    /// <summary>Builds a call from a path and its fields.</summary>
    /// <param name="path">The path of the call.</param>
    /// <param name="fields">The fields of the call.</param>
    /// <returns>The call.</returns>
    public static ResellerClubCall To(string path, params KeyValuePair<string, string>[] fields)
    {
        return new ResellerClubCall(path, fields);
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
