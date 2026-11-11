namespace Innovayse.Hostpanel.Plugins.ResellerClub.Domain.Enums;

/// <summary>Where a domain order stands at ResellerClub. The values start at 1 and 0 is not valid.</summary>
public enum ResellerClubDomainStatus
{
    /// <summary>The domain is registered and in service.</summary>
    Active = 1,

    /// <summary>
    /// ResellerClub accepted the order but has not finished it, as for a transfer in that waits for the other
    /// registrar.
    /// </summary>
    Pending = 2,
}
