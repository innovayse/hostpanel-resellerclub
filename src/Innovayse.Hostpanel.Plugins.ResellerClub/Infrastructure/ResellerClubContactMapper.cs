using Hostpanel.Sdk.Plugins.Registrar;
using Innovayse.Hostpanel.Plugins.ResellerClub.Domain;
using Innovayse.Hostpanel.Plugins.ResellerClub.Infrastructure.Configuration;
using Innovayse.Hostpanel.Plugins.ResellerClub.Infrastructure.Json;

namespace Innovayse.Hostpanel.Plugins.ResellerClub.Infrastructure;

/// <summary>
/// Converts a registrant contact between the host's shape and ResellerClub's, in both directions and in the one place.
/// </summary>
internal static class ResellerClubContactMapper
{
    /// <summary>The separator between the first and the last name.</summary>
    private const char NameSeparator = ' ';

    /// <summary>The character a registry form phone number starts with.</summary>
    private const string PhonePrefix = "+";

    /// <summary>The character between the country code and the number in registry form.</summary>
    private const string PhoneSeparator = ".";

    /// <summary>Writes a contact as the fields ResellerClub takes when it stores a contact or a customer.</summary>
    /// <param name="contact">A contact that passed <see cref="ResellerClubContacts.IsComplete"/>.</param>
    /// <returns>The fields, holding personal data.</returns>
    /// <exception cref="ArgumentException">The phone number is not in registry form.</exception>
    public static List<KeyValuePair<string, string>> ToFields(RegistrarContact contact)
    {
        var phone = ResellerClubPhone.TryParse(contact.Phone)
            ?? throw new ArgumentException("The phone number is not in registry form.", nameof(contact));
        var fields = new List<KeyValuePair<string, string>>
        {
            Pair(ResellerClubFields.Name, ResellerClubContacts.FullName(contact)),
            Pair(ResellerClubFields.Company, CompanyOf(contact)),
            Pair(ResellerClubFields.Email, contact.Email.Trim()),
            Pair(ResellerClubFields.AddressLine1, contact.Address1.Trim()),
        };
        if (!string.IsNullOrWhiteSpace(contact.Address2))
        {
            fields.Add(Pair(ResellerClubFields.AddressLine2, contact.Address2.Trim()));
        }

        fields.Add(Pair(ResellerClubFields.City, contact.City.Trim()));
        fields.Add(Pair(ResellerClubFields.State, contact.State.Trim()));
        fields.Add(Pair(ResellerClubFields.Country, contact.Country.Trim().ToUpperInvariant()));
        fields.Add(Pair(ResellerClubFields.PostalCode, contact.PostalCode.Trim()));
        fields.Add(Pair(ResellerClubFields.PhoneCountryCode, phone.CountryCode));
        fields.Add(Pair(ResellerClubFields.Phone, phone.Number));
        return fields;
    }

    /// <summary>Reads a contact ResellerClub holds.</summary>
    /// <param name="wire">The contact member of a details answer.</param>
    /// <returns>The contact, or <see langword="null"/> when it has neither a name nor an e-mail address.</returns>
    public static RegistrarContact? FromWire(ResellerClubJsonObject wire)
    {
        var name = (wire.Text(ResellerClubFields.Name) ?? string.Empty).Trim();
        var email = (wire.Text(ResellerClubFields.ContactEmail) ?? string.Empty).Trim();
        if (name.Length == 0 && email.Length == 0)
        {
            return null;
        }

        var split = name.IndexOf(NameSeparator);
        var first = split < 0 ? name : name[..split];
        var last = split < 0 ? string.Empty : name[(split + 1)..].Trim();
        var company = wire.Text(ResellerClubFields.Company)?.Trim();
        var isPrivatePerson = string.IsNullOrEmpty(company)
            || string.Equals(company, ResellerClubContacts.NoCompany, StringComparison.OrdinalIgnoreCase);
        var address2 = wire.Text(ResellerClubFields.ContactAddress2)?.Trim();
        var countryCode = wire.Text(ResellerClubFields.ContactPhoneCountryCode)?.Trim();
        var number = wire.Text(ResellerClubFields.ContactPhone)?.Trim();
        var phone = string.IsNullOrEmpty(countryCode) || string.IsNullOrEmpty(number)
            ? string.Empty
            : PhonePrefix + countryCode + PhoneSeparator + number;
        return new RegistrarContact(
            first,
            last,
            isPrivatePerson ? null : company,
            email,
            phone,
            (wire.Text(ResellerClubFields.ContactAddress1) ?? string.Empty).Trim(),
            string.IsNullOrEmpty(address2) ? null : address2,
            (wire.Text(ResellerClubFields.City) ?? string.Empty).Trim(),
            (wire.Text(ResellerClubFields.State) ?? string.Empty).Trim(),
            (wire.Text(ResellerClubFields.ContactPostalCode) ?? string.Empty).Trim(),
            (wire.Text(ResellerClubFields.Country) ?? string.Empty).Trim());
    }

    /// <summary>Writes the organization of a contact: the registrar's placeholder for a private person.</summary>
    /// <param name="contact">The contact.</param>
    /// <returns>The organization, or <see cref="ResellerClubContacts.NoCompany"/>.</returns>
    private static string CompanyOf(RegistrarContact contact)
    {
        return string.IsNullOrWhiteSpace(contact.Organization)
            ? ResellerClubContacts.NoCompany
            : contact.Organization.Trim();
    }

    /// <summary>Builds one field.</summary>
    /// <param name="name">The field name.</param>
    /// <param name="value">The field value in clear text.</param>
    /// <returns>The pair.</returns>
    private static KeyValuePair<string, string> Pair(string name, string value)
    {
        return new KeyValuePair<string, string>(name, value);
    }
}
