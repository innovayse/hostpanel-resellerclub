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
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using ChangeAnswer = Hostpanel.Sdk.Plugins.Results.OperationResult<
    Hostpanel.Sdk.Plugins.Enums.RegistrarRefusalReason>;
using OrderAnswer = Hostpanel.Sdk.Plugins.Results.ValueResult<
    Hostpanel.Sdk.Plugins.Registrar.RegistrarOrder,
    Hostpanel.Sdk.Plugins.Enums.RegistrarRefusalReason>;

namespace Innovayse.Hostpanel.Plugins.ResellerClub.Application;

/// <summary>
/// The ResellerClub reseller API as a Hostpanel registrar plugin (<see cref="IRegistrarOperationsPlugin"/>). One
/// instance serves
/// the one reseller account each call carries, and the plugin keeps no state between calls. The reference the host
/// keeps for
/// a domain is its ResellerClub order id. Every change first looks at what the registrar holds and acts only when the
/// wanted
/// state is not already there, so a call the host repeats after a lost answer ends in the same state and answers
/// <see cref="PanelOperationOutcome.AlreadyApplied"/>.
/// </summary>
/// <remarks>
/// <para>
/// The plugin implements the main interface only. ResellerClub has no e-mail forwarding API, no WHOIS lookup and no
/// call that
/// switches DNS management off, so <see cref="IRegistrarEmailForwardingPlugin"/>, <see cref="IRegistrarWhoisPlugin"/>
/// and
/// <see cref="IRegistrarDnsManagementPlugin"/> are left out rather than answered with something made up. Cancelling an
/// incoming transfer and the price list are answered <see cref="PanelOperationOutcome.NotSupported"/> for want of a
/// call the
/// plugin can rely on (see the README).
/// </para>
/// <para>
/// A refusal is answered only when ResellerClub states a clear reason in words the plugin recognises, with the caller's
/// own
/// values removed from them first. An outage, a throttled call, an answer that is not the API and a sentence it does
/// not
/// recognise throw, so the host treats the operation as unfinished and retries it. No answer, no log line and no
/// exception
/// carries the API key, an authorization code, a contact detail or the registrar's own text.
/// </para>
/// </remarks>
public sealed class ResellerClubRegistrar : RegistrarProviderBase, IRegistrarOperationsPlugin
{
    /// <summary>The plugin id as declared in plugin.json.</summary>
    public const string PluginId = "resellerclub";

    /// <summary>
    /// The message of the exception thrown when the registrar does not report the state a change depends on.
    /// </summary>
    private const string StateNotReported = "ResellerClub did not report the current state of the domain.";

    /// <summary>The host's transport, the only way the plugin reaches the registrar.</summary>
    private readonly IPanelTransport _transport;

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
        : base(PluginId, configuration, logger)
    {
        _transport = transport;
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
            return OrderAnswer.Refused(RegistrarRefusalReason.DomainUnavailable);
        }

        var held = await FindHeldAsync(api, name.FullName, ct);
        if (held.Outcome == ResellerClubOutcome.Ok)
        {
            return OrderAnswer.AlreadyDone(OrderOf(held.Value));
        }

        if (held.Outcome == ResellerClubOutcome.Refused)
        {
            return NotDone<RegistrarOrder>(held);
        }

        if (context.Years < 1)
        {
            return OrderAnswer.Refused(RegistrarRefusalReason.Other);
        }

        if (!ResellerClubContacts.IsComplete(context.Contact))
        {
            return OrderAnswer.Refused(RegistrarRefusalReason.ContactInvalid);
        }

        if (!context.Nameservers.All(ResellerClubDomainName.IsValid))
        {
            return OrderAnswer.Refused(RegistrarRefusalReason.NameserverInvalid);
        }

        var customer = await api.EnsureCustomerAsync(context.Contact, ct);
        if (customer.Outcome != ResellerClubOutcome.Ok)
        {
            return NotDone<RegistrarOrder>(customer);
        }

