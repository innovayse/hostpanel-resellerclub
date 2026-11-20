using Hostpanel.Sdk.Plugins.Enums;
using Innovayse.Hostpanel.Plugins.ResellerClub.Application;
using Innovayse.Hostpanel.Plugins.ResellerClub.Domain;
using Innovayse.Hostpanel.Plugins.ResellerClub.Domain.Enums;
using Innovayse.Hostpanel.Plugins.ResellerClub.Tests.Support;

namespace Innovayse.Hostpanel.Plugins.ResellerClub.Tests.Application;

/// <summary>What the status of a held order means for an operation that needs the domain in service.</summary>
public sealed class ResellerClubDomainLoaderTests
{
    /// <summary>Builds an order in a status.</summary>
    /// <param name="status">Where the order stands.</param>
    /// <returns>The order as the registrar holds it.</returns>
    private static ResellerClubDomain OrderIn(ResellerClubDomainStatus status)
    {
        return new ResellerClubDomain(
            "123",
            "example.test",
            status,
            null,
            null,
            null,
            null,
            [],
            null,
            null,
            FakeResellerClub.SampleContact());
    }

    /// <summary>An order that is active or still pending is in service and passes through unchanged.</summary>
    /// <param name="status">Where the order stands.</param>
    [Theory]
    [InlineData(ResellerClubDomainStatus.Active)]
    [InlineData(ResellerClubDomainStatus.Pending)]
    public void InService_ActiveOrPendingOrder_PassesThrough(ResellerClubDomainStatus status)
    {
        var held = ResellerClubResult<ResellerClubDomain>.Ok(OrderIn(status));

        var result = ResellerClubDomainLoader.InService(held);

        Assert.Equal(ResellerClubOutcome.Ok, result.Outcome);
        Assert.Equal(status, result.Value.Status);
    }

    /// <summary>A deleted or archived order is a domain the account does not hold.</summary>
    /// <param name="status">Where the order stands.</param>
    [Theory]
    [InlineData(ResellerClubDomainStatus.Deleted)]
    [InlineData(ResellerClubDomainStatus.Archived)]
    public void InService_DeletedOrArchivedOrder_IsNotFound(ResellerClubDomainStatus status)
    {
        var result = ResellerClubDomainLoader.InService(ResellerClubResult<ResellerClubDomain>.Ok(OrderIn(status)));

        Assert.Equal(ResellerClubOutcome.NotFound, result.Outcome);
    }

    /// <summary>A suspended order and one in the redemption period exist but cannot be changed: refused as other.</summary>
    /// <param name="status">Where the order stands.</param>
    [Theory]
    [InlineData(ResellerClubDomainStatus.Suspended)]
    [InlineData(ResellerClubDomainStatus.PendingDeleteRestorable)]
    public void InService_SuspendedOrRedemptionOrder_IsRefusedAsOther(ResellerClubDomainStatus status)
    {
        var result = ResellerClubDomainLoader.InService(ResellerClubResult<ResellerClubDomain>.Ok(OrderIn(status)));

        Assert.Equal(ResellerClubOutcome.Refused, result.Outcome);
        Assert.Equal(RegistrarRefusalReason.Other, result.Refusal);
    }

    /// <summary>An answer that is not an order, here nothing found, is handed back as it is.</summary>
    [Fact]
    public void InService_NothingFound_IsHandedBack()
    {
        var result = ResellerClubDomainLoader.InService(ResellerClubResult<ResellerClubDomain>.NotFound());

        Assert.Equal(ResellerClubOutcome.NotFound, result.Outcome);
    }

    /// <summary>Only a deleted and an archived order are gone.</summary>
    [Fact]
    public void IsGone_EveryStatus_IsTrueForDeletedAndArchivedOnly()
    {
        var gone = Enum.GetValues<ResellerClubDomainStatus>().Where(ResellerClubDomainLoader.IsGone).ToList();

        Assert.Equal(
            new[] { ResellerClubDomainStatus.Deleted, ResellerClubDomainStatus.Archived }.Order(),
            gone.Order());
    }
}
