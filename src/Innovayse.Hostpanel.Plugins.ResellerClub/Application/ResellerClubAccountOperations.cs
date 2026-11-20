using Hostpanel.Sdk.Plugins.Enums;
using Hostpanel.Sdk.Plugins.Provisioning;
using Hostpanel.Sdk.Plugins.Registrar;
using Hostpanel.Sdk.Plugins.Results;
using Innovayse.Hostpanel.Plugins.ResellerClub.Domain.Enums;
using Microsoft.Extensions.Logging;
using static Innovayse.Hostpanel.Plugins.ResellerClub.Application.ResellerClubOutcomes;

namespace Innovayse.Hostpanel.Plugins.ResellerClub.Application;

/// <summary>
/// The operations about the reseller account itself and not about one domain: the price list and the connection test.
/// </summary>
internal sealed class ResellerClubAccountOperations
{
    /// <summary>Builds the client of a call.</summary>
    private readonly ResellerClubDomainLoader _loader;

    /// <summary>Records a failed connection test by the type of the failure only.</summary>
    private readonly ILogger _logger;

    /// <summary>Initializes a new instance of the <see cref="ResellerClubAccountOperations"/> class.</summary>
    /// <param name="loader">Builds the client of a call.</param>
    /// <param name="logger">Records a failed connection test by the type of the failure only.</param>
    public ResellerClubAccountOperations(ResellerClubDomainLoader loader, ILogger logger)
    {
        _loader = loader;
        _logger = logger;
    }

    /// <summary>Reads what the registrar charges the reseller for each top level domain.</summary>
    /// <param name="context">The account.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The prices, or a refusal for an account that is not usable.</returns>
    public async Task<ValueResult<IReadOnlyList<RegistrarTldPricing>, RegistrarRefusalReason>> GetTldPricingAsync(
        RegistrarPricingContext context,
        CancellationToken ct)
    {
        var api = _loader.ApiFor(context.Connection);
        if (api is null)
        {
            return NotConfigured<IReadOnlyList<RegistrarTldPricing>>();
        }

        var priced = await api.GetTldPricingAsync(ct);
        return priced.Outcome == ResellerClubOutcome.Ok
            ? ValueResult<IReadOnlyList<RegistrarTldPricing>, RegistrarRefusalReason>.Done(priced.Value)
            : NotDone<IReadOnlyList<RegistrarTldPricing>>(priced);
    }

    /// <summary>Tests the connection with a read that changes nothing.</summary>
    /// <param name="context">The account.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The outcome of the test; an unreachable registrar is an outcome and never an exception.</returns>
    public async Task<PanelConnectionTestResult> TestConnectionAsync(
        RegistrarTestConnectionContext context,
        CancellationToken ct)
    {
        var api = _loader.ApiFor(context.Connection);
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
            _logger.LogWarning("The ResellerClub connection test failed ({Problem}).", ex.GetType().Name);
            return PanelConnectionTestResult.Failed(PanelConnectionOutcome.Unreachable);
        }
    }
}
