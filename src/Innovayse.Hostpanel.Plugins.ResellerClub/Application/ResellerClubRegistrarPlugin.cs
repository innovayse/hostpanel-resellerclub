using Hostpanel.Sdk.Base;
using Hostpanel.Sdk.Plugins.Enums;
using Hostpanel.Sdk.Plugins.Provisioning;
using Hostpanel.Sdk.Plugins.Registrar;
using Hostpanel.Sdk.Plugins.Results;
using Innovayse.Hostpanel.Plugins.ResellerClub.Application.Interfaces;
using Innovayse.Hostpanel.Plugins.ResellerClub.Domain;
using Innovayse.Hostpanel.Plugins.ResellerClub.Infrastructure;
using Innovayse.Hostpanel.Plugins.ResellerClub.Infrastructure.Configuration;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace Innovayse.Hostpanel.Plugins.ResellerClub.Application;

/// <summary>
/// The ResellerClub reseller API as a Hostpanel registrar plugin (<see cref="IRegistrarOperationsPlugin"/>). This is the
/// entry point named in <c>plugin.json</c> and the one place that composes the Infrastructure client. One instance
/// serves the one reseller account each call carries, and the plugin keeps no state between calls. The reference the
/// host keeps for a domain is its ResellerClub order id. Every change first looks at what the registrar holds and acts
/// only when the wanted state is not already there, so a call the host repeats after a lost answer ends in the same
/// state and answers <see cref="PanelOperationOutcome.AlreadyApplied"/>.
/// </summary>
/// <remarks>
/// <para>
/// The plugin implements the main interface only. ResellerClub has no WHOIS lookup and no call that switches DNS
/// management off, so <see cref="IRegistrarWhoisPlugin"/> and <see cref="IRegistrarDnsManagementPlugin"/> are left out.
/// ResellerClub does have e-mail forwarding calls, but they need the e-mail service of the order, part of the mail calls
/// is deprecated in favour of a separate mail panel, and the calls that switch the service on and off and that list,
/// change and remove a rule are not verified, so <see cref="IRegistrarEmailForwardingPlugin"/> is left out too. That is
/// a choice and not a missing API. None of the three is answered with something made up (see the README).
/// </para>
/// <para>
/// ResellerClub states no error code, only a sentence, so a refusal is answered only for a whole sentence the vendor
/// documents. An outage, a timeout, a throttled call, an answer that is not the API and any other error sentence throw
/// a <see cref="ResellerClubApiException"/> with a typed fault, so the host treats the operation as unfinished and
/// retries it. No answer, no log line and no exception carries the API key, an authorization code, a contact detail or
/// the registrar's own text.
/// </para>
/// </remarks>
public sealed class ResellerClubRegistrarPlugin : RegistrarProviderBase, IRegistrarOperationsPlugin
{
    /// <summary>The plugin id as declared in plugin.json.</summary>
    public const string PluginId = "resellerclub";

    /// <summary>The operations that sell a domain or follow an order.</summary>
    private readonly ResellerClubOrderOperations _orders;

    /// <summary>The operations that change or read a setting of a domain.</summary>
    private readonly ResellerClubDomainOperations _domains;

    /// <summary>The operations on the DNS records of a domain.</summary>
    private readonly ResellerClubDnsOperations _dns;

    /// <summary>The operations about the reseller account.</summary>
    private readonly ResellerClubAccountOperations _account;

