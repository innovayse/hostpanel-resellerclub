using Hostpanel.Sdk.Plugins.Registrar;
using Innovayse.Hostpanel.Plugins.ResellerClub.Domain.Enums;

namespace Innovayse.Hostpanel.Plugins.ResellerClub.Domain;

/// <summary>
/// A domain order the reseller account holds at ResellerClub, as the plugin needs to see it. A member the registrar did
/// not report is <see langword="null"/>, and an operation that depends on it throws instead of guessing. The
/// authorization code and the contact are secrets: they are SDK types that print masked.
/// </summary>
/// <param name="OrderId">The registrar's order id, which is also the reference the host keeps for the domain.</param>
/// <param name="Name">The domain name, in lower case.</param>
/// <param name="Status">Where the order stands.</param>
/// <param name="ExpiresAt">
/// When the registration ends, or <see langword="null"/> when the registrar did not say.
/// </param>
/// <param name="AutoRenew">
/// <see langword="true"/> when the registrar renews the domain by itself, or <see langword="null"/> when it did not
/// say.
/// </param>
/// <param name="WhoisPrivacy">
/// <see langword="true"/> when the registrant is hidden in the public record, or <see langword="null"/> when the
/// registrar did not say.
/// </param>
/// <param name="RegistrarLock">
/// <see langword="true"/> when the domain is locked against transfer, or <see langword="null"/> when the registrar did
/// not say.
/// </param>
/// <param name="Nameservers">The nameservers the domain delegates to, in order.</param>
/// <param name="CustomerId">
/// The registrar's id of the customer the order belongs to, or <see langword="null"/> when it did not say.
/// </param>
/// <param name="EppCode">
/// The authorization code, or <see langword="null"/> when the registrar did not reveal one. Secret.
/// </param>
/// <param name="Registrant">
/// The registrant contact, or <see langword="null"/> when the registrar did not report one. Personal data.
/// </param>
public sealed record ResellerClubDomain(
    string OrderId,
    string Name,
    ResellerClubDomainStatus Status,
    DateTimeOffset? ExpiresAt,
    bool? AutoRenew,
    bool? WhoisPrivacy,
    bool? RegistrarLock,
    IReadOnlyList<string> Nameservers,
    string? CustomerId,
    RegistrarEppCode? EppCode,
    RegistrarContact? Registrant);
