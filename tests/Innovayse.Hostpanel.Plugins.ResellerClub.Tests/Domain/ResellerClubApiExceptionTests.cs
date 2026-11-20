using Innovayse.Hostpanel.Plugins.ResellerClub.Domain;
using Innovayse.Hostpanel.Plugins.ResellerClub.Domain.Enums;

namespace Innovayse.Hostpanel.Plugins.ResellerClub.Tests.Domain;

/// <summary>The typed failure of an answer that leaves the outcome unknown.</summary>
public sealed class ResellerClubApiExceptionTests
{
    /// <summary>A fault that belongs to no single call has no path, and its message names only the fault.</summary>
    [Fact]
    public void Unusable_WithoutAPath_HasNoPathAndNamesOnlyTheFault()
    {
        var failure = ResellerClubApiException.Unusable(ResellerClubApiFault.StateNotReported);

        Assert.Null(failure.Path);
        Assert.Equal(ResellerClubApiFault.StateNotReported, failure.Fault);
        Assert.Equal("ResellerClub failed with HTTP 200: StateNotReported.", failure.Message);
    }

    /// <summary>A fault of one call names that call's path in its message.</summary>
    [Fact]
    public void Unusable_WithAPath_NamesThePath()
    {
        var failure = ResellerClubApiException.Unusable("domains/details.json", ResellerClubApiFault.NotJson);

        Assert.Equal("domains/details.json", failure.Path);
        Assert.Equal("ResellerClub domains/details.json failed with HTTP 200: NotJson.", failure.Message);
    }
}
