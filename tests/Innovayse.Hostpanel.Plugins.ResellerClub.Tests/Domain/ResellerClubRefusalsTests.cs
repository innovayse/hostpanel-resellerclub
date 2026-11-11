using Hostpanel.Sdk.Plugins.Enums;
using Innovayse.Hostpanel.Plugins.ResellerClub.Domain;

namespace Innovayse.Hostpanel.Plugins.ResellerClub.Tests.Domain;

/// <summary>Classifying the sentences ResellerClub gives for a refused call.</summary>
public sealed class ResellerClubRefusalsTests
{
    /// <summary>The reasons a registration can answer.</summary>
    private static readonly RegistrarRefusalReason[] Registration =
    [
        RegistrarRefusalReason.DomainUnavailable,
        RegistrarRefusalReason.ContactInvalid,
        RegistrarRefusalReason.InsufficientFunds,
    ];

    /// <summary>A sentence is classified by its words, ignoring case.</summary>
    /// <param name="sentence">The sentence.</param>
    /// <param name="expected">The reason.</param>
    [Theory]
    [InlineData("Insufficient Funds in your account", RegistrarRefusalReason.InsufficientFunds)]
    [InlineData("The domain is already registered", RegistrarRefusalReason.DomainUnavailable)]
    [InlineData("Invalid contact details", RegistrarRefusalReason.ContactInvalid)]
    [InlineData("Authentication failed", RegistrarRefusalReason.AccessDenied)]
    public void Classify_ReadsTheWords(string sentence, RegistrarRefusalReason expected)
    {
        Assert.Equal(expected, ResellerClubRefusals.Classify(sentence, [], Registration));
    }

    /// <summary>
    /// A reason the call cannot answer is not chosen, so a sentence about a transfer does not become a refusal of a
    /// registration.
    /// </summary>
    [Fact]
    public void Classify_IgnoresReasonsTheCallCannotAnswer()
    {
        Assert.Null(ResellerClubRefusals.Classify("The authorization code is invalid", [], Registration));
    }

    /// <summary>A sentence that matches nothing is not a refusal.</summary>
    [Fact]
    public void Classify_ForAnUnknownSentence_IsNull()
    {
        Assert.Null(ResellerClubRefusals.Classify("Something odd happened", [], Registration));
        Assert.Null(ResellerClubRefusals.Classify(null, [], Registration));
    }

    /// <summary>
    /// The caller's own values are removed first, so a marker word inside a domain or a company is not read as the
    /// reason.
    /// </summary>
    [Fact]
    public void Classify_RemovesTheCallersValues()
    {
        Assert.Null(
            ResellerClubRefusals.Classify(
                "Failed for insufficient-funds.example.test",
                ["insufficient-funds.example.test"],
                Registration));
        Assert.Equal(
            RegistrarRefusalReason.InsufficientFunds,
            ResellerClubRefusals.Classify(
                "Failed for insufficient-funds.example.test: insufficient funds",
                ["insufficient-funds.example.test"],
                Registration));
    }

    /// <summary>
    /// A caller value shorter than four characters is not removed, so it cannot cut a marker word apart.
    /// </summary>
    [Fact]
    public void Classify_KeepsWordsAroundShortValues()
    {
        Assert.Equal(
            RegistrarRefusalReason.ContactInvalid,
            ResellerClubRefusals.Classify("Invalid contact", ["con"], Registration));
    }
}
