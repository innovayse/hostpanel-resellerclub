using Hostpanel.Sdk.Plugins.Registrar;
using Innovayse.Hostpanel.Plugins.ResellerClub.Domain;
using Innovayse.Hostpanel.Plugins.ResellerClub.Tests.Support;

namespace Innovayse.Hostpanel.Plugins.ResellerClub.Tests.Domain;

/// <summary>The rules about registrant contacts.</summary>
public sealed class ResellerClubContactsTests
{
    /// <summary>The sample contact is complete.</summary>
    [Fact]
    public void IsComplete_AcceptsTheSampleContact()
    {
        Assert.True(ResellerClubContacts.IsComplete(FakeResellerClub.SampleContact()));
    }

    /// <summary>
    /// A missing detail, a country that is not a two letter code and a phone number that is not in registry form each
    /// make a contact incomplete.
    /// </summary>
    [Fact]
    public void IsComplete_RejectsWhatCannotBeStored()
    {
        var contact = FakeResellerClub.SampleContact();

        Assert.False(ResellerClubContacts.IsComplete(contact with { LastName = " " }));
        Assert.False(ResellerClubContacts.IsComplete(contact with { Email = "no-at-sign" }));
        Assert.False(ResellerClubContacts.IsComplete(contact with { State = string.Empty }));
        Assert.False(ResellerClubContacts.IsComplete(contact with { Country = "USA" }));
        Assert.False(ResellerClubContacts.IsComplete(contact with { Phone = "+1 555 0100" }));
    }

    /// <summary>
    /// Two contacts are the same when only case, white space, an empty organization or the placeholder organization
    /// differ.
    /// </summary>
    [Fact]
    public void AreSame_IgnoresCaseWhitespaceAndThePlaceholderOrganization()
    {
        var contact = FakeResellerClub.SampleContact();
        var other = contact with
        {
            FirstName = " ADA ",
            Organization = ResellerClubContacts.NoCompany,
            Address2 = string.Empty,
            City = "example city",
        };

        Assert.True(ResellerClubContacts.AreSame(contact, other));
    }

    /// <summary>A change of any detail, including the phone number, makes the contacts differ.</summary>
    [Fact]
    public void AreSame_NoticesARealChange()
    {
        var contact = FakeResellerClub.SampleContact();

        Assert.False(ResellerClubContacts.AreSame(contact, contact with { Phone = "+1.5550101" }));
        Assert.False(ResellerClubContacts.AreSame(contact, contact with { Organization = "Example Ltd" }));
        Assert.False(ResellerClubContacts.AreSame(contact, contact with { PostalCode = "11111" }));
    }

    /// <summary>A private person is told to the registrar as a placeholder and read back as no organization.</summary>
    [Fact]
    public void Organization_ForAPrivatePerson_RoundTripsThroughThePlaceholder()
    {
        var person = FakeResellerClub.SampleContact();
        var company = person with { Organization = " Example Ltd " };

        Assert.Equal(ResellerClubContacts.NoCompany, ResellerClubContacts.WireCompany(person));
        Assert.Equal("Example Ltd", ResellerClubContacts.WireCompany(company));
        Assert.Null(ResellerClubContacts.OrganizationOf(null));
        Assert.Null(ResellerClubContacts.OrganizationOf("  "));
        Assert.Null(ResellerClubContacts.OrganizationOf("not applicable"));
        Assert.Equal("Example Ltd", ResellerClubContacts.OrganizationOf(" Example Ltd "));
    }

    /// <summary>The one name field is split at its first space, and a single word is a first name only.</summary>
    [Fact]
    public void SplitName_SplitsAtTheFirstSpace()
    {
        Assert.Equal(("Ada", "Sample"), ResellerClubContacts.SplitName(" Ada Sample "));
        Assert.Equal(("Ada", "van Sample"), ResellerClubContacts.SplitName("Ada van Sample"));
        Assert.Equal(("Ada", string.Empty), ResellerClubContacts.SplitName("Ada"));
        Assert.Equal((string.Empty, string.Empty), ResellerClubContacts.SplitName(" "));
    }

    /// <summary>The name is written as one field.</summary>
    [Fact]
    public void FullName_JoinsTheFirstAndLastName()
    {
        Assert.Equal("Ada Sample", ResellerClubContacts.FullName(FakeResellerClub.SampleContact()));
    }

    /// <summary>A role contact is checked like the registrant, and a role with no contact needs no check.</summary>
    [Fact]
    public void IsComplete_WithRoleContacts_ChecksEveryContactTheHostSent()
    {
        var contact = FakeResellerClub.SampleContact();
        var broken = contact with { Country = "USA" };

        Assert.True(ResellerClubContacts.IsComplete(contact, RegistrarRoleContacts.None));
        Assert.True(ResellerClubContacts.IsComplete(contact, new RegistrarRoleContacts(contact, null, contact)));
        Assert.False(ResellerClubContacts.IsComplete(contact, new RegistrarRoleContacts(broken, null, null)));
        Assert.False(ResellerClubContacts.IsComplete(contact, new RegistrarRoleContacts(null, broken, null)));
        Assert.False(ResellerClubContacts.IsComplete(contact, new RegistrarRoleContacts(null, null, broken)));
        Assert.False(ResellerClubContacts.IsComplete(broken, RegistrarRoleContacts.None));
    }
}
