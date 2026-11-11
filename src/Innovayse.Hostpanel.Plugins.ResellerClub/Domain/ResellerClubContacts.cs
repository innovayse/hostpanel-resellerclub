using Hostpanel.Sdk.Plugins.Registrar;

namespace Innovayse.Hostpanel.Plugins.ResellerClub.Domain;

/// <summary>
/// The rules about registrant contacts: which ones ResellerClub can be asked to store, how a name is written, and when
/// two
/// contacts are the same one. They live here so the registration, the contact change and the check "already applied"
/// agree.
/// </summary>
public static class ResellerClubContacts
{
    /// <summary>
    /// What ResellerClub is told for the organization of a private person, and what it may answer for one.
    /// </summary>
    public const string NoCompany = "Not Applicable";

    /// <summary>The length of an ISO 3166 country code.</summary>
    private const int CountryCodeLength = 2;

    /// <summary>The character every e-mail address has.</summary>
    private const char AtSign = '@';

    /// <summary>The separator between the first and the last name.</summary>
    private const char NameSeparator = ' ';

    /// <summary>
    /// Tells whether a contact has everything ResellerClub needs: a name, an address, a country code and a phone number
    /// in registry form.
    /// </summary>
    /// <param name="contact">The contact as the host stores it.</param>
    /// <returns><see langword="true"/> when the contact can be sent to the registrar.</returns>
    public static bool IsComplete(RegistrarContact contact)
    {
        return !string.IsNullOrWhiteSpace(contact.FirstName)
            && !string.IsNullOrWhiteSpace(contact.LastName)
            && !string.IsNullOrWhiteSpace(contact.Email)
            && contact.Email.Contains(AtSign)
            && !string.IsNullOrWhiteSpace(contact.Address1)
            && !string.IsNullOrWhiteSpace(contact.City)
            && !string.IsNullOrWhiteSpace(contact.State)
            && !string.IsNullOrWhiteSpace(contact.PostalCode)
            && IsCountryCode(contact.Country)
            && ResellerClubPhone.TryParse(contact.Phone) is not null;
    }

    /// <summary>Writes the name of a contact the way ResellerClub holds it: one field.</summary>
    /// <param name="contact">The contact.</param>
    /// <returns>The first and the last name, separated by a space.</returns>
    public static string FullName(RegistrarContact contact)
    {
        return (contact.FirstName.Trim() + NameSeparator + contact.LastName.Trim()).Trim();
    }

    /// <summary>Tells whether two contacts hold the same details, ignoring case and surrounding white space.</summary>
    /// <param name="first">One contact.</param>
    /// <param name="second">The other contact.</param>
    /// <returns><see langword="true"/> when every detail, including the phone number, is the same.</returns>
    public static bool AreSame(RegistrarContact first, RegistrarContact second)
    {
        return Same(FullName(first), FullName(second))
            && Same(Company(first), Company(second))
            && Same(first.Email, second.Email)
            && Same(PhoneOf(first), PhoneOf(second))
            && Same(first.Address1, second.Address1)
            && Same(first.Address2, second.Address2)
            && Same(first.City, second.City)
            && Same(first.State, second.State)
            && Same(first.PostalCode, second.PostalCode)
            && Same(first.Country, second.Country);
    }

    /// <summary>Tells whether a text is an ISO 3166 two letter country code.</summary>
    /// <param name="text">The text; may be <see langword="null"/>.</param>
    /// <returns><see langword="true"/> for two ASCII letters.</returns>
    public static bool IsCountryCode(string? text)
    {
        return text is not null && text.Trim().Length == CountryCodeLength && text.Trim().All(char.IsAsciiLetter);
    }

    /// <summary>
    /// Gets the organization the way it is compared: an empty one and the registrar's placeholder are the same.
    /// </summary>
    /// <param name="contact">The contact.</param>
    /// <returns>The organization, or an empty text for a private person.</returns>
    private static string Company(RegistrarContact contact)
    {
        var company = (contact.Organization ?? string.Empty).Trim();
        return string.Equals(company, NoCompany, StringComparison.OrdinalIgnoreCase) ? string.Empty : company;
    }

    /// <summary>Gets the phone number the way it is compared: in registry form when it has one.</summary>
    /// <param name="contact">The contact.</param>
    /// <returns>The number in registry form, or the stored text when it is not in that form.</returns>
    private static string PhoneOf(RegistrarContact contact)
    {
        return ResellerClubPhone.TryParse(contact.Phone)?.Format() ?? contact.Phone;
    }

    /// <summary>
    /// Compares two details, ignoring case and surrounding white space; a missing detail equals an empty one.
    /// </summary>
    /// <param name="first">One detail; may be <see langword="null"/>.</param>
    /// <param name="second">The other detail; may be <see langword="null"/>.</param>
    /// <returns><see langword="true"/> when they are the same.</returns>
    private static bool Same(string? first, string? second)
    {
        return string.Equals(
            (first ?? string.Empty).Trim(),
            (second ?? string.Empty).Trim(),
            StringComparison.OrdinalIgnoreCase);
    }
}