    /// <summary>Initializes the plugin; called by the plugin activator through its one public constructor.</summary>
    /// <param name="configuration">
    /// The configuration the host composed for this plugin; the account arrives with each call, so it holds nothing the
    /// plugin reads.
    /// </param>
    /// <param name="logger">Structured logger.</param>
    /// <param name="transport">
    /// The host's transport, which creates the client every registrar request is sent on.
    /// </param>
    public ResellerClubRegistrarPlugin(
        IConfiguration configuration,
        ILogger<ResellerClubRegistrarPlugin> logger,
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
    internal ResellerClubRegistrarPlugin(
        IConfiguration configuration,
        ILogger<ResellerClubRegistrarPlugin> logger,
        IPanelTransport transport,
        TimeProvider time)
        : base(PluginId, configuration, logger)
    {
        var loader = new ResellerClubDomainLoader(connection => ApiFor(connection, transport, time));
        _orders = new ResellerClubOrderOperations(loader, Logger);
        _domains = new ResellerClubDomainOperations(loader);
        _dns = new ResellerClubDnsOperations(loader);
        _account = new ResellerClubAccountOperations(loader, Logger);
    }

    /// <inheritdoc/>
    public Task<ValueResult<RegistrarAvailability, RegistrarRefusalReason>> CheckAvailabilityAsync(
        RegistrarAvailabilityContext context,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(context);
        return _orders.CheckAvailabilityAsync(context, ct);
    }

    /// <inheritdoc/>
    public Task<ValueResult<RegistrarOrder, RegistrarRefusalReason>> RegisterAsync(
        RegistrarRegisterContext context,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(context);
        return _orders.RegisterAsync(context, ct);
    }

    /// <inheritdoc/>
    public Task<ValueResult<RegistrarOrder, RegistrarRefusalReason>> TransferAsync(
        RegistrarTransferContext context,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(context);
        return _orders.TransferAsync(context, ct);
    }

    /// <inheritdoc/>
    public Task<ValueResult<RegistrarOrder, RegistrarRefusalReason>> RenewAsync(
        RegistrarRenewContext context,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(context);
        return _orders.RenewAsync(context, ct);
    }

    /// <inheritdoc/>
    public Task<ValueResult<RegistrarOrder, RegistrarRefusalReason>> CheckDomainActiveAsync(
        RegistrarDomainContext context,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(context);
        return _orders.CheckDomainActiveAsync(context, ct);
    }

    /// <inheritdoc/>
    /// <remarks>
    /// ResellerClub does not document what happens to the order of a cancelled transfer. A repeat is answered
    /// <see cref="PanelOperationOutcome.AlreadyApplied"/> when the order is still listed as <c>Deleted</c> or
    /// <c>Archived</c>. When the registrar drops the order from its lists, the repeat finds no domain and is answered
    /// <see cref="PanelOperationOutcome.NotFound"/>, which cannot be told from a transfer that never existed.
    /// </remarks>
    public Task<OperationResult<RegistrarRefusalReason>> CancelTransferAsync(
        RegistrarDomainContext context,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(context);
        return _orders.CancelTransferAsync(context, ct);
    }

    /// <inheritdoc/>
    public Task<OperationResult<RegistrarRefusalReason>> InitiateOutgoingTransferAsync(
        RegistrarDomainContext context,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(context);
        return _domains.InitiateOutgoingTransferAsync(context, ct);
    }

    /// <inheritdoc/>
    public Task<ValueResult<RegistrarEppCode, RegistrarRefusalReason>> GetEppCodeAsync(
        RegistrarDomainContext context,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(context);
        return _domains.GetEppCodeAsync(context, ct);
    }

    /// <inheritdoc/>
    public Task<OperationResult<RegistrarRefusalReason>> SetNameserversAsync(
        RegistrarNameserversContext context,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(context);
        return _domains.SetNameserversAsync(context, ct);
    }

    /// <inheritdoc/>
    public Task<OperationResult<RegistrarRefusalReason>> SetAutoRenewAsync(
        RegistrarFlagContext context,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(context);
        return _domains.SetAutoRenewAsync(context, ct);
    }

    /// <inheritdoc/>
    public Task<OperationResult<RegistrarRefusalReason>> SetWhoisPrivacyAsync(
        RegistrarFlagContext context,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(context);
        return _domains.SetWhoisPrivacyAsync(context, ct);
    }

    /// <inheritdoc/>
    public Task<OperationResult<RegistrarRefusalReason>> SetRegistrarLockAsync(
        RegistrarFlagContext context,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(context);
        return _domains.SetRegistrarLockAsync(context, ct);
    }

    /// <inheritdoc/>
    public Task<ValueResult<RegistrarContact, RegistrarRefusalReason>> GetContactAsync(
        RegistrarDomainContext context,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(context);
        return _domains.GetContactAsync(context, ct);
    }

    /// <inheritdoc/>
    public Task<OperationResult<RegistrarRefusalReason>> SetContactAsync(
        RegistrarContactContext context,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(context);
        return _domains.SetContactAsync(context, ct);
    }

    /// <inheritdoc/>
    public Task<ValueResult<IReadOnlyList<RegistrarDnsRecord>, RegistrarRefusalReason>> GetDnsRecordsAsync(
        RegistrarDomainContext context,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(context);
        return _dns.GetAsync(context, ct);
    }

    /// <inheritdoc/>
    public Task<OperationResult<RegistrarRefusalReason>> AddDnsRecordAsync(
        RegistrarDnsRecordContext context,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(context);
        return _dns.AddAsync(context, ct);
    }

    /// <inheritdoc/>
    public Task<OperationResult<RegistrarRefusalReason>> UpdateDnsRecordAsync(
        RegistrarDnsRecordUpdateContext context,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(context);
        return _dns.UpdateAsync(context, ct);
    }

    /// <inheritdoc/>
    public Task<OperationResult<RegistrarRefusalReason>> DeleteDnsRecordAsync(
        RegistrarDnsRecordRemovalContext context,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(context);
        return _dns.DeleteAsync(context, ct);
    }

    /// <inheritdoc/>
    public Task<ValueResult<IReadOnlyList<RegistrarTldPricing>, RegistrarRefusalReason>> GetTldPricingAsync(
        RegistrarPricingContext context,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(context);
        return _account.GetTldPricingAsync(context, ct);
    }

    /// <inheritdoc/>
    public Task<PanelConnectionTestResult> TestConnectionAsync(
        RegistrarTestConnectionContext context,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(context);
        return _account.TestConnectionAsync(context, ct);
    }

    /// <summary>Builds the client for the account of a call.</summary>
    /// <param name="connection">The saved registrar account.</param>
    /// <param name="transport">The host's transport, which creates the client every request is sent on.</param>
    /// <param name="time">The clock the deadline of every call to the registrar runs on.</param>
    /// <returns>
    /// The client, or <see langword="null"/> when the account lacks its id or key or its address is not a ResellerClub
    /// one.
    /// </returns>
    private IResellerClubApi? ApiFor(RegistrarConnection connection, IPanelTransport transport, TimeProvider time)
    {
        var endpoint = ResellerClubEndpoint.TryCreate(connection);
        return endpoint is null ? null : new ResellerClubApiClient(transport.CreateClient(), endpoint, Logger, time);
    }
}
