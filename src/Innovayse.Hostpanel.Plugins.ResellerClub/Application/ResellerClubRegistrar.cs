using Hostpanel.Sdk.Base;
using Hostpanel.Sdk.Plugins.Enums;
using Hostpanel.Sdk.Plugins.Provisioning;
using Hostpanel.Sdk.Plugins.Registrar;
using Hostpanel.Sdk.Plugins.Results;
using Innovayse.Hostpanel.Plugins.ResellerClub.Application.Interfaces;
using Innovayse.Hostpanel.Plugins.ResellerClub.Domain;
using Innovayse.Hostpanel.Plugins.ResellerClub.Domain.Enums;
using Innovayse.Hostpanel.Plugins.ResellerClub.Infrastructure;
using Innovayse.Hostpanel.Plugins.ResellerClub.Infrastructure.Configuration;
using Innovayse.Hostpanel.Plugins.ResellerClub.Infrastructure.Enums;
using Innovayse.Hostpanel.Plugins.ResellerClub.Infrastructure.Exceptions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using ChangeAnswer = Hostpanel.Sdk.Plugins.Results.OperationResult<Hostpanel.Sdk.Plugins.Enums.RegistrarRefusalReason>;

namespace Innovayse.Hostpanel.Plugins.ResellerClub.Application;

/// <summary>
/// The ResellerClub reseller API as a Hostpanel registrar plugin (<see cref="IRegistrarOperationsPlugin"/>). One
/// instance serves the one reseller account each call carries, and the plugin keeps no state between calls. The
/// reference the host keeps for a domain is its ResellerClub order id. Every change first looks at what the registrar
/// holds and acts only when the wanted state is not already there, so a call the host repeats after a lost answer ends
/// in the same state and answers <see cref="PanelOperationOutcome.AlreadyApplied"/>.
/// </summary>
/// <remarks>
/// <para>
/// The plugin implements the main interface only. ResellerClub has no e-mail forwarding API, no WHOIS lookup and no
/// call that switches DNS management off, so <see cref="IRegistrarEmailForwardingPlugin"/>,
/// <see cref="IRegistrarWhoisPlugin"/> and <see cref="IRegistrarDnsManagementPlugin"/> are left out rather than
/// answered with something made up (see the README).
/// </para>
/// <para>
/// ResellerClub states no error code, only a sentence, so a refusal is answered only for a whole sentence the vendor
/// documents. An outage, a timeout, a throttled call, an answer that is not the API and any other error sentence throw
/// a <see cref="ResellerClubApiException"/> with a typed fault, so the host treats the operation as unfinished and
/// retries it. No answer, no log line and no exception carries the API key, an authorization code, a contact detail or
/// the registrar's own text.
/// </para>
/// </remarks>
public sealed class ResellerClubRegistrar : RegistrarProviderBase, IRegistrarOperationsPlugin
{
    /// <summary>The plugin id as declared in plugin.json.</summary>
    public const string PluginId = "resellerclub";

    /// <summary>The host's transport, the only way the plugin reaches the registrar.</summary>
    private readonly IPanelTransport _transport;

    /// <summary>The clock the deadline of every call to the registrar runs on.</summary>
    private readonly TimeProvider _time;

    /// <summary>Initializes the plugin; called by the plugin activator through its one public constructor.</summary>
    /// <param name="configuration">
    /// The configuration the host composed for this plugin; the account arrives with each call, so it holds nothing the
    /// plugin reads.
    /// </param>
    /// <param name="logger">Structured logger.</param>
    /// <param name="transport">
    /// The host's transport, which creates the client every registrar request is sent on.
    /// </param>
    public ResellerClubRegistrar(
        IConfiguration configuration,
        ILogger<ResellerClubRegistrar> logger,
        IPanelTransport transport)
        : this(configuration, logger, transport, TimeProvider.System)
    {
    }

