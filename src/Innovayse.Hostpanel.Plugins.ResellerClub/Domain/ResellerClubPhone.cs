using System.Text;

namespace Innovayse.Hostpanel.Plugins.ResellerClub.Domain;

/// <summary>
/// A phone number split into the country calling code and the number, as ResellerClub asks for them in two fields. The
/// host stores the number in the registry (EPP) form <c>+cc.number</c>, which is the only form the plugin can split
/// without guessing where the country code ends. The number is personal data, so the generated <c>ToString</c> prints
/// it masked.
/// </summary>
public sealed record ResellerClubPhone
{
    /// <summary>The character a number in registry form starts with.</summary>
    private const char CountryCodeMarker = '+';

    /// <summary>The character between the country code and the number.</summary>
    private const char Separator = '.';

    /// <summary>The most digits a country calling code has.</summary>
    private const int MaxCountryCodeDigits = 3;

    /// <summary>The fewest digits a subscriber number has.</summary>
    private const int MinNumberDigits = 4;

    /// <summary>The most digits a subscriber number has.</summary>
    private const int MaxNumberDigits = 15;

    /// <summary>
    /// The number of parts a number in registry form has: the country code and the subscriber number.
    /// </summary>
    private const int PartCount = 2;

    /// <summary>The text printed in place of the subscriber number.</summary>
    private const string Mask = "***";

    /// <summary>Initializes the phone number.</summary>
    /// <param name="countryCode">The country calling code, digits only, without the plus sign.</param>
    /// <param name="number">The subscriber number, digits only.</param>
    private ResellerClubPhone(string countryCode, string number)
    {
        CountryCode = countryCode;
        Number = number;
    }

    /// <summary>Gets the country calling code, digits only, without the plus sign.</summary>
    public string CountryCode { get; }

    /// <summary>Gets the subscriber number, digits only.</summary>
    public string Number { get; }

    /// <summary>Reads a phone number in registry form.</summary>
    /// <param name="text">
    /// The number as the host stores it, for example <c>+1.5550100</c>; may be <see langword="null"/>.
    /// </param>
    /// <returns>The number, or <see langword="null"/> when the text is not in registry form.</returns>
    public static ResellerClubPhone? TryParse(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        var trimmed = text.Trim();
        if (trimmed[0] != CountryCodeMarker)
        {
            return null;
        }

        var parts = trimmed[1..].Split(Separator);
        var wellFormed = parts.Length == PartCount
            && IsDigits(parts[0], 1, MaxCountryCodeDigits)
            && IsDigits(parts[1], MinNumberDigits, MaxNumberDigits);
        if (!wellFormed)
        {
            return null;
        }

        return new ResellerClubPhone(parts[0], parts[1]);
    }

    /// <summary>Writes a country code and a subscriber number in registry form.</summary>
    /// <param name="countryCode">The country calling code, without the plus sign.</param>
    /// <param name="number">The subscriber number.</param>
    /// <returns>The number as <c>+cc.number</c>.</returns>
    public static string Compose(string countryCode, string number)
    {
        return CountryCodeMarker + countryCode + Separator + number;
    }

    /// <summary>Writes the number in registry form.</summary>
    /// <returns>The number as <c>+cc.number</c>.</returns>
    public string Format()
    {
        return Compose(CountryCode, Number);
    }

    /// <summary>Tells whether a text is made of ASCII digits only and has a length in a range.</summary>
    /// <param name="text">The text.</param>
    /// <param name="minimum">The fewest digits allowed.</param>
    /// <param name="maximum">The most digits allowed.</param>
    /// <returns><see langword="true"/> when every character is a digit and the length is in the range.</returns>
    private static bool IsDigits(string text, int minimum, int maximum)
    {
        return text.Length >= minimum && text.Length <= maximum && text.All(char.IsAsciiDigit);
    }

    /// <summary>
    /// Prints the number without its secret part, so the generated <c>ToString</c> never reveals it.
    /// </summary>
    /// <param name="builder">The builder the generated <c>ToString</c> is assembling.</param>
    /// <returns>Always <see langword="true"/>: members are written.</returns>
    private bool PrintMembers(StringBuilder builder)
    {
        builder.Append("CountryCode = ").Append(CountryCode);
        builder.Append(", Number = ").Append(Mask);
        return true;
    }
}
