using Hostpanel.Sdk.Plugins.Registrar;
using Innovayse.Hostpanel.Plugins.ResellerClub.Domain;
using Innovayse.Hostpanel.Plugins.ResellerClub.Domain.Enums;
using Innovayse.Hostpanel.Plugins.ResellerClub.Infrastructure.Configuration;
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

    /// <summary>The HTTP status reported when an answer is unusable; the call itself was an ordinary success.</summary>
    private const int AnswerStatus = 200;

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
            throw Unusable("the answer is about another order");
        }

        var name = root.Text(ResellerClubFields.DetailsDomainName);
        if (string.IsNullOrWhiteSpace(name))
        {
            throw Unusable("the answer holds no domain name");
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
            locks?.Any(
                entry => string.Equals(entry, ResellerClubFields.TransferLock, StringComparison.OrdinalIgnoreCase)),
            ReadNameservers(root),
            string.IsNullOrWhiteSpace(customerId) ? null : customerId.Trim(),
            string.IsNullOrWhiteSpace(secret) ? null : new RegistrarEppCode(secret),
            registrant is null ? null : ResellerClubContactMapper.FromWire(registrant));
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

    /// <summary>Reads where the order stands.</summary>
    /// <param name="text">The status text of the answer.</param>
    /// <returns>The status.</returns>
    /// <exception cref="ResellerClubApiException">The text is a status the plugin does not know.</exception>
    private static ResellerClubDomainStatus ReadStatus(string? text)
    {
        if (string.Equals(text, ResellerClubFields.StatusActive, StringComparison.OrdinalIgnoreCase))
        {
            return ResellerClubDomainStatus.Active;
        }

        if (string.Equals(text, ResellerClubFields.StatusInactive, StringComparison.OrdinalIgnoreCase))
        {
            return ResellerClubDomainStatus.Pending;
        }

        throw Unusable("the order has a status this plugin does not know");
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
            throw Unusable("the expiry is not a moment");
        }

        return DateTimeOffset.FromUnixTimeSeconds(seconds);
    }

    /// <summary>Builds the failure for an answer that cannot be used.</summary>
    /// <param name="problem">What was wrong, in words that carry no registrar text.</param>
    /// <returns>The exception to throw.</returns>
    private static ResellerClubApiException Unusable(string problem)
    {
        return new ResellerClubApiException(ResellerClubPaths.DomainDetails, AnswerStatus, problem);
    }
}
