using Hostpanel.Sdk.Plugins.Registrar;

namespace Innovayse.Hostpanel.Plugins.ResellerClub.Domain;

/// <summary>
/// The rules about registrant contacts: which ones ResellerClub can be asked to store, how a name and an organization
/// are written, and when two contacts are the same one. They live here so the registration, the contact change, the
/// lookup of a stored contact and the check "already applied" agree.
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

    /// <summary>
    /// Tells whether the registrant and every role contact the host sent can be sent to the registrar. A role the host
    /// sent no contact for falls back to the registrant, so it needs no check of its own.
    /// </summary>
    /// <param name="registrant">The registrant contact.</param>
    /// <param name="roles">The administrative, technical and billing contacts the host sent.</param>
    /// <returns><see langword="true"/> when every contact is complete.</returns>
    public static bool IsComplete(RegistrarContact registrant, RegistrarRoleContacts roles)
    {
        return IsComplete(registrant)
            && (roles.Admin is null || IsComplete(roles.Admin))
            && (roles.Technical is null || IsComplete(roles.Technical))
            && (roles.Billing is null || IsComplete(roles.Billing));
    }

    /// <summary>Writes the name of a contact the way ResellerClub holds it: one field.</summary>
    /// <param name="contact">The contact.</param>
    /// <returns>The first and the last name, separated by a space.</returns>
    public static string FullName(RegistrarContact contact)
    {
        return (contact.FirstName.Trim() + NameSeparator + contact.LastName.Trim()).Trim();
    }

    /// <summary>Splits the one name field of ResellerClub into the first and the last name.</summary>
    /// <param name="fullName">The name as ResellerClub holds it; may be empty.</param>
    /// <returns>
    /// The text before the first space as the first name and the rest as the last name, which is empty for a single
    /// word.
    /// </returns>
    public static (string FirstName, string LastName) SplitName(string fullName)
    {
        var name = fullName.Trim();
        var split = name.IndexOf(NameSeparator);
        return split < 0 ? (name, string.Empty) : (name[..split], name[(split + 1)..].Trim());
    }

    /// <summary>Writes the organization of a contact the way ResellerClub is told it.</summary>
    /// <param name="contact">The contact.</param>
    /// <returns>The organization, or the registrar's placeholder for a private person.</returns>
    public static string WireCompany(RegistrarContact contact)
    {
        return OrganizationOf(contact.Organization) ?? NoCompany;
    }

    /// <summary>Reads the organization ResellerClub holds back into the host's shape.</summary>
    /// <param name="company">The organization as ResellerClub holds it; may be <see langword="null"/>.</param>
    /// <returns>
    /// The organization, or <see langword="null"/> for a private person, whom ResellerClub holds as an empty
    /// organization or as its placeholder.
    /// </returns>
    public static string? OrganizationOf(string? company)
    {
        var trimmed = company?.Trim();
        var isPrivatePerson = string.IsNullOrEmpty(trimmed)
            || string.Equals(trimmed, NoCompany, StringComparison.OrdinalIgnoreCase);
        return isPrivatePerson ? null : trimmed;
    }

    /// <summary>Tells whether two contacts hold the same details, ignoring case and surrounding white space.</summary>
    /// <param name="first">One contact.</param>
    /// <param name="second">The other contact.</param>
    /// <returns><see langword="true"/> when every detail, including the phone number, is the same.</returns>
    public static bool AreSame(RegistrarContact first, RegistrarContact second)
    {
        return Same(FullName(first), FullName(second))
            && Same(OrganizationOf(first.Organization), OrganizationOf(second.Organization))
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
