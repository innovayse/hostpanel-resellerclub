using Hostpanel.Sdk.Plugins.Enums;
using Hostpanel.Sdk.Plugins.Registrar;
using Hostpanel.Sdk.Plugins.Results;
using Innovayse.Hostpanel.Plugins.ResellerClub.Application.Interfaces;
using Innovayse.Hostpanel.Plugins.ResellerClub.Domain;
using Innovayse.Hostpanel.Plugins.ResellerClub.Domain.Enums;
using Microsoft.Extensions.Logging;
using static Innovayse.Hostpanel.Plugins.ResellerClub.Application.ResellerClubDomainLoader;
using static Innovayse.Hostpanel.Plugins.ResellerClub.Application.ResellerClubOutcomes;
using ChangeAnswer = Hostpanel.Sdk.Plugins.Results.OperationResult<Hostpanel.Sdk.Plugins.Enums.RegistrarRefusalReason>;

namespace Innovayse.Hostpanel.Plugins.ResellerClub.Application;

/// <summary>
/// The operations that sell a domain or follow an order: the availability check, the registration, the transfer in, the
/// renewal, the check of a pending order and the cancel of a transfer. Each one reads what the registrar holds first and
/// acts only when the wanted state is not already there, so a repeat is
/// <see cref="PanelOperationOutcome.AlreadyApplied"/>.
/// </summary>
internal sealed class ResellerClubOrderOperations
{
    /// <summary>Reads what the registrar holds and builds the client of a call.</summary>
    private readonly ResellerClubDomainLoader _loader;

    /// <summary>Records what the plugin did, never a domain, a contact or a code.</summary>
    private readonly ILogger _logger;

    /// <summary>Initializes a new instance of the <see cref="ResellerClubOrderOperations"/> class.</summary>
    /// <param name="loader">Reads what the registrar holds and builds the client of a call.</param>
    /// <param name="logger">Records what the plugin did, never a domain, a contact or a code.</param>
    public ResellerClubOrderOperations(ResellerClubDomainLoader loader, ILogger logger)
    {
        _loader = loader;
        _logger = logger;
    }

    /// <summary>Checks whether a name can be registered.</summary>
    /// <param name="context">The account and the name.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The availability, or a refusal for an account that is not usable.</returns>
    public async Task<ValueResult<RegistrarAvailability, RegistrarRefusalReason>> CheckAvailabilityAsync(
        RegistrarAvailabilityContext context,
        CancellationToken ct)
    {
        var api = _loader.ApiFor(context.Connection);
        if (api is null)
        {
            return NotConfigured<RegistrarAvailability>();
        }

        var name = ResellerClubDomainName.TryParse(context.DomainName);
        if (name is null)
        {
            return AvailabilityDone(false, RegistrarAvailabilityReason.InvalidName);
        }

        var answer = await api.CheckAvailabilityAsync(name, ct);
        if (answer.Outcome != ResellerClubOutcome.Ok)
        {
            return NotDone<RegistrarAvailability>(answer);
        }

        // A name that is not free is registered, here or at another registrar: the API says no other reason.
        return AvailabilityDone(answer.Value, answer.Value ? null : RegistrarAvailabilityReason.Registered);
    }

    /// <summary>Registers a domain, or answers with the order an earlier attempt placed.</summary>
    /// <param name="context">The account, the name, the period, the options and the contact.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The order, or a refusal.</returns>
    public async Task<ValueResult<RegistrarOrder, RegistrarRefusalReason>> RegisterAsync(
        RegistrarRegisterContext context,
        CancellationToken ct)
    {
        var api = _loader.ApiFor(context.Connection);
        if (api is null)
        {
            return NotConfigured<RegistrarOrder>();
        }

        var name = ResellerClubDomainName.TryParse(context.DomainName);
        if (name is null)
        {
            return OrderRefused(RegistrarRefusalReason.DomainUnavailable);
        }

        var held = InService(await FindHeldAsync(api, name.FullName, ct));
        if (held.Outcome == ResellerClubOutcome.Ok)
        {
            return OrderAlreadyDone(held.Value);
        }

        if (held.Outcome == ResellerClubOutcome.Refused)
        {
            return NotDone<RegistrarOrder>(held);
        }

        if (context.Years < 1)
        {
            return OrderRefused(RegistrarRefusalReason.Other);
        }

        // The plugin sends no registry specific attributes, so an order that carries some is refused before a customer
        // or a contact is stored or anything is bought, and never registered without them.
        if (context.ExtendedAttributes.Count > 0)
        {
            return OrderRefused(RegistrarRefusalReason.Other);
        }

        if (!ResellerClubContacts.IsComplete(context.Contact, context.RoleContacts))
        {
            return OrderRefused(RegistrarRefusalReason.ContactInvalid);
        }

        if (!context.Nameservers.All(ResellerClubDomainName.IsValid))
        {
            return OrderRefused(RegistrarRefusalReason.NameserverInvalid);
        }

        var customer = await api.EnsureCustomerAsync(context.Contact, ct);
        if (customer.Outcome != ResellerClubOutcome.Ok)
        {
            return NotDone<RegistrarOrder>(customer);
        }

        var contact = await ResellerClubContactEnsurer.EnsureAsync(
            api,
            customer.Value,
            context.Contact,
            context.RoleContacts,
            ct);
        if (contact.Outcome != ResellerClubOutcome.Ok)
        {
            return NotDone<RegistrarOrder>(contact);
        }

        var nameservers = await NameserversForAsync(api, customer.Value, context.Nameservers, ct);
        if (nameservers.Outcome != ResellerClubOutcome.Ok)
        {
            return NotDone<RegistrarOrder>(nameservers);
        }

        var registration = new ResellerClubRegistration(
            name.FullName,
            context.Years,
            context.WhoisPrivacy,
            context.AutoRenew,
            nameservers.Value,
            customer.Value,
            contact.Value);
        var created = await api.RegisterAsync(registration, ct);
        if (created.Outcome != ResellerClubOutcome.Ok)
        {
            return NotDone<RegistrarOrder>(created);
        }

        _logger.LogInformation("ResellerClub registered order {OrderId}.", created.Value);
        var registered = await api.GetDomainAsync(created.Value, ct);
        return registered.Outcome == ResellerClubOutcome.Ok
            ? OrderDone(registered.Value)
            : NotDone<RegistrarOrder>(registered);
    }

