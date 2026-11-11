using Innovayse.Hostpanel.Plugins.ResellerClub.Domain;

namespace Innovayse.Hostpanel.Plugins.ResellerClub.Tests.Domain;

/// <summary>Reading phone numbers in registry form.</summary>
public sealed class ResellerClubPhoneTests
{
    /// <summary>
    /// A number in registry form is split into the country code and the number, and written back the same.
    /// </summary>
    [Fact]
    public void TryParse_SplitsRegistryForm()
    {
        var phone = ResellerClubPhone.TryParse(" +374.77000000 ");

        Assert.NotNull(phone);
        Assert.Equal("374", phone.CountryCode);
        Assert.Equal("77000000", phone.Number);
        Assert.Equal("+374.77000000", phone.Format());
    }

    /// <summary>A number that is not in registry form is not guessed at.</summary>
    /// <param name="text">The text.</param>
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("5550100")]
    [InlineData("+15550100")]
    [InlineData("+1.555")]
    [InlineData("+1234.5550100")]
    [InlineData("+1.555-0100")]
    [InlineData("+1.2.5550100")]
    public void TryParse_RejectsOtherForms(string? text)
    {
        Assert.Null(ResellerClubPhone.TryParse(text));
    }
}
