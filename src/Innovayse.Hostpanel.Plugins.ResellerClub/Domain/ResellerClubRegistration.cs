namespace Innovayse.Hostpanel.Plugins.ResellerClub.Domain;

/// <summary>
/// What the registrar needs to register a domain: the customer and the contact it belongs to are already created.
/// </summary>
/// <param name="DomainName">The fully qualified domain name, in lower case.</param>
/// <param name="Years">The registration period in years; at least 1.</param>
/// <param name="WhoisPrivacy"><see langword="true"/> to hide the registrant in the public record.</param>
/// <param name="AutoRenew"><see langword="true"/> to let the registrar renew the domain by itself.</param>
/// <param name="Nameservers">The nameservers to delegate to, in order; never empty.</param>
/// <param name="CustomerId">The registrar's id of the customer that owns the domain.</param>
/// <param name="ContactId">
/// The registrar's id of the contact used for the registrant, administrative, technical and billing roles.
/// </param>
public sealed record ResellerClubRegistration(
    string DomainName,
    int Years,
    bool WhoisPrivacy,
    bool AutoRenew,
    IReadOnlyList<string> Nameservers,
    string CustomerId,
    string ContactId);