    /// <summary>Initializes the plugin with the clock its call deadlines run on; tests drive that clock.</summary>
    /// <param name="configuration">The configuration the host composed for this plugin.</param>
    /// <param name="logger">Structured logger.</param>
    /// <param name="transport">
    /// The host's transport, which creates the client every registrar request is sent on.
    /// </param>
    /// <param name="time">The clock the deadline of every call to the registrar runs on.</param>
    internal ResellerClubRegistrar(
        IConfiguration configuration,
        ILogger<ResellerClubRegistrar> logger,
        IPanelTransport transport,
        TimeProvider time)
        : base(PluginId, configuration, logger)
    {
        _transport = transport;
        _time = time;
    }

    /// <inheritdoc/>
    public async Task<ValueResult<RegistrarAvailability, RegistrarRefusalReason>> CheckAvailabilityAsync(
        RegistrarAvailabilityContext context,
        CancellationToken ct)
    {
        var api = ApiFor(context.Connection);
        if (api is null)
        {
            return NotConfigured<RegistrarAvailability>();
        }

        var name = ResellerClubDomainName.TryParse(context.DomainName);
        if (name is null)
        {
            return ValueResult<RegistrarAvailability, RegistrarRefusalReason>.Done(new RegistrarAvailability(false));
        }

        var answer = await api.CheckAvailabilityAsync(name, ct);
        return answer.Outcome == ResellerClubOutcome.Ok
            ? ValueResult<RegistrarAvailability, RegistrarRefusalReason>.Done(new RegistrarAvailability(answer.Value))
            : NotDone<RegistrarAvailability>(answer);
    }

    /// <inheritdoc/>
    public async Task<ValueResult<RegistrarOrder, RegistrarRefusalReason>> RegisterAsync(
        RegistrarRegisterContext context,
        CancellationToken ct)
    {
        var api = ApiFor(context.Connection);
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

        if (!ResellerClubContacts.IsComplete(context.Contact))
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

        // A repeat after a lost answer finds the contact the first attempt stored instead of storing another.
        var contact = await api.EnsureContactAsync(customer.Value, context.Contact, ct);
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

        Logger.LogInformation("ResellerClub registered order {OrderId}.", created.Value);
        var registered = await api.GetDomainAsync(created.Value, ct);
        return registered.Outcome == ResellerClubOutcome.Ok
            ? OrderDone(registered.Value)
            : NotDone<RegistrarOrder>(registered);
    }

    /// <inheritdoc/>
    public async Task<ValueResult<RegistrarOrder, RegistrarRefusalReason>> TransferAsync(
        RegistrarTransferContext context,
        CancellationToken ct)
    {
        var api = ApiFor(context.Connection);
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

        if (!ResellerClubContacts.IsComplete(context.Contact))
        {
            return OrderRefused(RegistrarRefusalReason.ContactInvalid);
        }

        var customer = await api.EnsureCustomerAsync(context.Contact, ct);
        if (customer.Outcome != ResellerClubOutcome.Ok)
        {
            return NotDone<RegistrarOrder>(customer);
        }

        var contact = await api.EnsureContactAsync(customer.Value, context.Contact, ct);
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

        Logger.LogInformation("ResellerClub started the transfer of order {OrderId}.", created.Value);
        var started = await api.GetDomainAsync(created.Value, ct);
        return started.Outcome == ResellerClubOutcome.Ok
            ? OrderDone(started.Value)
            : NotDone<RegistrarOrder>(started);
    }

    /// <inheritdoc/>
    public async Task<ValueResult<RegistrarOrder, RegistrarRefusalReason>> RenewAsync(
        RegistrarRenewContext context,
        CancellationToken ct)
    {
        var api = ApiFor(context.Connection);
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
            throw ResellerClubApiException.Unusable(
                ResellerClubPaths.DomainDetails,
                ResellerClubApiFault.RenewalNotVisible);
        }

