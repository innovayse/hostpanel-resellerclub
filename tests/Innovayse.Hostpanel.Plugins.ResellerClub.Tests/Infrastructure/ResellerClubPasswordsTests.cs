using Innovayse.Hostpanel.Plugins.ResellerClub.Infrastructure;

namespace Innovayse.Hostpanel.Plugins.ResellerClub.Tests.Infrastructure;

/// <summary>The password of a customer the plugin creates: it fits the registrar's rules and cannot be guessed.</summary>
public sealed class ResellerClubPasswordsTests
{
    /// <summary>The characters the password is drawn from, as the registrar's rules allow them.</summary>
    private const string Alphabet = "ABCDEFGHJKLMNPQRSTUVWXYZabcdefghijkmnopqrstuvwxyz23456789";

    /// <summary>A password has 15 characters, inside the 8 to 15 the registrar accepts.</summary>
    [Fact]
    public void Generate_Password_HasFifteenCharacters()
    {
        Assert.Equal(15, ResellerClubPasswords.Generate().Length);
    }

    /// <summary>A password holds an upper case letter, a lower case letter and a digit, whatever the draw.</summary>
    [Fact]
    public void Generate_ManyPasswords_EachHoldsEveryRequiredClass()
    {
        for (var index = 0; index < 200; index++)
        {
            var password = ResellerClubPasswords.Generate();

            Assert.Contains(password, char.IsUpper);
            Assert.Contains(password, char.IsLower);
            Assert.Contains(password, char.IsDigit);
        }
    }

    /// <summary>A password uses only the characters of the alphabet, which has none that is easy to misread.</summary>
    [Fact]
    public void Generate_Password_UsesOnlyTheAlphabet()
    {
        var password = ResellerClubPasswords.Generate();

        Assert.All(password, character => Assert.Contains(character, Alphabet));
    }

    /// <summary>Two passwords differ, so the password is not a constant.</summary>
    [Fact]
    public void Generate_TwoPasswords_Differ()
    {
        Assert.NotEqual(ResellerClubPasswords.Generate(), ResellerClubPasswords.Generate());
    }
}
