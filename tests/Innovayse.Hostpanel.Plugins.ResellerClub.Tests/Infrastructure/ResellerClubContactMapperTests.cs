using System.Text.Json;
using Innovayse.Hostpanel.Plugins.ResellerClub.Infrastructure;
using Innovayse.Hostpanel.Plugins.ResellerClub.Infrastructure.Json;
using Innovayse.Hostpanel.Plugins.ResellerClub.Tests.Support;

namespace Innovayse.Hostpanel.Plugins.ResellerClub.Tests.Infrastructure;

/// <summary>The one place a contact is turned into ResellerClub's fields and read back from its answers.</summary>
public sealed class ResellerClubContactMapperTests
{
    /// <summary>A contact as the details answer of a domain writes it.</summary>
    private const string DetailsContact = """
        {"name":"Ada Sample","company":"Not Applicable","emailaddr":"owner@example.test",
         "address1":"1 Example Street","city":"Example City","state":"Example State","country":"US",
         "zip":"00000","telnocc":"1","telno":"5550100"}
        """;

    /// <summary>Reads a JSON text into the view.</summary>
    /// <param name="json">The JSON text.</param>
    /// <returns>The view of its root.</returns>
    private static ResellerClubJsonObject View(string json)
    {
        using var document = JsonDocument.Parse(json);
        return new ResellerClubJsonObject(document.RootElement.Clone());
    }

    /// <summary>A private person is written with the registrar's placeholder company and a split phone number.</summary>
    [Fact]
    public void ToFields_PrivatePerson_IsWrittenWithThePlaceholderCompanyAndASplitPhone()
    {
        var fields = ResellerClubContactMapper.ToFields(FakeResellerClub.SampleContact())
            .ToDictionary(field => field.Key, field => field.Value);

        Assert.Equal("Ada Sample", fields["name"]);
        Assert.Equal("Not Applicable", fields["company"]);
        Assert.Equal("owner@example.test", fields["email"]);
        Assert.Equal("1 Example Street", fields["address-line-1"]);
        Assert.Equal("Example City", fields["city"]);
        Assert.Equal("Example State", fields["state"]);
        Assert.Equal("US", fields["country"]);
        Assert.Equal("00000", fields["zipcode"]);
        Assert.Equal("1", fields["phone-cc"]);
        Assert.Equal("5550100", fields["phone"]);
        Assert.False(fields.ContainsKey("address-line-2"));
    }

    /// <summary>An organization and a second address line are sent, and the country is written in upper case.</summary>
    [Fact]
    public void ToFields_OrganizationAndSecondLine_AreSentWithAnUpperCaseCountry()
    {
        var contact = FakeResellerClub.SampleContact() with
        {
            Organization = "  Example Ltd ",
            Address2 = " Floor 2 ",
            Country = "us",
        };

        var fields = ResellerClubContactMapper.ToFields(contact).ToDictionary(field => field.Key, field => field.Value);

        Assert.Equal("Example Ltd", fields["company"]);
        Assert.Equal("Floor 2", fields["address-line-2"]);
        Assert.Equal("US", fields["country"]);
    }

    /// <summary>A phone number that is not in registry form is a fault of the caller, never split by guesswork.</summary>
    [Fact]
    public void ToFields_PhoneNotInRegistryForm_Throws()
    {
        var contact = FakeResellerClub.SampleContact() with { Phone = "555 0100" };

        Assert.Throws<ArgumentException>(() => ResellerClubContactMapper.ToFields(contact));
    }

    /// <summary>The contact member of a details answer is read back into the host's shape.</summary>
    [Fact]
    public void FromWire_DetailsContact_IsReadBack()
    {
        var contact = ResellerClubContactMapper.FromWire(View(DetailsContact), string.Empty);

        Assert.Equal(FakeResellerClub.SampleContact(), contact);
    }

    /// <summary>A row of a contact search, whose members carry a prefix, is read the same way.</summary>
    [Fact]
    public void FromWire_SearchRowWithThePrefix_IsReadBack()
    {
        const string row = """
            {"contact.name":"Ada Sample","contact.company":"Example Ltd","contact.emailaddr":"owner@example.test",
             "contact.address1":"1 Example Street","contact.address2":"Floor 2","contact.city":"Example City",
             "contact.state":"Example State","contact.country":"US","contact.zip":"00000",
             "contact.telnocc":"1","contact.telno":"5550100"}
            """;

        var contact = ResellerClubContactMapper.FromWire(View(row), "contact.");

        Assert.Equal("Example Ltd", contact?.Organization);
        Assert.Equal("Floor 2", contact?.Address2);
        Assert.Equal("+1.5550100", contact?.Phone);
    }

    /// <summary>A contact with neither a name nor an e-mail address is no contact.</summary>
    [Fact]
    public void FromWire_NoNameAndNoEmail_IsNull()
    {
        Assert.Null(ResellerClubContactMapper.FromWire(View("""{"city":"Example City"}"""), string.Empty));
    }

    /// <summary>A phone number with a missing part reads as no phone number, not as a half one.</summary>
    [Fact]
    public void FromWire_PhoneWithoutItsNumber_ReadsAsNoPhone()
    {
        var contact = ResellerClubContactMapper.FromWire(
            View("""{"name":"Ada Sample","emailaddr":"owner@example.test","telnocc":"1"}"""),
            string.Empty);

        Assert.Equal(string.Empty, contact?.Phone);
    }

    /// <summary>A single word name is a first name with an empty last name.</summary>
    [Fact]
    public void FromWire_SingleWordName_HasAnEmptyLastName()
    {
        var contact = ResellerClubContactMapper.FromWire(View("""{"name":"Ada"}"""), string.Empty);

        Assert.Equal("Ada", contact?.FirstName);
        Assert.Equal(string.Empty, contact?.LastName);
    }
}
