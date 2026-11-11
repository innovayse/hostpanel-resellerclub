using System.Security.Cryptography;

namespace Innovayse.Hostpanel.Plugins.ResellerClub.Infrastructure;

/// <summary>
/// Makes the password of a customer the plugin creates at ResellerClub. The customer never signs in (the host is the
/// only
/// party that acts on its behalf), so nobody ever sees or types the password; it only has to satisfy the registrar's
/// rules
/// and be unguessable.
/// </summary>
internal static class ResellerClubPasswords
{
    /// <summary>The length of a password; the registrar accepts 8 to 15 characters.</summary>
    private const int Length = 15;

    /// <summary>The upper case letters a password draws from.</summary>
    private const string Upper = "ABCDEFGHJKLMNPQRSTUVWXYZ";

    /// <summary>The lower case letters a password draws from.</summary>
    private const string Lower = "abcdefghijkmnopqrstuvwxyz";

    /// <summary>The digits a password draws from.</summary>
    private const string Digits = "23456789";

    /// <summary>Makes a password with at least one upper case letter, one lower case letter and one digit.</summary>
    /// <returns>The password, drawn from a cryptographic random source.</returns>
    public static string Generate()
    {
        var all = Upper + Lower + Digits;
        var characters = new char[Length];
        characters[0] = Pick(Upper);
        characters[1] = Pick(Lower);
        characters[2] = Pick(Digits);
        for (var index = 3; index < Length; index++)
        {
            characters[index] = Pick(all);
        }

        // Shuffled so the required classes are not always in the first three places.
        for (var index = Length - 1; index > 0; index--)
        {
            var other = RandomNumberGenerator.GetInt32(index + 1);
            (characters[index], characters[other]) = (characters[other], characters[index]);
        }

        return new string(characters);
    }

    /// <summary>Picks one character at random.</summary>
    /// <param name="alphabet">The characters to pick from.</param>
    /// <returns>One of them.</returns>
    private static char Pick(string alphabet)
    {
        return alphabet[RandomNumberGenerator.GetInt32(alphabet.Length)];
    }
}
