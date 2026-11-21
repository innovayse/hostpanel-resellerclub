using Hostpanel.Sdk.Plugins.Enums;
using Hostpanel.Sdk.Plugins.Registrar;
using Hostpanel.Sdk.Plugins.Results;
using Innovayse.Hostpanel.Plugins.ResellerClub.Application.Interfaces;
using Innovayse.Hostpanel.Plugins.ResellerClub.Domain;
using Innovayse.Hostpanel.Plugins.ResellerClub.Domain.Enums;
using static Innovayse.Hostpanel.Plugins.ResellerClub.Application.ResellerClubOutcomes;
using ChangeAnswer = Hostpanel.Sdk.Plugins.Results.OperationResult<Hostpanel.Sdk.Plugins.Enums.RegistrarRefusalReason>;

namespace Innovayse.Hostpanel.Plugins.ResellerClub.Application;

/// <summary>
/// The operations that change or read a setting of a domain the account holds: nameservers, the switches, the
/// preparation of an outgoing transfer, the authorization code and the contact. Each reads the state first and writes
/// only when it differs, so a repeat is <see cref="PanelOperationOutcome.AlreadyApplied"/>.
/// </summary>
internal sealed class ResellerClubDomainOperations
{
    /// <summary>Reads what the registrar holds and runs a change on a domain the account holds.</summary>
    private readonly ResellerClubDomainLoader _loader;

    /// <summary>Initializes a new instance of the <see cref="ResellerClubDomainOperations"/> class.</summary>
    /// <param name="loader">Reads what the registrar holds and runs a change on a domain the account holds.</param>
    public ResellerClubDomainOperations(ResellerClubDomainLoader loader)
    {
        _loader = loader;
    }

    /// <summary>Prepares an outgoing transfer: the domain is unlocked.</summary>
    /// <param name="context">The account and the domain.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>Done, already unlocked, nothing found, or a refusal.</returns>
    public Task<OperationResult<RegistrarRefusalReason>> InitiateOutgoingTransferAsync(
        RegistrarDomainContext context,
        CancellationToken ct)
    {
        return SetRegistrarLockAsync(new RegistrarFlagContext(context.Connection, context.Domain, false), ct);
    }

    /// <summary>Reads the authorization code of a domain.</summary>
    /// <param name="context">The account and the domain.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The code, nothing found, or a refusal.</returns>
    /// <exception cref="ResellerClubApiException">
    /// The registrar revealed no code for a domain it holds, which is an unknown state and not a registrar that never
    /// reveals one.
    /// </exception>
    public Task<ValueResult<RegistrarEppCode, RegistrarRefusalReason>> GetEppCodeAsync(
        RegistrarDomainContext context,
        CancellationToken ct)
    {
        return _loader.ReadDomainAsync(
            context.Connection,
            context.Domain,
            (_, domain) => Task.FromResult(EppCodeOf(domain)),
            ct);
    }

    /// <summary>Replaces the nameservers of a domain.</summary>
    /// <param name="context">The account, the domain and the complete list.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>Done, already that list, nothing found, or a refusal.</returns>
    public async Task<OperationResult<RegistrarRefusalReason>> SetNameserversAsync(
        RegistrarNameserversContext context,
        CancellationToken ct)
    {
        var wanted = new List<string>();
        foreach (var nameserver in context.Nameservers)
        {
            var parsed = ResellerClubDomainName.TryParse(nameserver);
            if (parsed is null)
            {
                return ChangeAnswer.Refused(RegistrarRefusalReason.NameserverInvalid);
            }

            wanted.Add(parsed.FullName);
        }

        if (wanted.Count == 0)
        {
            return ChangeAnswer.Refused(RegistrarRefusalReason.NameserverInvalid);
        }

        return await _loader.ChangeDomainAsync(
            context.Connection,
            context.Domain,
            async (api, domain) =>
            {
                if (domain.Nameservers.Select(CanonicalName).SequenceEqual(wanted, StringComparer.Ordinal))
                {
                    return ChangeAnswer.AlreadyDone();
                }

                return Applied(await api.SetNameserversAsync(domain.OrderId, wanted, ct));
            },
            ct);
    }

    /// <summary>Switches the automatic renewal of a domain.</summary>
    /// <param name="context">The account, the domain and the wanted state.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>Done, already in that state, nothing found, or a refusal.</returns>
    public Task<OperationResult<RegistrarRefusalReason>> SetAutoRenewAsync(
        RegistrarFlagContext context,
        CancellationToken ct)
    {
        return SetFlagAsync(
            context,
            domain => domain.AutoRenew,
            (api, orderId, enabled) => api.SetAutoRenewAsync(orderId, enabled, ct),
            ct);
    }

    /// <summary>Switches the WHOIS privacy of a domain.</summary>
    /// <param name="context">The account, the domain and the wanted state.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>Done, already in that state, nothing found, or a refusal.</returns>
    public Task<OperationResult<RegistrarRefusalReason>> SetWhoisPrivacyAsync(
        RegistrarFlagContext context,
        CancellationToken ct)
    {
        return SetFlagAsync(
            context,
            domain => domain.WhoisPrivacy,
            (api, orderId, enabled) => api.SetWhoisPrivacyAsync(orderId, enabled, ct),
            ct);
    }

