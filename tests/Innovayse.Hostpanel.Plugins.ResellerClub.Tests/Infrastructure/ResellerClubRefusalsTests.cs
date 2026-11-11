using Hostpanel.Sdk.Plugins.Enums;
using Innovayse.Hostpanel.Plugins.ResellerClub.Infrastructure;
using Innovayse.Hostpanel.Plugins.ResellerClub.Tests.Support;

namespace Innovayse.Hostpanel.Plugins.ResellerClub.Tests.Infrastructure;

/// <summary>
/// Classifying the sentences ResellerClub gives for a failed call: only a whole sentence the vendor documents counts.
/// </summary>
public sealed class ResellerClubRefusalsTests
{
    /// <summary>The documented whitelist sentence is access denied, in any case, with or without a full stop.</summary>
    /// <param name="sentence">The sentence.</param>
    [Theory]
    [InlineData(FakeResellerClub.NotWhitelistedSentence)]
    [InlineData("Access Denied. You are not allowed to perform this action.")]
    [InlineData("  access denied. you are not allowed to perform this action  ")]
    public void Classify_ForTheDocumentedSentence_IsAccessDenied(string sentence)
    {
        Assert.Equal(RegistrarRefusalReason.AccessDenied, ResellerClubRefusals.Classify(sentence));
    }

    /// <summary>
    /// A word found inside a longer sentence proves nothing, because the registrar may echo what the caller sent, so
    /// the sentence is not a refusal. This includes a short value such as a name, a state or a code.
    /// </summary>
    /// <param name="sentence">The sentence.</param>
    [Theory]
    [InlineData("Insufficient funds in your account")]
    [InlineData("The domain is already registered")]
    [InlineData("Invalid contact details")]
    [InlineData("Authentication failed")]
    [InlineData("Invalid contact: Zip")]
    [InlineData("Failed for estate-records.example.test")]
    [InlineData("Failed for insufficient-funds.example.test")]
    [InlineData("Access Denied. You are not allowed to perform this action: unrelated.example.test")]
    [InlineData("Request 5551234 failed. Access Denied. You are not allowed to perform this action")]
    public void Classify_ForAnyOtherSentence_IsNull(string sentence)
    {
        Assert.Null(ResellerClubRefusals.Classify(sentence));
    }

    /// <summary>A missing or empty sentence is not a refusal.</summary>
    [Fact]
    public void Classify_ForNoSentence_IsNull()
    {
        Assert.Null(ResellerClubRefusals.Classify(null));
        Assert.Null(ResellerClubRefusals.Classify(string.Empty));
    }
}
