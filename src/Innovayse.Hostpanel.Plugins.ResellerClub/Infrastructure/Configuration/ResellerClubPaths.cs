namespace Innovayse.Hostpanel.Plugins.ResellerClub.Infrastructure.Configuration;

/// <summary>
/// The paths of the ResellerClub HTTP API calls the plugin makes, relative to the API address. Every path is an
/// assumption to confirm in the sandbox (see the README).
/// </summary>
internal static class ResellerClubPaths
{
    /// <summary>Searches the domain orders of the account.</summary>
    public const string DomainSearch = "domains/search.json";

    /// <summary>Asks whether names can be registered.</summary>
    public const string DomainAvailable = "domains/available.json";

    /// <summary>Reads one domain order.</summary>
    public const string DomainDetails = "domains/details.json";

    /// <summary>Registers a domain.</summary>
    public const string DomainRegister = "domains/register.json";

    /// <summary>Starts an incoming transfer.</summary>
    public const string DomainTransfer = "domains/transfer.json";

    /// <summary>Renews a domain.</summary>
    public const string DomainRenew = "domains/renew.json";

    /// <summary>Replaces the nameservers of a domain.</summary>
    public const string DomainModifyNameservers = "domains/modify-ns.json";

    /// <summary>Switches the transfer lock of a domain on.</summary>
    public const string DomainEnableLock = "domains/enable-theft-protection.json";

    /// <summary>Switches the transfer lock of a domain off.</summary>
    public const string DomainDisableLock = "domains/disable-theft-protection.json";

    /// <summary>Switches WHOIS privacy of a domain.</summary>
    public const string DomainModifyPrivacy = "domains/modify-privacy-protection.json";

    /// <summary>Switches the automatic renewal of a domain.</summary>
    public const string DomainModifyAutoRenew = "domains/modify-auto-renewal-status.json";

    /// <summary>Replaces the contacts of a domain.</summary>
    public const string DomainModifyContact = "domains/modify-contact.json";

    /// <summary>Reads the nameservers a customer's new domains get.</summary>
    public const string CustomerDefaultNameservers = "domains/customer-default-ns.json";

    /// <summary>Searches the customers of the account.</summary>
    public const string CustomerSearch = "customers/search.json";

    /// <summary>Creates a customer.</summary>
    public const string CustomerSignup = "customers/signup.json";

    /// <summary>Stores a contact.</summary>
    public const string ContactAdd = "contacts/add.json";

    /// <summary>Searches the records of one type in a DNS zone.</summary>
    public const string DnsSearchRecords = "dns/manage/search-records.json";

    /// <summary>The path of adding a DNS record; <c>{0}</c> is the record type's path word.</summary>
    public const string DnsAddRecordFormat = "dns/manage/add-{0}-record.json";

    /// <summary>The path of removing a DNS record; <c>{0}</c> is the record type's path word.</summary>
    public const string DnsDeleteRecordFormat = "dns/manage/delete-{0}-record.json";
}