    /// <summary>Switches the registrar lock of a domain.</summary>
    /// <param name="context">The account, the domain and the wanted state.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>Done, already in that state, nothing found, or a refusal.</returns>
    public Task<OperationResult<RegistrarRefusalReason>> SetRegistrarLockAsync(
        RegistrarFlagContext context,
        CancellationToken ct)
    {
        return SetFlagAsync(
            context,
            domain => domain.RegistrarLock,
            (api, orderId, enabled) => api.SetRegistrarLockAsync(orderId, enabled, ct),
            ct);
    }

    /// <summary>Reads the registrant contact of a domain.</summary>
    /// <param name="context">The account and the domain.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The contact, nothing found, or a refusal.</returns>
    public Task<ValueResult<RegistrarContact, RegistrarRefusalReason>> GetContactAsync(
        RegistrarDomainContext context,
        CancellationToken ct)
    {
        return _loader.ReadDomainAsync(
            context.Connection,
            context.Domain,
            (_, domain) => Task.FromResult(RegistrantOf(domain)),
            ct);
    }

    /// <summary>Replaces the registrant contact of a domain.</summary>
    /// <param name="context">The account, the domain and the contact.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>Done, nothing found, or a refusal. A change is never answered as already applied.</returns>
    /// <exception cref="ResellerClubApiException">The registrar did not report the customer of the order.</exception>
    public async Task<OperationResult<RegistrarRefusalReason>> SetContactAsync(
        RegistrarContactContext context,
        CancellationToken ct)
    {
        if (!ResellerClubContacts.IsComplete(context.Contact, context.RoleContacts))
        {
            return ChangeAnswer.Refused(RegistrarRefusalReason.ContactInvalid);
        }

        // The plugin sends no registry specific attributes, so a change that carries some is refused before a contact
        // is stored, never applied without them.
        if (context.ExtendedAttributes.Count > 0)
        {
            return ChangeAnswer.Refused(RegistrarRefusalReason.Other);
        }

        return await _loader.ChangeDomainAsync(
            context.Connection,
            context.Domain,
            async (api, domain) =>
            {
                // A contact change replaces every role (an empty role takes the registrant), and the order is read back
                // for its registrant only, so the plugin cannot tell whether the four roles already hold the wanted
                // contacts. It always sends the change: the vendor call is idempotent for the same contact ids.
                var customerId = domain.CustomerId ?? throw NotReported();
                var contacts = await ResellerClubContactEnsurer.EnsureAsync(
                    api,
                    customerId,
                    context.Contact,
                    context.RoleContacts,
                    ct);
                if (contacts.Outcome != ResellerClubOutcome.Ok)
                {
                    return NotDone(contacts);
                }

                return Applied(await api.ReplaceContactsAsync(domain.OrderId, contacts.Value, ct));
            },
            ct);
    }

    /// <summary>Reads the authorization code of an order.</summary>
    /// <param name="domain">The order as ResellerClub holds it.</param>
    /// <returns>The code, as a success.</returns>
    /// <exception cref="ResellerClubApiException">
    /// The registrar revealed no code for a domain it holds, which is an unknown state and not a registrar that never
    /// reveals one.
    /// </exception>
    private static ValueResult<RegistrarEppCode, RegistrarRefusalReason> EppCodeOf(ResellerClubDomain domain)
    {
        if (domain.EppCode is not { } code)
        {
            throw NotReported();
        }

        return ValueResult<RegistrarEppCode, RegistrarRefusalReason>.Done(code);
    }

    /// <summary>Reads the registrant contact of an order.</summary>
    /// <param name="domain">The order as ResellerClub holds it.</param>
    /// <returns>The contact, or nothing found when the registrar holds no contact for the order.</returns>
    private static ValueResult<RegistrarContact, RegistrarRefusalReason> RegistrantOf(ResellerClubDomain domain)
    {
        return domain.Registrant is { } contact
            ? ValueResult<RegistrarContact, RegistrarRefusalReason>.Done(contact)
            : ValueResult<RegistrarContact, RegistrarRefusalReason>.NotFound();
    }

    /// <summary>Writes a nameserver the way it is compared: in lower case and without a final dot.</summary>
    /// <param name="nameserver">The nameserver as the registrar reports it.</param>
    /// <returns>The nameserver; the text itself when it is not a host name.</returns>
    private static string CanonicalName(string nameserver)
    {
        return ResellerClubDomainName.TryParse(nameserver)?.FullName ?? nameserver;
    }

    /// <summary>Switches a flag of a domain, doing nothing when the domain is already in the wanted state.</summary>
    /// <param name="context">The account, the domain and the wanted state.</param>
    /// <param name="current">
    /// Reads the flag from the order; <see langword="null"/> when the registrar did not report it.
    /// </param>
    /// <param name="apply">Switches the flag at the registrar.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>Succeeded, already applied, nothing found, or a refusal.</returns>
    /// <exception cref="ResellerClubApiException">
    /// The registrar did not report the current state, so the plugin cannot tell whether a change is needed.
    /// </exception>
    private Task<OperationResult<RegistrarRefusalReason>> SetFlagAsync(
        RegistrarFlagContext context,
        Func<ResellerClubDomain, bool?> current,
        Func<IResellerClubApi, string, bool, Task<ResellerClubResult>> apply,
        CancellationToken ct)
    {
        return _loader.ChangeDomainAsync(
            context.Connection,
            context.Domain,
            async (api, domain) =>
            {
                if (current(domain) is not { } state)
                {
                    throw NotReported();
                }

                return state == context.Enabled
                    ? ChangeAnswer.AlreadyDone()
                    : Applied(await apply(api, domain.OrderId, context.Enabled));
            },
            ct);
    }
}
