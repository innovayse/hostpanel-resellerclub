using Hostpanel.Sdk.Plugins.Enums;
using Hostpanel.Sdk.Plugins.Registrar;
using Innovayse.Hostpanel.Plugins.ResellerClub.Domain;

namespace Innovayse.Hostpanel.Plugins.ResellerClub.Application.Interfaces;

/// <summary>
/// The calls the plugin makes to one ResellerClub reseller account. Every call answers a result: a refusal ResellerClub
/// gave for a clear reason is a result, and anything the plugin cannot interpret (an outage, an answer that is not
/// ResellerClub's API, a sentence it does not recognise) is an exception, because the outcome is then unknown.
/// </summary>
public interface IResellerClubApi
{
    /// <summary>Counts the domain orders the account holds. It also proves that the credentials work.</summary>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The number of orders, or a refusal when the credentials are not accepted.</returns>
    Task<ResellerClubResult<int>> CountDomainsAsync(CancellationToken ct);

    /// <summary>Asks whether a name can be registered now.</summary>
    /// <param name="name">The name to check.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>
    /// <see langword="true"/> when the name is free, <see langword="false"/> when it is taken; a refusal for a top
    /// level domain the registrar does not sell.
    /// </returns>
    Task<ResellerClubResult<bool>> CheckAvailabilityAsync(ResellerClubDomainName name, CancellationToken ct);

    /// <summary>Finds the order of a domain the account holds.</summary>
    /// <param name="domainName">The fully qualified domain name, in lower case.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>
    /// The order id, or <see cref="Domain.Enums.ResellerClubOutcome.NotFound"/> when the account holds no such domain.
    /// </returns>
    Task<ResellerClubResult<string>> FindOrderIdAsync(string domainName, CancellationToken ct);

    /// <summary>Reads one domain order.</summary>
    /// <param name="orderId">The registrar's order id.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The order as the registrar reports it.</returns>
    Task<ResellerClubResult<ResellerClubDomain>> GetDomainAsync(string orderId, CancellationToken ct);

    /// <summary>
    /// Finds the customer a contact belongs to, or creates one. A customer is how the registrar groups domains and
    /// contacts.
    /// </summary>
    /// <param name="contact">The registrant; the customer is identified by its e-mail address.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The registrar's id of the customer.</returns>
    Task<ResellerClubResult<string>> EnsureCustomerAsync(RegistrarContact contact, CancellationToken ct);

    /// <summary>
    /// Finds the contact a customer already holds with exactly these details, or stores one. A repeat after a lost
    /// answer therefore finds the contact the first attempt stored instead of storing another.
    /// </summary>
    /// <param name="customerId">The registrar's id of the customer.</param>
    /// <param name="contact">The contact to find or store.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The registrar's id of the contact.</returns>
    Task<ResellerClubResult<string>> EnsureContactAsync(
        string customerId,
        RegistrarContact contact,
        CancellationToken ct);

    /// <summary>Reads the nameservers the registrar gives a customer's new domains.</summary>
    /// <param name="customerId">The registrar's id of the customer.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The nameservers, in order; never empty.</returns>
    Task<ResellerClubResult<IReadOnlyList<string>>> GetDefaultNameserversAsync(string customerId, CancellationToken ct);

    /// <summary>Registers a domain and charges the reseller account.</summary>
    /// <param name="registration">What to register.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The registrar's order id.</returns>
    Task<ResellerClubResult<string>> RegisterAsync(ResellerClubRegistration registration, CancellationToken ct);

    /// <summary>Starts an incoming transfer and charges the reseller account.</summary>
    /// <param name="transfer">What to transfer.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The registrar's order id.</returns>
    Task<ResellerClubResult<string>> TransferAsync(ResellerClubTransferOrder transfer, CancellationToken ct);

    /// <summary>Cancels an incoming transfer that still awaits approval.</summary>
    /// <param name="orderId">The registrar's order id of the transfer.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>Accepted, or the reason the registrar refused.</returns>
    Task<ResellerClubResult> CancelTransferAsync(string orderId, CancellationToken ct);

    /// <summary>Renews a domain for more years and charges the reseller account.</summary>
    /// <param name="orderId">The registrar's order id.</param>
    /// <param name="years">The number of years to add; at least 1.</param>
    /// <param name="expiresAt">
    /// The expiry the registrar holds now; the registrar refuses the renewal when it differs, so a renewal cannot be
    /// applied twice.
    /// </param>
    /// <param name="autoRenew">
    /// The automatic renewal setting the order has now. The registrar requires the field, and sending the order's own
    /// value keeps a renewal from changing that setting.
    /// </param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>Accepted, or the reason the registrar refused.</returns>
    Task<ResellerClubResult> RenewAsync(
        string orderId,
        int years,
        DateTimeOffset expiresAt,
        bool autoRenew,
        CancellationToken ct);