    /// <summary>Starts a transfer in, or answers with the order an earlier attempt placed.</summary>
    /// <param name="context">The account, the name, the authorization code and the contact.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The order, or a refusal.</returns>
    public async Task<ValueResult<RegistrarOrder, RegistrarRefusalReason>> TransferAsync(
        RegistrarTransferContext context,
        CancellationToken ct)
    {
        var api = _loader.ApiFor(context.Connection);
        if (api is null)
        {
            return NotConfigured<RegistrarOrder>();
        }

        var name = ResellerClubDomainName.TryParse(context.DomainName);
        if (name is null)
        {
            return OrderRefused(RegistrarRefusalReason.TransferNotAllowed);
        }

        var held = InService(await FindHeldAsync(api, name.FullName, ct));
        if (held.Outcome == ResellerClubOutcome.Ok)
        {
            return OrderAlreadyDone(held.Value);
        }

        if (held.Outcome == ResellerClubOutcome.Refused)
        {
            return NotDone<RegistrarOrder>(held);
        }

        if (string.IsNullOrWhiteSpace(context.EppCode))
        {
            return OrderRefused(RegistrarRefusalReason.EppCodeInvalid);
        }

        // See the registration: attributes the plugin cannot send refuse the order before anything is stored or bought.
        if (context.ExtendedAttributes.Count > 0)
        {
            return OrderRefused(RegistrarRefusalReason.Other);
        }

        if (!ResellerClubContacts.IsComplete(context.Contact, context.RoleContacts))
        {
            return OrderRefused(RegistrarRefusalReason.ContactInvalid);
        }

        var customer = await api.EnsureCustomerAsync(context.Contact, ct);
        if (customer.Outcome != ResellerClubOutcome.Ok)
        {
            return NotDone<RegistrarOrder>(customer);
        }

        var contact = await ResellerClubContactEnsurer.EnsureAsync(
            api,
            customer.Value,
            context.Contact,
            context.RoleContacts,
            ct);
        if (contact.Outcome != ResellerClubOutcome.Ok)
        {
            return NotDone<RegistrarOrder>(contact);
        }

        var order = new ResellerClubTransferOrder(
            name.FullName,
            context.EppCode.Trim(),
            context.WhoisPrivacy,
            customer.Value,
            contact.Value);
        var created = await api.TransferAsync(order, ct);
        if (created.Outcome != ResellerClubOutcome.Ok)
        {
            return NotDone<RegistrarOrder>(created);
        }

        _logger.LogInformation("ResellerClub started the transfer of order {OrderId}.", created.Value);
        var started = await api.GetDomainAsync(created.Value, ct);
        return started.Outcome == ResellerClubOutcome.Ok
            ? OrderDone(started.Value)
            : NotDone<RegistrarOrder>(started);
    }

