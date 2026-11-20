using Hostpanel.Sdk.Plugins.Enums;
using Hostpanel.Sdk.Plugins.Registrar;
using Hostpanel.Sdk.Plugins.Results;
using Innovayse.Hostpanel.Plugins.ResellerClub.Domain;
using Innovayse.Hostpanel.Plugins.ResellerClub.Domain.Enums;
using ChangeAnswer = Hostpanel.Sdk.Plugins.Results.OperationResult<Hostpanel.Sdk.Plugins.Enums.RegistrarRefusalReason>;

namespace Innovayse.Hostpanel.Plugins.ResellerClub.Application;

/// <summary>
/// The answers the operations of the plugin give in the same way: an order the registrar holds, an account that is not
/// usable, an answer that did not succeed, and the details answer that leaves out what a change depends on. They are
/// written once here, so every operation answers the same state the same way.
/// </summary>
internal static class ResellerClubOutcomes
{
    /// <summary>
    /// Describes a domain order as the order the host keeps: the reference, the expiry, and whether the registrar still
    /// works on it.
    /// </summary>
    /// <param name="domain">The order as ResellerClub holds it.</param>
    /// <returns>The order.</returns>
    public static RegistrarOrder OrderOf(ResellerClubDomain domain)
    {
        return new RegistrarOrder(domain.OrderId, domain.ExpiresAt, domain.Status != ResellerClubDomainStatus.Active);
    }

    /// <summary>Answers an order operation with the order the registrar holds.</summary>
    /// <param name="domain">The order as ResellerClub holds it.</param>
    /// <returns>The order, as a success.</returns>
    public static ValueResult<RegistrarOrder, RegistrarRefusalReason> OrderDone(ResellerClubDomain domain)
    {
        return ValueResult<RegistrarOrder, RegistrarRefusalReason>.Done(OrderOf(domain));
    }

    /// <summary>Answers an order operation whose work an earlier attempt already did.</summary>
    /// <param name="domain">The order as ResellerClub holds it.</param>
    /// <returns>The order, as already applied.</returns>
    public static ValueResult<RegistrarOrder, RegistrarRefusalReason> OrderAlreadyDone(ResellerClubDomain domain)
    {
        return ValueResult<RegistrarOrder, RegistrarRefusalReason>.AlreadyDone(OrderOf(domain));
    }

    /// <summary>Answers an order operation with a refusal.</summary>
    /// <param name="reason">Why the operation is refused.</param>
    /// <returns>The refusal.</returns>
    public static ValueResult<RegistrarOrder, RegistrarRefusalReason> OrderRefused(RegistrarRefusalReason reason)
    {
        return ValueResult<RegistrarOrder, RegistrarRefusalReason>.Refused(reason);
    }

    /// <summary>Builds the answer of a value operation for a plugin whose account is not usable.</summary>
    /// <typeparam name="TValue">The value the operation answers.</typeparam>
    /// <returns>
    /// A refusal with <see cref="RegistrarRefusalReason.AccessDenied"/>: nothing was sent, so nothing can be a success.
    /// </returns>
    public static ValueResult<TValue, RegistrarRefusalReason> NotConfigured<TValue>()
        where TValue : class
    {
        return ValueResult<TValue, RegistrarRefusalReason>.Refused(RegistrarRefusalReason.AccessDenied);
    }

    /// <summary>Builds the answer of a change for a plugin whose account is not usable.</summary>
    /// <returns>A refusal with <see cref="RegistrarRefusalReason.AccessDenied"/>.</returns>
    public static ChangeAnswer NotConfigured()
    {
        return ChangeAnswer.Refused(RegistrarRefusalReason.AccessDenied);
    }

    /// <summary>Turns an answer that did not succeed into the answer of a value operation.</summary>
    /// <typeparam name="TValue">The value the operation answers.</typeparam>
    /// <param name="failed">The answer: nothing found, or a refusal.</param>
    /// <returns>The matching not found or refused answer.</returns>
    /// <exception cref="InvalidOperationException"><paramref name="failed"/> succeeded.</exception>
    public static ValueResult<TValue, RegistrarRefusalReason> NotDone<TValue>(ResellerClubAnswer failed)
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
    public static ChangeAnswer NotDone(ResellerClubAnswer failed)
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
    public static ChangeAnswer Applied(ResellerClubResult applied)
    {
        return applied.Refusal is { } reason ? ChangeAnswer.Refused(reason) : ChangeAnswer.Done();
    }

    /// <summary>Builds the failure for a details answer that leaves out what a change depends on.</summary>
    /// <returns>The exception to throw: the outcome is unknown, so the host retries.</returns>
    public static ResellerClubApiException NotReported()
    {
        return ResellerClubApiException.Unusable(ResellerClubApiFault.StateNotReported);
    }
}
