using Hostpanel.Sdk.Plugins.Enums;
using Innovayse.Hostpanel.Plugins.ResellerClub.Domain;
using Innovayse.Hostpanel.Plugins.ResellerClub.Domain.Enums;

namespace Innovayse.Hostpanel.Plugins.ResellerClub.Tests.Domain;

/// <summary>The result types of the plugin's own port.</summary>
public sealed class ResellerClubResultTests
{
    /// <summary>A value is readable only from a successful answer.</summary>
    [Fact]
    public void Value_ExistsOnlyForAnOkAnswer()
    {
        Assert.Equal(0, ResellerClubResult<int>.Ok(0).Value);
        Assert.Throws<InvalidOperationException>(() => ResellerClubResult<int>.NotFound().Value);
        Assert.Throws<InvalidOperationException>(
            () => ResellerClubResult<int>.Refused(RegistrarRefusalReason.Other).Value);
    }

    /// <summary>A failure is carried to a result of another type unchanged, and a success cannot be carried.</summary>
    [Fact]
    public void Unfinished_CarriesAFailureOnly()
    {
        var refused = ResellerClubResult<int>.Unfinished(
            ResellerClubResult.Refuse(RegistrarRefusalReason.InsufficientFunds));
        var missing = ResellerClubResult<string>.Unfinished(ResellerClubResult<int>.NotFound());

        Assert.Equal(ResellerClubOutcome.Refused, refused.Outcome);
        Assert.Equal(RegistrarRefusalReason.InsufficientFunds, refused.Refusal);
        Assert.Equal(ResellerClubOutcome.NotFound, missing.Outcome);
        Assert.Throws<InvalidOperationException>(() => ResellerClubResult<int>.Unfinished(ResellerClubResult.Accept()));
    }
}
