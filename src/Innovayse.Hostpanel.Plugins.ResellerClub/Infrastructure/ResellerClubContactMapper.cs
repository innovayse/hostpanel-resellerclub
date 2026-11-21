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
    /// <summary>Writes a contact as the fields ResellerClub takes when it stores a contact or a customer.</summary>
    /// <param name="contact">
    /// A contact that passed <see cref="ResellerClubContacts.IsComplete(RegistrarContact)"/>.
    /// </param>
    /// <returns>The fields, holding personal data.</returns>
    /// <exception cref="ArgumentException">The phone number is not in registry form.</exception>
    public static List<KeyValuePair<string, string>> ToFields(RegistrarContact contact)
    {
        var phone = ResellerClubPhone.TryParse(contact.Phone)
            ?? throw new ArgumentException("The phone number is not in registry form.", nameof(contact));
        var fields = new List<KeyValuePair<string, string>>
        {
            ResellerClubCall.Field(ResellerClubFields.Name, ResellerClubContacts.FullName(contact)),
            ResellerClubCall.Field(ResellerClubFields.Company, ResellerClubContacts.WireCompany(contact)),
            ResellerClubCall.Field(ResellerClubFields.Email, contact.Email.Trim()),
            ResellerClubCall.Field(ResellerClubFields.AddressLine1, contact.Address1.Trim()),
        };
        if (!string.IsNullOrWhiteSpace(contact.Address2))
        {
            fields.Add(ResellerClubCall.Field(ResellerClubFields.AddressLine2, contact.Address2.Trim()));
        }

        fields.Add(ResellerClubCall.Field(ResellerClubFields.City, contact.City.Trim()));
        fields.Add(ResellerClubCall.Field(ResellerClubFields.State, contact.State.Trim()));
        fields.Add(ResellerClubCall.Field(ResellerClubFields.Country, contact.Country.Trim().ToUpperInvariant()));
        fields.Add(ResellerClubCall.Field(ResellerClubFields.PostalCode, contact.PostalCode.Trim()));
        fields.Add(ResellerClubCall.Field(ResellerClubFields.PhoneCountryCode, phone.CountryCode));
        fields.Add(ResellerClubCall.Field(ResellerClubFields.Phone, phone.Number));
        return fields;
    }

    /// <summary>Reads a contact ResellerClub holds.</summary>
    /// <param name="wire">The contact member of a details answer, or a row of a contact search.</param>
    /// <param name="prefix">
    /// What the member names start with: nothing in a details answer, <see cref="ResellerClubFields.ContactRowPrefix"/>
    /// in a search row.
    /// </param>
    /// <returns>The contact, or <see langword="null"/> when it has neither a name nor an e-mail address.</returns>
    public static RegistrarContact? FromWire(ResellerClubJsonObject wire, string prefix)
    {
        var name = Trimmed(wire, prefix + ResellerClubFields.Name);
        var email = Trimmed(wire, prefix + ResellerClubFields.ContactEmail);
        if (name.Length == 0 && email.Length == 0)
        {
            return null;
        }

        var (first, last) = ResellerClubContacts.SplitName(name);
        var address2 = Trimmed(wire, prefix + ResellerClubFields.ContactAddress2);
        var countryCode = Trimmed(wire, prefix + ResellerClubFields.ContactPhoneCountryCode);
        var number = Trimmed(wire, prefix + ResellerClubFields.ContactPhone);
        var phone = countryCode.Length == 0 || number.Length == 0
            ? string.Empty
            : ResellerClubPhone.Compose(countryCode, number);
        return new RegistrarContact(
            first,
            last,
            ResellerClubContacts.OrganizationOf(wire.Text(prefix + ResellerClubFields.Company)),
            email,
            phone,
            Trimmed(wire, prefix + ResellerClubFields.ContactAddress1),
            address2.Length == 0 ? null : address2,
            Trimmed(wire, prefix + ResellerClubFields.City),
            Trimmed(wire, prefix + ResellerClubFields.State),
            Trimmed(wire, prefix + ResellerClubFields.ContactPostalCode),
            Trimmed(wire, prefix + ResellerClubFields.Country));
    }

    /// <summary>Reads a member as trimmed text.</summary>
    /// <param name="wire">The contact.</param>
    /// <param name="name">The member name.</param>
    /// <returns>The text without surrounding white space, or an empty text when the member is missing.</returns>
    private static string Trimmed(ResellerClubJsonObject wire, string name)
    {
        return (wire.Text(name) ?? string.Empty).Trim();
    }
}