    /// <summary>Renews a domain, unless the registrar's expiry shows that an earlier attempt already did.</summary>
    /// <param name="context">The account, the domain, the years and the expiry the host holds.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The order with its new expiry, nothing found, or a refusal.</returns>
    /// <exception cref="ResellerClubApiException">
    /// The registrar did not report the state the renewal depends on, or the renewal is not visible afterwards.
    /// </exception>
    public async Task<ValueResult<RegistrarOrder, RegistrarRefusalReason>> RenewAsync(
        RegistrarRenewContext context,
        CancellationToken ct)
    {
        var api = _loader.ApiFor(context.Connection);
        if (api is null)
        {
            return NotConfigured<RegistrarOrder>();
        }

        var held = InService(await HeldAsync(api, context.Domain, ct));
        if (held.Outcome != ResellerClubOutcome.Ok)
        {
            return NotDone<RegistrarOrder>(held);
        }

        if (context.Years < 1)
        {
            return OrderRefused(RegistrarRefusalReason.Other);
        }

        var domain = held.Value;
        if (domain.ExpiresAt is not { } expiresAt)
        {
            throw NotReported();
        }

        // The registrar's expiry is the only proof that an earlier attempt already renewed.
        if (context.CurrentExpiresAt is { } before && expiresAt >= before.AddYears(context.Years))
        {
            return OrderAlreadyDone(domain);
        }

        // The registrar requires the setting, and the order's own value keeps the renewal from changing it.
        if (domain.AutoRenew is not { } autoRenew)
        {
            throw NotReported();
        }

        var renewed = await api.RenewAsync(domain.OrderId, context.Years, expiresAt, autoRenew, ct);
        if (renewed.Refusal is { } reason)
        {
            return OrderRefused(reason);
        }

        var after = await api.GetDomainAsync(domain.OrderId, ct);
        if (after.Outcome != ResellerClubOutcome.Ok)
        {
            return NotDone<RegistrarOrder>(after);
        }

        if (after.Value.ExpiresAt is not { } newExpiry || newExpiry <= expiresAt)
        {
            throw ResellerClubApiException.Unusable(ResellerClubApiFault.RenewalNotVisible);
        }

        _logger.LogInformation("ResellerClub renewed order {OrderId}.", domain.OrderId);
        return OrderDone(after.Value);
    }

    /// <summary>Reads the order the host asks about, which tells whether the registrar finished it.</summary>
    /// <param name="context">The account and the domain.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The order, nothing found, or a refusal.</returns>
    public Task<ValueResult<RegistrarOrder, RegistrarRefusalReason>> CheckDomainActiveAsync(
        RegistrarDomainContext context,
        CancellationToken ct)
    {
        return _loader.ReadDomainAsync(
            context.Connection,
            context.Domain,
            (_, domain) => Task.FromResult(OrderDone(domain)),
            ct);
    }

    /// <summary>Cancels an incoming transfer that still awaits approval.</summary>
    /// <param name="context">The account and the domain.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>Done, already applied, nothing found, or a refusal.</returns>
    /// <remarks>
    /// ResellerClub does not document what happens to the order of a cancelled transfer. A repeat is answered
    /// <see cref="PanelOperationOutcome.AlreadyApplied"/> when the order is still listed as <c>Deleted</c> or
    /// <c>Archived</c>. When the registrar drops the order from its lists, the repeat finds no domain and is answered
    /// <see cref="PanelOperationOutcome.NotFound"/>, which cannot be told from a transfer that never existed.
    /// </remarks>
    public async Task<OperationResult<RegistrarRefusalReason>> CancelTransferAsync(
        RegistrarDomainContext context,
        CancellationToken ct)
    {
        var api = _loader.ApiFor(context.Connection);
        if (api is null)
        {
            return NotConfigured();
        }

        var held = await HeldAsync(api, context.Domain, ct);
        if (held.Outcome == ResellerClubOutcome.Ok && IsGone(held.Value.Status))
        {
            return ChangeAnswer.AlreadyDone();
        }

        var inService = InService(held);
        if (inService.Outcome != ResellerClubOutcome.Ok)
        {
            return NotDone(inService);
        }

        // Only an order the registrar has not finished is a transfer that still awaits approval.
        if (inService.Value.Status == ResellerClubDomainStatus.Active)
        {
            return ChangeAnswer.Refused(RegistrarRefusalReason.TransferNotAllowed);
        }

        return Applied(await api.CancelTransferAsync(inService.Value.OrderId, ct));
    }

    /// <summary>Answers an availability check.</summary>
    /// <param name="isAvailable">Whether the registrar would accept a registration of the name.</param>
    /// <param name="reason">Why the name cannot be registered, or <see langword="null"/> for a free name.</param>
    /// <returns>The availability, as a success.</returns>
    private static ValueResult<RegistrarAvailability, RegistrarRefusalReason> AvailabilityDone(
        bool isAvailable,
        RegistrarAvailabilityReason? reason)
    {
        return ValueResult<RegistrarAvailability, RegistrarRefusalReason>.Done(
            new RegistrarAvailability(isAvailable) { Reason = reason });
    }

    /// <summary>
    /// Chooses the nameservers of a new registration: the ones asked for, or the registrar's own for the customer.
    /// </summary>
    /// <param name="api">The client.</param>
    /// <param name="customerId">The registrar's id of the customer.</param>
    /// <param name="requested">The nameservers the host asked for; empty for the registrar's own.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The nameservers, in order; never empty.</returns>
    private static Task<ResellerClubResult<IReadOnlyList<string>>> NameserversForAsync(
        IResellerClubApi api,
        string customerId,
        IReadOnlyList<string> requested,
        CancellationToken ct)
    {
        if (requested.Count == 0)
        {
            return api.GetDefaultNameserversAsync(customerId, ct);
        }

        IReadOnlyList<string> chosen = requested.Select(nameserver => nameserver.Trim().ToLowerInvariant()).ToList();
        return Task.FromResult(ResellerClubResult<IReadOnlyList<string>>.Ok(chosen));
    }
}
