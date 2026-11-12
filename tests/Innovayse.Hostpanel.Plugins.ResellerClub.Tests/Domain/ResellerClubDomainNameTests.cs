using Innovayse.Hostpanel.Plugins.ResellerClub.Domain;

namespace Innovayse.Hostpanel.Plugins.ResellerClub.Tests.Domain;

/// <summary>Splitting and validating domain names.</summary>
public sealed class ResellerClubDomainNameTests
{
    /// <summary>
    /// A name is split at its first dot, so a top level domain of two labels stays whole, and is written in lower case.
    /// </summary>
    [Fact]
    public void TryParse_SplitsAtTheFirstDotAndLowersTheCase()
    {
        var name = ResellerClubDomainName.TryParse(" Example.CO.uk. ");

        Assert.NotNull(name);
        Assert.Equal("example", name.Label);
        Assert.Equal("co.uk", name.Tld);
        Assert.Equal("example.co.uk", name.FullName);
    }

    /// <summary>Texts that are not host names have no value.</summary>
    /// <param name="text">The text.</param>
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("single")]
    [InlineData("not a domain.test")]
    [InlineData("-bad.example.test")]
    [InlineData("bad-.example.test")]
    [InlineData("a..test")]
    [InlineData("under_score.test")]
    public void TryParse_RejectsWhatIsNotAHostName(string? text)
    {
        Assert.Null(ResellerClubDomainName.TryParse(text));
        Assert.False(ResellerClubDomainName.IsValid(text));
    }

    /// <summary>A label over 63 characters is refused.</summary>
    [Fact]
    public void TryParse_RejectsALabelThatIsTooLong()
    {
        Assert.Null(ResellerClubDomainName.TryParse(new string('a', 64) + ".test"));
        Assert.NotNull(ResellerClubDomainName.TryParse(new string('a', 63) + ".test"));
    }
}
