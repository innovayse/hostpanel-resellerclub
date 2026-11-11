namespace Innovayse.Hostpanel.Plugins.ResellerClub.Domain;

/// <summary>
/// A domain name split the way ResellerClub asks for it: the first label, and the top level domain that follows it
/// (which
/// can have more than one label, as in <c>co.uk</c>). A name that is not a well formed host name has no such value.
/// </summary>
public sealed record ResellerClubDomainName
{
    /// <summary>The longest host name DNS allows, in characters.</summary>
    private const int MaxNameLength = 253;

    /// <summary>The longest label DNS allows, in characters.</summary>
    private const int MaxLabelLength = 63;

    /// <summary>The fewest labels a name has: one label and a top level domain.</summary>
    private const int MinLabels = 2;

    /// <summary>The separator between labels.</summary>
    private const char LabelSeparator = '.';

    /// <summary>The character that may sit inside a label but not at its ends.</summary>
    private const char Hyphen = '-';

    /// <summary>Initializes the name.</summary>
    /// <param name="label">The first label.</param>
    /// <param name="tld">The top level domain, without a leading dot.</param>
    private ResellerClubDomainName(string label, string tld)
    {
        Label = label;
        Tld = tld;
    }

    /// <summary>Gets the first label, in lower case.</summary>
    public string Label { get; }

    /// <summary>Gets the top level domain without a leading dot, in lower case.</summary>
    public string Tld { get; }

    /// <summary>Gets the fully qualified name, in lower case.</summary>
    public string FullName => Label + LabelSeparator + Tld;

    /// <summary>Reads a domain name.</summary>
    /// <param name="text">The text, with or without a trailing dot, in any case; may be <see langword="null"/>.</param>
    /// <returns>
    /// The name, or <see langword="null"/> when the text is not a well formed name of at least two labels.
    /// </returns>
    public static ResellerClubDomainName? TryParse(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        var name = text.Trim().TrimEnd(LabelSeparator).ToLowerInvariant();
        if (name.Length > MaxNameLength)
        {
            return null;
        }

        var labels = name.Split(LabelSeparator);
        if (labels.Length < MinLabels || !labels.All(IsLabel))
        {
            return null;
        }

        return new ResellerClubDomainName(labels[0], string.Join(LabelSeparator, labels.Skip(1)));
    }

    /// <summary>Tells whether a text is a well formed host name of at least two labels.</summary>
    /// <param name="text">The text; may be <see langword="null"/>.</param>
    /// <returns><see langword="true"/> for a host name such as a domain or a nameserver.</returns>
    public static bool IsValid(string? text)
    {
        return TryParse(text) is not null;
    }

    /// <summary>Tells whether a label holds only letters, digits and hyphens, with no hyphen at either end.</summary>
    /// <param name="label">The label, already in lower case.</param>
    /// <returns><see langword="true"/> for a well formed label.</returns>
    private static bool IsLabel(string label)
    {
        if (label.Length is 0 or > MaxLabelLength || label[0] == Hyphen || label[^1] == Hyphen)
        {
            return false;
        }

        return label.All(character => character is (>= 'a' and <= 'z') or (>= '0' and <= '9') or Hyphen);
    }
}
