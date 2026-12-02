namespace Innovayse.Hostpanel.Plugins.ResellerClub.Tests.Support;

/// <summary>One request the plugin sent to the fake registrar, captured for assertions.</summary>
/// <param name="Method">The HTTP method.</param>
/// <param name="Address">The absolute address, as sent.</param>
/// <param name="Path">The call path relative to the API address, such as <c>domains/search.json</c>.</param>
/// <param name="Fields">
/// The fields, names and values decoded: the form body of a write, the query string of a read; a repeated name keeps every value; empty when there were none.
/// </param>
internal sealed record RecordedRequest(
    HttpMethod Method,
    Uri Address,
    string Path,
    IReadOnlyDictionary<string, string[]> Fields)
{
    /// <summary>Reads one field that was sent once.</summary>
    /// <param name="name">The field name.</param>
    /// <returns>The value, or <see langword="null"/> when the field was not sent.</returns>
    public string? Field(string name)
    {
        return Fields.TryGetValue(name, out var values) ? values.FirstOrDefault() : null;
    }
}
