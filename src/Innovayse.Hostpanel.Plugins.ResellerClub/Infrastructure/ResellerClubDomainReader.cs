using Hostpanel.Sdk.Plugins.Registrar;
using Innovayse.Hostpanel.Plugins.ResellerClub.Domain;
using Innovayse.Hostpanel.Plugins.ResellerClub.Domain.Enums;
using Innovayse.Hostpanel.Plugins.ResellerClub.Infrastructure.Configuration;
using Innovayse.Hostpanel.Plugins.ResellerClub.Infrastructure.Enums;
using Innovayse.Hostpanel.Plugins.ResellerClub.Infrastructure.Exceptions;
using Innovayse.Hostpanel.Plugins.ResellerClub.Infrastructure.Json;

namespace Innovayse.Hostpanel.Plugins.ResellerClub.Infrastructure;

/// <summary>
/// Reads the answer of a details call into a <see cref="ResellerClubDomain"/>, in the one place the shape of that
/// answer is known.
/// </summary>
internal static class ResellerClubDomainReader
{
    /// <summary>The most nameservers a domain can have at ResellerClub.</summary>
    private const int MaxNameservers = 13;

    /// <summary>
    /// The last moment a <see cref="DateTimeOffset"/> can hold, as seconds since the Unix epoch (the end of year 9999).
    /// </summary>
    private const long MaxUnixSeconds = 253402300799L;

    /// <summary>
    /// The current order statuses the knowledge base documents for a details answer, and the status each one stands
    /// for. An order that is not finished is written <c>InActive</c>.
    /// </summary>
    private static readonly Dictionary<string, ResellerClubDomainStatus> Known = new(StringComparer.OrdinalIgnoreCase)
    {
        [ResellerClubFields.StatusActive] = ResellerClubDomainStatus.Active,
        [ResellerClubFields.StatusInactive] = ResellerClubDomainStatus.Pending,
        [ResellerClubFields.StatusSuspended] = ResellerClubDomainStatus.Suspended,
        [ResellerClubFields.StatusPendingDeleteRestorable] = ResellerClubDomainStatus.PendingDeleteRestorable,
        [ResellerClubFields.StatusDeleted] = ResellerClubDomainStatus.Deleted,
        [ResellerClubFields.StatusArchived] = ResellerClubDomainStatus.Archived,
    };

    /// <summary>Reads one details answer.</summary>
    /// <param name="root">The answer.</param>
    /// <param name="expectedOrderId">
    /// The order the call asked about; an answer about another order is refused, so a misrouted answer is never
    /// mistaken for it.
    /// </param>
    /// <returns>The domain order.</returns>
    /// <exception cref="ResellerClubApiException">
    /// The answer is about another order, lacks the name or the status, or holds a status or an expiry the plugin does
    /// not understand.
    /// </exception>
    public static ResellerClubDomain Read(ResellerClubJsonObject root, string expectedOrderId)
    {
        if (!string.Equals(root.Text(ResellerClubFields.DetailsOrderId), expectedOrderId, StringComparison.Ordinal))
        {
            throw ResellerClubApiException.Unusable(
                ResellerClubPaths.DomainDetails,
                ResellerClubApiFault.WrongOrder);
        }

        var name = root.Text(ResellerClubFields.DetailsDomainName);
        if (string.IsNullOrWhiteSpace(name))
        {
            throw ResellerClubApiException.Unusable(
                ResellerClubPaths.DomainDetails,
                ResellerClubApiFault.MissingDomainName);
        }

        var locks = root.Texts(ResellerClubFields.OrderStatus);
        var secret = root.Text(ResellerClubFields.AuthorizationSecret);
        var registrant = root.Child(ResellerClubFields.RegistrantContact);
        var customerId = root.Text(ResellerClubFields.DetailsCustomerId);
        return new ResellerClubDomain(
            expectedOrderId,
            name.Trim().ToLowerInvariant(),
            ReadStatus(root.Text(ResellerClubFields.CurrentStatus)),
            ReadExpiry(root),
            root.Flag(ResellerClubFields.Recurring),
            root.Flag(ResellerClubFields.IsPrivacyProtected),
            locks?.Any(IsTransferLock),
            ReadNameservers(root),
            string.IsNullOrWhiteSpace(customerId) ? null : customerId.Trim(),
            string.IsNullOrWhiteSpace(secret) ? null : new RegistrarEppCode(secret),
            registrant is null ? null : ResellerClubContactMapper.FromWire(registrant, string.Empty));
    }

    /// <summary>Reads the nameservers of an answer: <c>ns1</c>, <c>ns2</c> and so on, until one is missing.</summary>
    /// <param name="root">The answer.</param>
    /// <returns>The nameservers, in order; empty when the answer has none.</returns>
    public static IReadOnlyList<string> ReadNameservers(ResellerClubJsonObject root)
    {
        var nameservers = new List<string>();
        for (var index = 1; index <= MaxNameservers; index++)
        {
            var nameserver = root.Text(ResellerClubFields.NameserverPrefix + index);
            if (string.IsNullOrWhiteSpace(nameserver))
            {
                break;
            }

            nameservers.Add(nameserver.Trim());
        }

        return nameservers;
    }

    /// <summary>Tells whether an entry of the order states is the transfer lock.</summary>
    /// <param name="entry">The entry.</param>
    /// <returns><see langword="true"/> when the domain is locked against transfer.</returns>
    private static bool IsTransferLock(string entry)
    {
        return string.Equals(entry, ResellerClubFields.TransferLock, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Reads where the order stands.</summary>
    /// <param name="text">The status text of the answer.</param>
    /// <returns>The status.</returns>
    /// <exception cref="ResellerClubApiException">The text is a status the knowledge base does not list.</exception>
    private static ResellerClubDomainStatus ReadStatus(string? text)
    {
        if (text is null || !Known.TryGetValue(text.Trim(), out var status))
        {
            throw ResellerClubApiException.Unusable(
                ResellerClubPaths.DomainDetails,
                ResellerClubApiFault.UnknownOrderStatus);
        }

        return status;
    }

    /// <summary>Reads the expiry of the order.</summary>
    /// <param name="root">The answer.</param>
    /// <returns>The expiry, or <see langword="null"/> when the answer has none.</returns>
    /// <exception cref="ResellerClubApiException">The answer has an expiry that is not a moment.</exception>
    private static DateTimeOffset? ReadExpiry(ResellerClubJsonObject root)
    {
        if (root.Text(ResellerClubFields.EndTime) is null)
        {
            return null;
        }

        if (root.Number(ResellerClubFields.EndTime) is not { } seconds || seconds > MaxUnixSeconds)
        {
            throw ResellerClubApiException.Unusable(
                ResellerClubPaths.DomainDetails,
                ResellerClubApiFault.InvalidExpiry);
        }

        return DateTimeOffset.FromUnixTimeSeconds(seconds);
    }
}
