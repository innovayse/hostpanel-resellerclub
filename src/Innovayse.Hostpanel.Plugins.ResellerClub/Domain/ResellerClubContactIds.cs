namespace Innovayse.Hostpanel.Plugins.ResellerClub.Domain;

/// <summary>
/// The ResellerClub contacts of a domain, one stored contact id per role. A role the host gave no contact for holds the
/// id of the registrant's contact, so a plain registration uses one id four times.
/// </summary>
/// <param name="Registrant">The registrar's id of the registrant contact.</param>
/// <param name="Administrative">The registrar's id of the administrative contact.</param>
/// <param name="Technical">The registrar's id of the technical contact.</param>
/// <param name="Billing">The registrar's id of the billing contact.</param>
public sealed record ResellerClubContactIds(string Registrant, string Administrative, string Technical, string Billing);
