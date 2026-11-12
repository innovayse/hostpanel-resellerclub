namespace Innovayse.Hostpanel.Plugins.ResellerClub.Domain.Enums;

/// <summary>
/// Where a domain order stands at ResellerClub, one value for each current order status the knowledge base documents.
/// The values start at 1 and 0 is not valid.
/// </summary>
public enum ResellerClubDomainStatus
{
    /// <summary>The domain is registered and in service.</summary>
    Active = 1,

    /// <summary>
    /// ResellerClub accepted the order but has not finished it, as for a transfer in that waits for the other
    /// registrar.
    /// </summary>
    Pending = 2,

    /// <summary>The registrar suspended the order, so the domain is not in service and cannot be changed.</summary>
    Suspended = 3,

    /// <summary>
    /// The domain was deleted and can still be restored for a fee; it is held by the registry and cannot be changed.
    /// </summary>
    PendingDeleteRestorable = 4,

    /// <summary>The order was deleted: the account no longer holds the domain.</summary>
    Deleted = 5,

    /// <summary>The order was archived: the account no longer holds the domain.</summary>
    Archived = 6,
}