    /// <summary>Replaces the nameservers of a domain.</summary>
    /// <param name="orderId">The registrar's order id.</param>
    /// <param name="nameservers">The complete list, in order.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>Accepted, or the reason the registrar refused.</returns>
    Task<ResellerClubResult> SetNameserversAsync(
        string orderId,
        IReadOnlyList<string> nameservers,
        CancellationToken ct);

    /// <summary>Switches the transfer lock of a domain.</summary>
    /// <param name="orderId">The registrar's order id.</param>
    /// <param name="enabled"><see langword="true"/> to lock the domain.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>Accepted, or the reason the registrar refused.</returns>
    Task<ResellerClubResult> SetRegistrarLockAsync(string orderId, bool enabled, CancellationToken ct);

    /// <summary>Switches WHOIS privacy of a domain.</summary>
    /// <param name="orderId">The registrar's order id.</param>
    /// <param name="enabled"><see langword="true"/> to hide the registrant.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>Accepted, or the reason the registrar refused.</returns>
    Task<ResellerClubResult> SetWhoisPrivacyAsync(string orderId, bool enabled, CancellationToken ct);

    /// <summary>Switches the automatic renewal of a domain.</summary>
    /// <param name="orderId">The registrar's order id.</param>
    /// <param name="enabled"><see langword="true"/> to let the registrar renew the domain.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>Accepted, or the reason the registrar refused.</returns>
    Task<ResellerClubResult> SetAutoRenewAsync(string orderId, bool enabled, CancellationToken ct);

    /// <summary>
    /// Points the registrant, administrative, technical and billing roles of a domain at stored contacts.
    /// </summary>
    /// <param name="orderId">The registrar's order id.</param>
    /// <param name="contacts">The registrar's ids of the contacts, one per role.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>Accepted, or the reason the registrar refused.</returns>
    Task<ResellerClubResult> ReplaceContactsAsync(
        string orderId,
        ResellerClubContactIds contacts,
        CancellationToken ct);

    /// <summary>Reads the records of one type in the DNS zone of a domain.</summary>
    /// <param name="domainName">The fully qualified domain name.</param>
    /// <param name="type">A type the plugin supports.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The records, without an id; empty when the zone has none of that type.</returns>
    Task<ResellerClubResult<IReadOnlyList<RegistrarDnsRecord>>> ListDnsRecordsAsync(
        string domainName,
        RegistrarDnsRecordType type,
        CancellationToken ct);

    /// <summary>Adds a record to the DNS zone of a domain.</summary>
    /// <param name="domainName">The fully qualified domain name.</param>
    /// <param name="record">A well formed record of a supported type.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>Accepted, or the reason the registrar refused.</returns>
    Task<ResellerClubResult> AddDnsRecordAsync(string domainName, RegistrarDnsRecord record, CancellationToken ct);

    /// <summary>
    /// Changes a record of the DNS zone of a domain in place: its value, its time to live and, for a mail record, its
    /// priority.
    /// </summary>
    /// <param name="domainName">The fully qualified domain name.</param>
    /// <param name="held">The record as the zone holds it now.</param>
    /// <param name="wanted">The record with the value, the time to live and the priority that are wanted.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>Accepted, or the reason the registrar refused.</returns>
    Task<ResellerClubResult> UpdateDnsRecordAsync(
        string domainName,
        RegistrarDnsRecord held,
        RegistrarDnsRecord wanted,
        CancellationToken ct);

    /// <summary>Removes a record from the DNS zone of a domain.</summary>
    /// <param name="domainName">The fully qualified domain name.</param>
    /// <param name="record">A record of a supported type, found by its host and value.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>Accepted, or the reason the registrar refused.</returns>
    Task<ResellerClubResult> DeleteDnsRecordAsync(string domainName, RegistrarDnsRecord record, CancellationToken ct);

    /// <summary>Reads what the registrar charges the reseller for each top level domain.</summary>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>One entry per top level domain the registrar prices.</returns>
    Task<ResellerClubResult<IReadOnlyList<RegistrarTldPricing>>> GetTldPricingAsync(CancellationToken ct);
}
