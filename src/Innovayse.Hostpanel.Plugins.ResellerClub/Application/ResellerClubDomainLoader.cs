using Hostpanel.Sdk.Plugins.Enums;
using Hostpanel.Sdk.Plugins.Registrar;
using Hostpanel.Sdk.Plugins.Results;
using Innovayse.Hostpanel.Plugins.ResellerClub.Application.Interfaces;
using Innovayse.Hostpanel.Plugins.ResellerClub.Domain;
using Innovayse.Hostpanel.Plugins.ResellerClub.Domain.Enums;

namespace Innovayse.Hostpanel.Plugins.ResellerClub.Application;

/// <summary>
/// Reads the state ResellerClub holds before an operation changes it. Every change starts here, so a repeat finds the
/// work already done and is answered as such, and a domain the account does not hold is told apart from a refusal. It
/// also builds the client for the account of a call, through the function the entry point hands it.
/// </summary>
internal sealed class ResellerClubDomainLoader
{
    /// <summary>Builds the client for the account of a call, or nothing when the account is not usable.</summary>
    private readonly Func<RegistrarConnection, IResellerClubApi?> _apiFor;

    /// <summary>Initializes a new instance of the <see cref="ResellerClubDomainLoader"/> class.</summary>
    /// <param name="apiFor">Builds the client for the account of a call, or nothing when the account is not usable.</param>
    public ResellerClubDomainLoader(Func<RegistrarConnection, IResellerClubApi?> apiFor)
    {
        _apiFor = apiFor;
    }

    /// <summary>Tells whether the account no longer holds an order: it was deleted or archived.</summary>
    /// <param name="status">Where the order stands.</param>
    /// <returns><see langword="true"/> for a deleted or an archived order.</returns>
    public static bool IsGone(ResellerClubDomainStatus status)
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
    public static ResellerClubResult<ResellerClubDomain> InService(ResellerClubResult<ResellerClubDomain> held)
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

    /// <summary>Finds a domain by name among the orders of the account and reads it.</summary>
    /// <param name="api">The client.</param>
    /// <param name="name">The fully qualified domain name, in lower case.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>
    /// The order, <see cref="ResellerClubOutcome.NotFound"/> when the account holds no such domain, or a refusal.
    /// </returns>
    public static async Task<ResellerClubResult<ResellerClubDomain>> FindHeldAsync(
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
    public static async Task<ResellerClubResult<ResellerClubDomain>> HeldAsync(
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

    /// <summary>Builds the client for the account of a call.</summary>
    /// <param name="connection">The saved registrar account.</param>
    /// <returns>
    /// The client, or <see langword="null"/> when the account lacks its id or key or its address is not a ResellerClub
    /// one.
    /// </returns>
    public IResellerClubApi? ApiFor(RegistrarConnection connection)
    {
        return _apiFor(connection);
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
    public async Task<ValueResult<TValue, RegistrarRefusalReason>> ReadDomainAsync<TValue>(
        RegistrarConnection connection,
        RegistrarDomain domain,
        Func<IResellerClubApi, ResellerClubDomain, Task<ValueResult<TValue, RegistrarRefusalReason>>> read,
        CancellationToken ct)
        where TValue : class
    {
        var api = ApiFor(connection);
        if (api is null)
        {
            return ResellerClubOutcomes.NotConfigured<TValue>();
        }

        var held = InService(await HeldAsync(api, domain, ct));
        return held.Outcome == ResellerClubOutcome.Ok
            ? await read(api, held.Value)
            : ResellerClubOutcomes.NotDone<TValue>(held);
    }

    /// <summary>Runs a change on a domain the account holds.</summary>
    /// <param name="connection">The saved registrar account.</param>
    /// <param name="domain">The domain as the host addresses it.</param>
    /// <param name="change">Makes the change, given the client and the order as it is now.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The answer of the change, nothing found when the account holds no such domain, or a refusal.</returns>
    public async Task<OperationResult<RegistrarRefusalReason>> ChangeDomainAsync(
        RegistrarConnection connection,
        RegistrarDomain domain,
        Func<IResellerClubApi, ResellerClubDomain, Task<OperationResult<RegistrarRefusalReason>>> change,
        CancellationToken ct)
    {
        var api = ApiFor(connection);
        if (api is null)
        {
            return ResellerClubOutcomes.NotConfigured();
        }

        var held = InService(await HeldAsync(api, domain, ct));
        return held.Outcome == ResellerClubOutcome.Ok
            ? await change(api, held.Value)
            : ResellerClubOutcomes.NotDone(held);
    }
}
