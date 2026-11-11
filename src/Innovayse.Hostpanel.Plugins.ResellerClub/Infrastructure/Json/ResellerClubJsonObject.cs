using System.Globalization;
using System.Text.Json;

namespace Innovayse.Hostpanel.Plugins.ResellerClub.Infrastructure.Json;

/// <summary>
/// A read only view of one JSON value of a ResellerClub answer. The API is loose about types: a number can arrive as
/// text and a flag as the word <c>true</c>, so every accessor reads what is there as text and the caller says what it
/// expects. A member that is missing or of another shape reads as <see langword="null"/>, never as a guess.
/// </summary>
internal sealed class ResellerClubJsonObject
{
    /// <summary>The word for true in an answer, in any case.</summary>
    private const string TrueWord = "true";

    /// <summary>The word for false in an answer, in any case.</summary>
    private const string FalseWord = "false";

    /// <summary>The value this view reads; a standalone copy, so it outlives the parsed document.</summary>
    private readonly JsonElement _element;

    /// <summary>Initializes the view.</summary>
    /// <param name="element">The value to read.</param>
    public ResellerClubJsonObject(JsonElement element)
    {
        _element = element;
    }

    /// <summary>Gets a value that tells whether the value is a JSON object.</summary>
    public bool IsObject => _element.ValueKind == JsonValueKind.Object;

    /// <summary>Reads the value itself as text, for an answer that is a bare number or string.</summary>
    /// <returns>The text, or <see langword="null"/> when the value is an object, an array or null.</returns>
    public string? Scalar()
    {
        return _element.ValueKind switch
        {
            JsonValueKind.String => _element.GetString(),
            JsonValueKind.Number => _element.GetRawText(),
            JsonValueKind.True => TrueWord,
            JsonValueKind.False => FalseWord,
            _ => null,
        };
    }

    /// <summary>Reads a member as text.</summary>
    /// <param name="name">The member name, matched exactly.</param>
    /// <returns>
    /// The text, or <see langword="null"/> when this is not an object, the member is missing or it is not a scalar.
    /// </returns>
    public string? Text(string name)
    {
        return Child(name)?.Scalar();
    }

    /// <summary>Reads a member as a whole number.</summary>
    /// <param name="name">The member name.</param>
    /// <returns>The number, or <see langword="null"/> when the member is missing or is not a whole number.</returns>
    public long? Number(string name)
    {
        var parsed = long.TryParse(Text(name), NumberStyles.None, CultureInfo.InvariantCulture, out var number);
        return parsed ? number : null;
    }

    /// <summary>Reads a member as a flag.</summary>
    /// <param name="name">The member name.</param>
    /// <returns>
    /// <see langword="true"/> or <see langword="false"/> for the words <c>true</c> and <c>false</c> in any case, or
    /// <see langword="null"/> for anything else.
    /// </returns>
    public bool? Flag(string name)
    {
        var text = Text(name);
        if (string.Equals(text, TrueWord, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        return string.Equals(text, FalseWord, StringComparison.OrdinalIgnoreCase) ? false : null;
    }

    /// <summary>Reads a member that is itself a value.</summary>
    /// <param name="name">The member name.</param>
    /// <returns>The view, or <see langword="null"/> when this is not an object or the member is missing.</returns>
    public ResellerClubJsonObject? Child(string name)
    {
        return IsObject && _element.TryGetProperty(name, out var member) ? new ResellerClubJsonObject(member) : null;
    }

    /// <summary>Reads a member that is an array of scalars.</summary>
    /// <param name="name">The member name.</param>
    /// <returns>
    /// The entries as text, in order, or <see langword="null"/> when the member is missing or is not an array.
    /// </returns>
    public IReadOnlyList<string>? Texts(string name)
    {
        if (!IsObject || !_element.TryGetProperty(name, out var member) || member.ValueKind != JsonValueKind.Array)
        {
            return null;
        }

        var entries = member.EnumerateArray().Select(entry => new ResellerClubJsonObject(entry).Scalar());
        return entries.OfType<string>().ToList();
    }

    /// <summary>Lists every member with its name, which is how a price list names its products and periods.</summary>
    /// <returns>The members in the order the answer has them; empty when this is not an object.</returns>
    public IReadOnlyList<KeyValuePair<string, ResellerClubJsonObject>> Members()
    {
        if (!IsObject)
        {
            return [];
        }

        return _element.EnumerateObject()
            .Select(member => KeyValuePair.Create(member.Name, new ResellerClubJsonObject(member.Value)))
            .ToList();
    }

    /// <summary>Lists the members that are objects, which is how a search answer holds its rows.</summary>
    /// <returns>
    /// The members that are objects, in the order the answer has them; empty when this is not an object.
    /// </returns>
    public IReadOnlyList<ResellerClubJsonObject> Objects()
    {
        return Members().Select(member => member.Value).Where(value => value.IsObject).ToList();
    }
}
