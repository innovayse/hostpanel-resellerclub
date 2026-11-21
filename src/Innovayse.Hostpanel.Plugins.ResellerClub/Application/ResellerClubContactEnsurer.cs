using Hostpanel.Sdk.Plugins.Registrar;
using Innovayse.Hostpanel.Plugins.ResellerClub.Application.Interfaces;
using Innovayse.Hostpanel.Plugins.ResellerClub.Domain;
using Innovayse.Hostpanel.Plugins.ResellerClub.Domain.Enums;

namespace Innovayse.Hostpanel.Plugins.ResellerClub.Application;

/// <summary>
/// Finds or stores the ResellerClub contacts of a domain, one per role. A registration, a transfer and a contact change
/// all need the same four ids, so the work is written once here. Two roles that hold the same details share one stored
/// contact, so a plain order, with no role contacts, still stores one contact and uses its id four times.
/// </summary>
internal static class ResellerClubContactEnsurer
{
    /// <summary>Finds or stores the contacts of every role for a customer.</summary>
    /// <param name="api">The client.</param>
    /// <param name="customerId">The registrar's id of the customer the contacts belong to.</param>
    /// <param name="registrant">The registrant contact.</param>
    /// <param name="roles">
    /// The administrative, technical and billing contacts the host sent; a role with none takes the registrant.
    /// </param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The ids of the contacts, one per role, or the failure of the first call that did not succeed.</returns>
    public static async Task<ResellerClubResult<ResellerClubContactIds>> EnsureAsync(
        IResellerClubApi api,
        string customerId,
        RegistrarContact registrant,
        RegistrarRoleContacts roles,
        CancellationToken ct)
    {
        var stored = new List<(RegistrarContact Contact, string Id)>();
        var ids = new List<string>();
        RegistrarContact[] wanted =
        [
            registrant,
            roles.AdminOr(registrant),
            roles.TechnicalOr(registrant),
            roles.BillingOr(registrant),
        ];
        foreach (var contact in wanted)
        {
            var id = await EnsureOneAsync(api, customerId, contact, stored, ct);
            if (id.Outcome != ResellerClubOutcome.Ok)
            {
                return ResellerClubResult<ResellerClubContactIds>.Unfinished(id);
            }

            ids.Add(id.Value);
        }

        var contacts = new ResellerClubContactIds(ids[0], ids[1], ids[2], ids[3]);
        return ResellerClubResult<ResellerClubContactIds>.Ok(contacts);
    }

    /// <summary>Finds or stores one contact, reusing the id of an equal one found earlier in the call.</summary>
    /// <param name="api">The client.</param>
    /// <param name="customerId">The registrar's id of the customer the contact belongs to.</param>
    /// <param name="contact">The contact.</param>
    /// <param name="stored">The contacts this call already found or stored, with their ids.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The registrar's id of the contact.</returns>
    private static async Task<ResellerClubResult<string>> EnsureOneAsync(
        IResellerClubApi api,
        string customerId,
        RegistrarContact contact,
        List<(RegistrarContact Contact, string Id)> stored,
        CancellationToken ct)
    {
        foreach (var (held, id) in stored)
        {
            if (ResellerClubContacts.AreSame(held, contact))
            {
                return ResellerClubResult<string>.Ok(id);
            }
        }

        // A repeat after a lost answer finds the contact the first attempt stored instead of storing another.
        var ensured = await api.EnsureContactAsync(customerId, contact, ct);
        if (ensured.Outcome == ResellerClubOutcome.Ok)
        {
            stored.Add((contact, ensured.Value));
        }

        return ensured;
    }
}