        // A repeat after a lost answer is caught above, before a second contact is stored.
        var contact = await api.AddContactAsync(customer.Value, context.Contact, ct);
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
            ? OrderAnswer.Done(OrderOf(registered.Value))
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
            return OrderAnswer.Refused(RegistrarRefusalReason.TransferNotAllowed);
        }

        var held = await FindHeldAsync(api, name.FullName, ct);
        if (held.Outcome == ResellerClubOutcome.Ok)
        {
            return OrderAnswer.AlreadyDone(OrderOf(held.Value));
        }

        if (held.Outcome == ResellerClubOutcome.Refused)
        {
            return NotDone<RegistrarOrder>(held);
        }

        if (string.IsNullOrWhiteSpace(context.EppCode))
        {
            return OrderAnswer.Refused(RegistrarRefusalReason.EppCodeInvalid);
        }

        if (!ResellerClubContacts.IsComplete(context.Contact))
        {
            return OrderAnswer.Refused(RegistrarRefusalReason.ContactInvalid);
        }

        var customer = await api.EnsureCustomerAsync(context.Contact, ct);
        if (customer.Outcome != ResellerClubOutcome.Ok)
        {
            return NotDone<RegistrarOrder>(customer);
        }

        var contact = await api.AddContactAsync(customer.Value, context.Contact, ct);
        if (contact.Outcome != ResellerClubOutcome.Ok)
        {
            return NotDone<RegistrarOrder>(contact);
        }

        var request = new ResellerClubTransferRequest(
            name.FullName,
            context.EppCode.Trim(),
            context.WhoisPrivacy,
            customer.Value,
            contact.Value);
        var created = await api.TransferAsync(request, ct);
        if (created.Outcome != ResellerClubOutcome.Ok)
        {
            return NotDone<RegistrarOrder>(created);
        }

        Logger.LogInformation("ResellerClub started the transfer of order {OrderId}.", created.Value);
        var started = await api.GetDomainAsync(created.Value, ct);
        return started.Outcome == ResellerClubOutcome.Ok
            ? OrderAnswer.Done(OrderOf(started.Value))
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

        var held = await HeldAsync(api, context.Domain, ct);
        if (held.Outcome != ResellerClubOutcome.Ok)
        {
            return NotDone<RegistrarOrder>(held);
        }

        if (context.Years < 1)
        {
            return OrderAnswer.Refused(RegistrarRefusalReason.Other);
        }

        var domain = held.Value;
        if (domain.ExpiresAt is not { } expiresAt)
        {
            throw new InvalidOperationException(StateNotReported);
        }

        // The registrar's expiry is the only proof that an earlier attempt already renewed.
        if (context.CurrentExpiresAt is { } before && expiresAt >= before.AddYears(context.Years))
        {
            return OrderAnswer.AlreadyDone(OrderOf(domain));
        }

        var renewed = await api.RenewAsync(domain.OrderId, context.Years, expiresAt, ct);
        if (renewed.Refusal is { } reason)
        {
            return OrderAnswer.Refused(reason);
        }

        var after = await api.GetDomainAsync(domain.OrderId, ct);
        if (after.Outcome != ResellerClubOutcome.Ok)
        {
            return NotDone<RegistrarOrder>(after);
        }

        if (after.Value.ExpiresAt is not { } newExpiry || newExpiry <= expiresAt)
        {
            throw new InvalidOperationException("ResellerClub accepted the renewal but the expiry did not move.");
        }

        Logger.LogInformation("ResellerClub renewed order {OrderId}.", domain.OrderId);
        return OrderAnswer.Done(OrderOf(after.Value));
    }

    /// <inheritdoc/>
    public Task<ValueResult<RegistrarOrder, RegistrarRefusalReason>> CheckDomainActiveAsync(
        RegistrarDomainContext context,
        CancellationToken ct)
    {
        return ReadDomainAsync(
            context.Connection,
            context.Domain,
            (_, domain) => Task.FromResult(OrderAnswer.Done(OrderOf(domain))),
            ct);
    }

    /// <inheritdoc/>
    public Task<OperationResult<RegistrarRefusalReason>> CancelTransferAsync(
        RegistrarDomainContext context,
        CancellationToken ct)
    {
        return Task.FromResult(ChangeAnswer.NotSupported());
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
            (_, domain) => Task.FromResult(domain.EppCode is { } code
                ? ValueResult<RegistrarEppCode, RegistrarRefusalReason>.Done(code)
                : ValueResult<RegistrarEppCode, RegistrarRefusalReason>.NotSupported()),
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
                var current = domain.Nameservers.Select(
                    nameserver => ResellerClubDomainName.TryParse(nameserver)?.FullName ?? nameserver);
                if (current.SequenceEqual(wanted, StringComparer.Ordinal))
                {
                    return ChangeAnswer.AlreadyDone();
                }

                var applied = await api.SetNameserversAsync(domain.OrderId, wanted, ct);
                return Applied(applied);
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
            (_, domain) => Task.FromResult(domain.Registrant is { } contact
                ? ValueResult<RegistrarContact, RegistrarRefusalReason>.Done(contact)
                : ValueResult<RegistrarContact, RegistrarRefusalReason>.NotFound()),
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

                var customerId = domain.CustomerId ?? throw new InvalidOperationException(StateNotReported);
                var contact = await api.AddContactAsync(customerId, context.Contact, ct);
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
            async (api, domain) =>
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
            },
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
                var present = await HasRecordAsync(api, domain, context.Record, ct);
                if (present.Outcome != ResellerClubOutcome.Ok)
                {
                    return NotDone(present);
                }

                return present.Value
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
            async (api, domain) =>
            {
                var hasCurrent = await HasRecordAsync(api, domain, context.Current, ct);
                if (hasCurrent.Outcome != ResellerClubOutcome.Ok)
                {
                    return NotDone(hasCurrent);
                }

                var hasUpdated = await HasRecordAsync(api, domain, context.Updated, ct);
                if (hasUpdated.Outcome != ResellerClubOutcome.Ok)
                {
                    return NotDone(hasUpdated);
                }

                if (ResellerClubDnsRecords.Same(context.Current, context.Updated))
                {
                    if (!hasCurrent.Value)
                    {
                        return ChangeAnswer.NotFound();
                    }

                    // Only the time to live or the priority differs: the registrar has no call the plugin can rely on
                    // to change them in place.
                    var unchanged = context.Current.Ttl == context.Updated.Ttl
                        && context.Current.Priority == context.Updated.Priority;
                    return unchanged
                        ? ChangeAnswer.AlreadyDone()
                        : ChangeAnswer.NotSupported();
                }

                if (!hasCurrent.Value)
                {
                    return hasUpdated.Value ? ChangeAnswer.AlreadyDone() : ChangeAnswer.NotFound();
                }

                // The new record goes in before the old one comes out, so a lost answer leaves a state the retry can
                // finish.
                if (!hasUpdated.Value)
                {
                    var added = Applied(await api.AddDnsRecordAsync(domain.Name, context.Updated, ct));
                    if (added.Outcome == PanelOperationOutcome.Refused)
                    {
                        return added;
                    }
                }

                return Applied(await api.DeleteDnsRecordAsync(domain.Name, context.Current, ct));
            },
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
                var present = await HasRecordAsync(api, domain, context.Record, ct);
                if (present.Outcome != ResellerClubOutcome.Ok)
                {
                    return NotDone(present);
                }

                return present.Value
                    ? Applied(await api.DeleteDnsRecordAsync(domain.Name, context.Record, ct))
                    : ChangeAnswer.AlreadyDone();
            },
            ct);
    }

    /// <inheritdoc/>
    public Task<ValueResult<IReadOnlyList<RegistrarTldPricing>, RegistrarRefusalReason>> GetTldPricingAsync(
        RegistrarPricingContext context,
        CancellationToken ct)
    {
        return Task.FromResult(ValueResult<IReadOnlyList<RegistrarTldPricing>, RegistrarRefusalReason>.NotSupported());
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
        return failed.Outcome switch
        {
            ResellerClubOutcome.NotFound => ValueResult<TValue, RegistrarRefusalReason>.NotFound(),
            ResellerClubOutcome.Refused when failed.Refusal is { } reason
                => ValueResult<TValue, RegistrarRefusalReason>.Refused(reason),
            _ => throw new InvalidOperationException("An answer that succeeded is not a failure."),
        };
    }

    /// <summary>Turns an answer that did not succeed into the answer of a change.</summary>
    /// <param name="failed">The answer: nothing found, or a refusal.</param>
    /// <returns>The matching not found or refused answer.</returns>
    /// <exception cref="InvalidOperationException"><paramref name="failed"/> succeeded.</exception>
    private static ChangeAnswer NotDone(ResellerClubAnswer failed)
    {
        return failed.Outcome switch
        {
            ResellerClubOutcome.NotFound => ChangeAnswer.NotFound(),
            ResellerClubOutcome.Refused when failed.Refusal is { } reason => ChangeAnswer.Refused(reason),
            _ => throw new InvalidOperationException("An answer that succeeded is not a failure."),
        };
    }

    /// <summary>Turns the answer of a change call into the answer of the operation.</summary>
    /// <param name="applied">What ResellerClub answered.</param>
    /// <returns>Succeeded, or the refusal.</returns>
    private static ChangeAnswer Applied(ResellerClubResult applied)
    {
        return applied.Refusal is { } reason ? ChangeAnswer.Refused(reason) : ChangeAnswer.Done();
    }

    /// <summary>Builds the client for the account of a call.</summary>
    /// <param name="connection">The saved registrar account.</param>
    /// <returns>
    /// The client, or <see langword="null"/> when the account lacks its id or key or its address cannot be used.
    /// </returns>
    private IResellerClubApi? ApiFor(RegistrarConnection connection)
    {
        var endpoint = ResellerClubEndpoint.TryCreate(connection);
        return endpoint is null ? null : new ResellerClubApiClient(_transport.CreateClient(), endpoint, Logger);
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
        return held.Outcome == ResellerClubOutcome.Ok && !string.Equals(
            held.Value.OrderId,
            domain.RegistrarRef,
            StringComparison.Ordinal)
            ? ResellerClubResult<ResellerClubDomain>.NotFound()
            : held;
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
        return requested.Count > 0
            ? Task.FromResult(
                ResellerClubResult<IReadOnlyList<string>>.Ok(
                    requested.Select(nameserver => nameserver.Trim().ToLowerInvariant()).ToList()))
            : api.GetDefaultNameserversAsync(customerId, ct);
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

        var held = await HeldAsync(api, domain, ct);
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

        var held = await HeldAsync(api, domain, ct);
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
    /// <exception cref="InvalidOperationException">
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
                    throw new InvalidOperationException(StateNotReported);
                }

                return state == context.Enabled
                    ? ChangeAnswer.AlreadyDone()
                    : Applied(await apply(api, domain.OrderId, context.Enabled));
            },
            ct);
    }

    /// <summary>Tells whether the zone of a domain already holds a record, found by its type, host and value.</summary>
    /// <param name="api">The client.</param>
    /// <param name="domain">The domain order.</param>
    /// <param name="record">The record to look for.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns><see langword="true"/> when the zone holds it.</returns>
    private static async Task<ResellerClubResult<bool>> HasRecordAsync(
        IResellerClubApi api,
        ResellerClubDomain domain,
        RegistrarDnsRecord record,
        CancellationToken ct)
    {
        var listed = await api.ListDnsRecordsAsync(domain.Name, record.Type, ct);
        return listed.Outcome == ResellerClubOutcome.Ok
            ? ResellerClubResult<bool>.Ok(listed.Value.Any(existing => ResellerClubDnsRecords.Same(existing, record)))
            : ResellerClubResult<bool>.Unfinished(listed);
    }
}