        Logger.LogInformation("ResellerClub renewed order {OrderId}.", domain.OrderId);
        return OrderDone(after.Value);
    }

    /// <inheritdoc/>
    public Task<ValueResult<RegistrarOrder, RegistrarRefusalReason>> CheckDomainActiveAsync(
        RegistrarDomainContext context,
        CancellationToken ct)
    {
        return ReadDomainAsync(
            context.Connection,
            context.Domain,
            (_, domain) => Task.FromResult(OrderDone(domain)),
            ct);
    }

    /// <inheritdoc/>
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
        var api = ApiFor(context.Connection);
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

    /// <inheritdoc/>
    public Task<OperationResult<RegistrarRefusalReason>> InitiateOutgoingTransferAsync(
        RegistrarDomainContext context,
        CancellationToken ct)
    {
        return SetRegistrarLockAsync(new RegistrarFlagContext(context.Connection, context.Domain, false), ct);
    }

    /// <inheritdoc/>
    public Task<ValueResult<RegistrarEppCode, RegistrarRefusalReason>> GetEppCodeAsync(
        RegistrarDomainContext context,
        CancellationToken ct)
    {
        return ReadDomainAsync(
            context.Connection,
            context.Domain,
            (_, domain) => Task.FromResult(EppCodeOf(domain)),
            ct);
    }

    /// <inheritdoc/>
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

        return await ChangeDomainAsync(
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

    /// <inheritdoc/>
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

    /// <inheritdoc/>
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

    /// <inheritdoc/>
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

    /// <inheritdoc/>
    public Task<ValueResult<RegistrarContact, RegistrarRefusalReason>> GetContactAsync(
        RegistrarDomainContext context,
        CancellationToken ct)
    {
        return ReadDomainAsync(
            context.Connection,
            context.Domain,
            (_, domain) => Task.FromResult(RegistrantOf(domain)),
            ct);
    }

    /// <inheritdoc/>
    public async Task<OperationResult<RegistrarRefusalReason>> SetContactAsync(
        RegistrarContactContext context,
        CancellationToken ct)
    {
        if (!ResellerClubContacts.IsComplete(context.Contact))
        {
            return ChangeAnswer.Refused(RegistrarRefusalReason.ContactInvalid);
        }

        return await ChangeDomainAsync(
            context.Connection,
            context.Domain,
            async (api, domain) =>
            {
                if (domain.Registrant is { } current && ResellerClubContacts.AreSame(current, context.Contact))
                {
                    return ChangeAnswer.AlreadyDone();
                }

                var customerId = domain.CustomerId ?? throw NotReported();
                var contact = await api.EnsureContactAsync(customerId, context.Contact, ct);
                if (contact.Outcome != ResellerClubOutcome.Ok)
                {
                    return NotDone(contact);
                }

                return Applied(await api.ReplaceContactAsync(domain.OrderId, contact.Value, ct));
            },
            ct);
    }

    /// <inheritdoc/>
    public Task<ValueResult<IReadOnlyList<RegistrarDnsRecord>, RegistrarRefusalReason>> GetDnsRecordsAsync(
        RegistrarDomainContext context,
        CancellationToken ct)
    {
        return ReadDomainAsync(
            context.Connection,
            context.Domain,
            (api, domain) => ZoneOfAsync(api, domain, ct),
            ct);
    }

    /// <inheritdoc/>
    public async Task<OperationResult<RegistrarRefusalReason>> AddDnsRecordAsync(
        RegistrarDnsRecordContext context,
        CancellationToken ct)
    {
        if (!ResellerClubDnsRecords.IsWellFormed(context.Record))
        {
            return ChangeAnswer.Refused(RegistrarRefusalReason.DnsRecordInvalid);
        }

        return await ChangeDomainAsync(
            context.Connection,
            context.Domain,
            async (api, domain) =>
            {
                var present = await FindRecordAsync(api, domain, context.Record, ct);
                if (present.Outcome == ResellerClubOutcome.Refused)
                {
                    return NotDone(present);
                }

                return present.Outcome == ResellerClubOutcome.Ok
                    ? ChangeAnswer.AlreadyDone()
                    : Applied(await api.AddDnsRecordAsync(domain.Name, context.Record, ct));
            },
            ct);
    }

    /// <inheritdoc/>
    public async Task<OperationResult<RegistrarRefusalReason>> UpdateDnsRecordAsync(
        RegistrarDnsRecordUpdateContext context,
        CancellationToken ct)
    {
        var wellFormed = ResellerClubDnsRecords.IsWellFormed(context.Current)
            && ResellerClubDnsRecords.IsWellFormed(context.Updated);
        if (!wellFormed)
        {
            return ChangeAnswer.Refused(RegistrarRefusalReason.DnsRecordInvalid);
        }

        return await ChangeDomainAsync(
            context.Connection,
            context.Domain,
            (api, domain) => UpdateRecordAsync(api, domain, context, ct),
            ct);
    }

    /// <inheritdoc/>
    public async Task<OperationResult<RegistrarRefusalReason>> DeleteDnsRecordAsync(
        RegistrarDnsRecordRemovalContext context,
        CancellationToken ct)
    {
        if (!ResellerClubDnsRecords.IsWellFormed(context.Record))
        {
            return ChangeAnswer.Refused(RegistrarRefusalReason.DnsRecordInvalid);
        }

        return await ChangeDomainAsync(
            context.Connection,
            context.Domain,
            async (api, domain) =>
            {
                var present = await FindRecordAsync(api, domain, context.Record, ct);
                if (present.Outcome == ResellerClubOutcome.Refused)
                {
                    return NotDone(present);
                }

                return present.Outcome == ResellerClubOutcome.Ok
                    ? Applied(await api.DeleteDnsRecordAsync(domain.Name, context.Record, ct))
                    : ChangeAnswer.AlreadyDone();
            },
            ct);
    }

    /// <inheritdoc/>
    public async Task<ValueResult<IReadOnlyList<RegistrarTldPricing>, RegistrarRefusalReason>> GetTldPricingAsync(
        RegistrarPricingContext context,
        CancellationToken ct)
    {
        var api = ApiFor(context.Connection);
        if (api is null)
        {
            return NotConfigured<IReadOnlyList<RegistrarTldPricing>>();
        }

        var priced = await api.GetTldPricingAsync(ct);
        return priced.Outcome == ResellerClubOutcome.Ok
            ? ValueResult<IReadOnlyList<RegistrarTldPricing>, RegistrarRefusalReason>.Done(priced.Value)
            : NotDone<IReadOnlyList<RegistrarTldPricing>>(priced);
    }

    /// <inheritdoc/>
    public async Task<PanelConnectionTestResult> TestConnectionAsync(
        RegistrarTestConnectionContext context,
        CancellationToken ct)
    {
        var api = ApiFor(context.Connection);
        if (api is null)
        {
            return PanelConnectionTestResult.Failed(PanelConnectionOutcome.NotConfigured);
        }

        try
        {
            var count = await api.CountDomainsAsync(ct);
            return count.Outcome == ResellerClubOutcome.Ok
                ? PanelConnectionTestResult.Connected(null, count.Value)
                : PanelConnectionTestResult.Failed(PanelConnectionOutcome.AuthenticationFailed);
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            // Only the type is logged: the message and the inner details can carry an address or an answer of the
            // registrar.
            Logger.LogWarning("The ResellerClub connection test failed ({Problem}).", ex.GetType().Name);
            return PanelConnectionTestResult.Failed(PanelConnectionOutcome.Unreachable);
        }
    }

    /// <summary>
    /// Describes a domain order as the order the host keeps: the reference, the expiry, and whether the registrar still
    /// works on it.
    /// </summary>
    /// <param name="domain">The order as ResellerClub holds it.</param>
    /// <returns>The order.</returns>
    private static RegistrarOrder OrderOf(ResellerClubDomain domain)
    {
        return new RegistrarOrder(domain.OrderId, domain.ExpiresAt, domain.Status != ResellerClubDomainStatus.Active);
    }

    /// <summary>Answers an order operation with the order the registrar holds.</summary>
    /// <param name="domain">The order as ResellerClub holds it.</param>
    /// <returns>The order, as a success.</returns>
    private static ValueResult<RegistrarOrder, RegistrarRefusalReason> OrderDone(ResellerClubDomain domain)
    {
        return ValueResult<RegistrarOrder, RegistrarRefusalReason>.Done(OrderOf(domain));
    }

    /// <summary>Answers an order operation whose work an earlier attempt already did.</summary>
    /// <param name="domain">The order as ResellerClub holds it.</param>
    /// <returns>The order, as already applied.</returns>
    private static ValueResult<RegistrarOrder, RegistrarRefusalReason> OrderAlreadyDone(ResellerClubDomain domain)
    {
        return ValueResult<RegistrarOrder, RegistrarRefusalReason>.AlreadyDone(OrderOf(domain));
    }

    /// <summary>Answers an order operation with a refusal.</summary>
    /// <param name="reason">Why the operation is refused.</param>
    /// <returns>The refusal.</returns>
    private static ValueResult<RegistrarOrder, RegistrarRefusalReason> OrderRefused(RegistrarRefusalReason reason)
    {
        return ValueResult<RegistrarOrder, RegistrarRefusalReason>.Refused(reason);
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

    /// <summary>Builds the answer of a value operation for a plugin whose account is not usable.</summary>
    /// <typeparam name="TValue">The value the operation answers.</typeparam>
    /// <returns>
    /// A refusal with <see cref="RegistrarRefusalReason.AccessDenied"/>: nothing was sent, so nothing can be a success.
    /// </returns>
    private static ValueResult<TValue, RegistrarRefusalReason> NotConfigured<TValue>()
        where TValue : class
    {
        return ValueResult<TValue, RegistrarRefusalReason>.Refused(RegistrarRefusalReason.AccessDenied);
    }

    /// <summary>Builds the answer of a change for a plugin whose account is not usable.</summary>
    /// <returns>A refusal with <see cref="RegistrarRefusalReason.AccessDenied"/>.</returns>
    private static ChangeAnswer NotConfigured()
    {
        return ChangeAnswer.Refused(RegistrarRefusalReason.AccessDenied);
    }

    /// <summary>Turns an answer that did not succeed into the answer of a value operation.</summary>
    /// <typeparam name="TValue">The value the operation answers.</typeparam>
    /// <param name="failed">The answer: nothing found, or a refusal.</param>
    /// <returns>The matching not found or refused answer.</returns>
    /// <exception cref="InvalidOperationException"><paramref name="failed"/> succeeded.</exception>
    private static ValueResult<TValue, RegistrarRefusalReason> NotDone<TValue>(ResellerClubAnswer failed)
        where TValue : class
    {
        if (failed.Outcome == ResellerClubOutcome.NotFound)
        {
            return ValueResult<TValue, RegistrarRefusalReason>.NotFound();
        }

        if (failed.Refusal is { } reason)
        {
            return ValueResult<TValue, RegistrarRefusalReason>.Refused(reason);
        }

        throw new InvalidOperationException(ResellerClubAnswer.NoFailure);
    }

    /// <summary>Turns an answer that did not succeed into the answer of a change.</summary>
    /// <param name="failed">The answer: nothing found, or a refusal.</param>
    /// <returns>The matching not found or refused answer.</returns>
    /// <exception cref="InvalidOperationException"><paramref name="failed"/> succeeded.</exception>
    private static ChangeAnswer NotDone(ResellerClubAnswer failed)
    {
        if (failed.Outcome == ResellerClubOutcome.NotFound)
        {
            return ChangeAnswer.NotFound();
        }

        if (failed.Refusal is { } reason)
        {
            return ChangeAnswer.Refused(reason);
        }

        throw new InvalidOperationException(ResellerClubAnswer.NoFailure);
    }

    /// <summary>Turns the answer of a change call into the answer of the operation.</summary>
    /// <param name="applied">What ResellerClub answered.</param>
    /// <returns>Succeeded, or the refusal.</returns>
    private static ChangeAnswer Applied(ResellerClubResult applied)
    {
        return applied.Refusal is { } reason ? ChangeAnswer.Refused(reason) : ChangeAnswer.Done();
    }

    /// <summary>Builds the failure for a details answer that leaves out what a change depends on.</summary>
    /// <returns>The exception to throw: the outcome is unknown, so the host retries.</returns>
    private static ResellerClubApiException NotReported()
    {
        return ResellerClubApiException.Unusable(
            ResellerClubPaths.DomainDetails,
            ResellerClubApiFault.StateNotReported);
    }

    /// <summary>Tells whether the account no longer holds an order: it was deleted or archived.</summary>
    /// <param name="status">Where the order stands.</param>
    /// <returns><see langword="true"/> for a deleted or an archived order.</returns>
    private static bool IsGone(ResellerClubDomainStatus status)
    {
        return status is ResellerClubDomainStatus.Deleted or ResellerClubDomainStatus.Archived;
    }

    /// <summary>
    /// Decides what the status of a held order means for an operation that needs the domain in service. A deleted or
    /// archived order is a domain the account does not hold. A suspended order and a domain waiting in the redemption
    /// period exist but cannot be used or changed, which is refused as <see cref="RegistrarRefusalReason.Other"/>.
    /// </summary>
    /// <param name="held">The order found, or nothing found, or a refusal.</param>
    /// <returns>The order when it is active or still pending, otherwise the matching not found or refusal.</returns>
    private static ResellerClubResult<ResellerClubDomain> InService(ResellerClubResult<ResellerClubDomain> held)
    {
        if (held.Outcome != ResellerClubOutcome.Ok)
        {
            return held;
        }

        if (IsGone(held.Value.Status))
        {
            return ResellerClubResult<ResellerClubDomain>.NotFound();
        }

        var unusable = held.Value.Status is ResellerClubDomainStatus.Suspended
            or ResellerClubDomainStatus.PendingDeleteRestorable;
        return unusable ? ResellerClubResult<ResellerClubDomain>.Refused(RegistrarRefusalReason.Other) : held;
    }

    /// <summary>Writes a nameserver the way it is compared: in lower case and without a final dot.</summary>
    /// <param name="nameserver">The nameserver as the registrar reports it.</param>
    /// <returns>The nameserver; the text itself when it is not a host name.</returns>
    private static string CanonicalName(string nameserver)
    {
        return ResellerClubDomainName.TryParse(nameserver)?.FullName ?? nameserver;
    }

    /// <summary>Finds a domain by name among the orders of the account and reads it.</summary>
    /// <param name="api">The client.</param>
    /// <param name="name">The fully qualified domain name, in lower case.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>
    /// The order, <see cref="ResellerClubOutcome.NotFound"/> when the account holds no such domain, or a refusal.
    /// </returns>
    private static async Task<ResellerClubResult<ResellerClubDomain>> FindHeldAsync(
        IResellerClubApi api,
        string name,
        CancellationToken ct)
    {
        var found = await api.FindOrderIdAsync(name, ct);
        return found.Outcome == ResellerClubOutcome.Ok
            ? await api.GetDomainAsync(found.Value, ct)
            : ResellerClubResult<ResellerClubDomain>.Unfinished(found);
    }

    /// <summary>
    /// Finds the domain a host reference points at. A domain held under another order id is not the one the host means.
    /// </summary>
    /// <param name="api">The client.</param>
    /// <param name="domain">The domain as the host addresses it.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The order, or <see cref="ResellerClubOutcome.NotFound"/>, or a refusal.</returns>
    private static async Task<ResellerClubResult<ResellerClubDomain>> HeldAsync(
        IResellerClubApi api,
        RegistrarDomain domain,
        CancellationToken ct)
    {
        var name = ResellerClubDomainName.TryParse(domain.Name);
        if (name is null)
        {
            return ResellerClubResult<ResellerClubDomain>.NotFound();
        }

        var held = await FindHeldAsync(api, name.FullName, ct);
        if (held.Outcome != ResellerClubOutcome.Ok)
        {
            return held;
        }

        var isTheReferencedOrder = string.Equals(held.Value.OrderId, domain.RegistrarRef, StringComparison.Ordinal);
        return isTheReferencedOrder ? held : ResellerClubResult<ResellerClubDomain>.NotFound();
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

    /// <summary>Reads every record of the zone of a domain, type after type.</summary>
    /// <param name="api">The client.</param>
    /// <param name="domain">The domain order.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The records, or the refusal of the first type the registrar refused to list.</returns>
    private static async Task<ValueResult<IReadOnlyList<RegistrarDnsRecord>, RegistrarRefusalReason>> ZoneOfAsync(
        IResellerClubApi api,
        ResellerClubDomain domain,
        CancellationToken ct)
    {
        var records = new List<RegistrarDnsRecord>();
        foreach (var type in ResellerClubDnsRecords.SupportedTypes)
        {
            var listed = await api.ListDnsRecordsAsync(domain.Name, type, ct);
            if (listed.Outcome != ResellerClubOutcome.Ok)
            {
                return NotDone<IReadOnlyList<RegistrarDnsRecord>>(listed);
            }

            records.AddRange(listed.Value);
        }

        return ValueResult<IReadOnlyList<RegistrarDnsRecord>, RegistrarRefusalReason>.Done(records);
    }

    /// <summary>Builds the client for the account of a call.</summary>
    /// <param name="connection">The saved registrar account.</param>
    /// <returns>
    /// The client, or <see langword="null"/> when the account lacks its id or key or its address is not a ResellerClub
    /// one.
    /// </returns>
    private IResellerClubApi? ApiFor(RegistrarConnection connection)
    {
        var endpoint = ResellerClubEndpoint.TryCreate(connection);
        return endpoint is null ? null : new ResellerClubApiClient(_transport.CreateClient(), endpoint, Logger, _time);
    }

    /// <summary>Runs a read on a domain the account holds.</summary>
    /// <typeparam name="TValue">The value the operation answers.</typeparam>
    /// <param name="connection">The saved registrar account.</param>
    /// <param name="domain">The domain as the host addresses it.</param>
    /// <param name="read">Reads the value from the order and the client.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>
    /// The value the read answers, nothing found when the account holds no such domain, or a refusal.
    /// </returns>
    private async Task<ValueResult<TValue, RegistrarRefusalReason>> ReadDomainAsync<TValue>(
        RegistrarConnection connection,
        RegistrarDomain domain,
        Func<IResellerClubApi, ResellerClubDomain, Task<ValueResult<TValue, RegistrarRefusalReason>>> read,
        CancellationToken ct)
        where TValue : class
    {
        var api = ApiFor(connection);
        if (api is null)
        {
            return NotConfigured<TValue>();
        }

        var held = InService(await HeldAsync(api, domain, ct));
        return held.Outcome == ResellerClubOutcome.Ok
            ? await read(api, held.Value)
            : NotDone<TValue>(held);
    }

    /// <summary>Runs a change on a domain the account holds.</summary>
    /// <param name="connection">The saved registrar account.</param>
    /// <param name="domain">The domain as the host addresses it.</param>
    /// <param name="change">Makes the change, given the client and the order as it is now.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The answer of the change, nothing found when the account holds no such domain, or a refusal.</returns>
    private async Task<OperationResult<RegistrarRefusalReason>> ChangeDomainAsync(
        RegistrarConnection connection,
        RegistrarDomain domain,
        Func<IResellerClubApi, ResellerClubDomain, Task<OperationResult<RegistrarRefusalReason>>> change,
        CancellationToken ct)
    {
        var api = ApiFor(connection);
        if (api is null)
        {
            return NotConfigured();
        }

        var held = InService(await HeldAsync(api, domain, ct));
        return held.Outcome == ResellerClubOutcome.Ok
            ? await change(api, held.Value)
            : NotDone(held);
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
        return ChangeDomainAsync(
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

    /// <summary>Finds the record of a zone that a given record stands for, by its type, host and value.</summary>
    /// <param name="api">The client.</param>
    /// <param name="domain">The domain order.</param>
    /// <param name="record">The record to look for.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>
    /// The record as the zone holds it, <see cref="ResellerClubOutcome.NotFound"/> when the zone holds no such record,
    /// or a refusal.
    /// </returns>
    private static async Task<ResellerClubResult<RegistrarDnsRecord>> FindRecordAsync(
        IResellerClubApi api,
        ResellerClubDomain domain,
        RegistrarDnsRecord record,
        CancellationToken ct)
    {
        var listed = await api.ListDnsRecordsAsync(domain.Name, record.Type, ct);
        if (listed.Outcome != ResellerClubOutcome.Ok)
        {
            return ResellerClubResult<RegistrarDnsRecord>.Unfinished(listed);
        }

        var held = listed.Value.FirstOrDefault(existing => ResellerClubDnsRecords.Same(existing, record));
        if (held is null)
        {
            return ResellerClubResult<RegistrarDnsRecord>.NotFound();
        }

        return ResellerClubResult<RegistrarDnsRecord>.Ok(held);
    }

    /// <summary>Changes a record of a zone to the wanted content, doing nothing when it already has it.</summary>
    /// <param name="api">The client.</param>
    /// <param name="domain">The domain order.</param>
    /// <param name="context">The account, the domain, the record as it is now and the content it should have.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>Succeeded, already applied, nothing found, or a refusal.</returns>
    private static async Task<ChangeAnswer> UpdateRecordAsync(
        IResellerClubApi api,
        ResellerClubDomain domain,
        RegistrarDnsRecordUpdateContext context,
        CancellationToken ct)
    {
        var current = await FindRecordAsync(api, domain, context.Current, ct);
        if (current.Outcome == ResellerClubOutcome.Refused)
        {
            return NotDone(current);
        }

        var updated = await FindRecordAsync(api, domain, context.Updated, ct);
        if (updated.Outcome == ResellerClubOutcome.Refused)
        {
            return NotDone(updated);
        }

        var hasCurrent = current.Outcome == ResellerClubOutcome.Ok;
        var hasUpdated = updated.Outcome == ResellerClubOutcome.Ok;
        if (ResellerClubDnsRecords.Same(context.Current, context.Updated))
        {
            // The record keeps its type, host and value: only its time to live or priority can differ, and the
            // registrar changes those in place.
            if (!hasCurrent)
            {
                return ChangeAnswer.NotFound();
            }

            return ResellerClubDnsRecords.HasWantedTiming(current.Value, context.Updated)
                ? ChangeAnswer.AlreadyDone()
                : Applied(await api.UpdateDnsRecordAsync(domain.Name, current.Value, context.Updated, ct));
        }

        if (!hasCurrent)
        {
            return hasUpdated ? ChangeAnswer.AlreadyDone() : ChangeAnswer.NotFound();
        }

        // The new record goes in before the old one comes out, so a lost answer leaves a state the retry can finish.
        if (!hasUpdated)
        {
            var added = Applied(await api.AddDnsRecordAsync(domain.Name, context.Updated, ct));
            if (added.Outcome == PanelOperationOutcome.Refused)
            {
                return added;
            }
        }

        return Applied(await api.DeleteDnsRecordAsync(domain.Name, context.Current, ct));
    }
}
