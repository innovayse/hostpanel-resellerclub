using System.Globalization;
using System.Net;
using Hostpanel.Sdk.Plugins.Enums;
using Hostpanel.Sdk.Plugins.Registrar;
using Innovayse.Hostpanel.Plugins.ResellerClub.Application.Interfaces;
using Innovayse.Hostpanel.Plugins.ResellerClub.Domain;
using Innovayse.Hostpanel.Plugins.ResellerClub.Domain.Enums;
using Innovayse.Hostpanel.Plugins.ResellerClub.Infrastructure.Configuration;
using Innovayse.Hostpanel.Plugins.ResellerClub.Infrastructure.Exceptions;
using Innovayse.Hostpanel.Plugins.ResellerClub.Infrastructure.Json;
using Microsoft.Extensions.Logging;

namespace Innovayse.Hostpanel.Plugins.ResellerClub.Infrastructure;

/// <summary>
/// The ResellerClub HTTP API as the <see cref="IResellerClubApi"/> port: it builds each call, sends it through
/// <see cref="ResellerClubSender"/> and reads the answer into the plugin's own types. Nothing the registrar said leaves
/// this
/// class except as a <see cref="RegistrarRefusalReason"/>.
/// </summary>
internal sealed class ResellerClubApiClient : IResellerClubApi
{
    /// <summary>How many rows one page of a search holds.</summary>
    private const int PageSize = 50;

    /// <summary>
    /// How many pages of a search the plugin reads before it gives up, so a search that never ends cannot run for ever.
    /// </summary>
    private const int MaxPages = 20;

    /// <summary>How many rows the call that only counts asks for.</summary>
    private const int CountProbeSize = 1;

    /// <summary>The first page of a search.</summary>
    private const int FirstPage = 1;

    /// <summary>The HTTP status reported when an answer is unusable; the call itself was an ordinary success.</summary>
    private const int AnswerStatus = (int)HttpStatusCode.OK;

    /// <summary>The refusals a registration can answer.</summary>
    private static readonly RegistrarRefusalReason[] RegistrationRefusals =
    [
        RegistrarRefusalReason.DomainUnavailable,
        RegistrarRefusalReason.ContactInvalid,
        RegistrarRefusalReason.InsufficientFunds,
        RegistrarRefusalReason.TldNotSupported,
        RegistrarRefusalReason.NameserverInvalid,
    ];

    /// <summary>The refusals an incoming transfer can answer.</summary>
    private static readonly RegistrarRefusalReason[] TransferRefusals =
    [
        RegistrarRefusalReason.EppCodeInvalid,
        RegistrarRefusalReason.TransferNotAllowed,
        RegistrarRefusalReason.ContactInvalid,
        RegistrarRefusalReason.InsufficientFunds,
        RegistrarRefusalReason.DomainUnavailable,
        RegistrarRefusalReason.TldNotSupported,
    ];

    /// <summary>
    /// The refusals nothing but a rejected credential can cause: none of the plugin's own reasons apply.
    /// </summary>
    private static readonly RegistrarRefusalReason[] NoRefusals = [];

    /// <summary>Sends the calls and decides what the answers mean.</summary>
    private readonly ResellerClubSender _sender;

    /// <summary>Initializes the client.</summary>
    /// <param name="http">The client created by the host's transport for this operation.</param>
    /// <param name="endpoint">Where the API answers and the credentials to sign with.</param>
    /// <param name="logger">Structured logger.</param>
    public ResellerClubApiClient(HttpClient http, ResellerClubEndpoint endpoint, ILogger logger)
    {
        _sender = new ResellerClubSender(http, endpoint, logger);
    }

    /// <inheritdoc/>
    public async Task<ResellerClubResult<int>> CountDomainsAsync(CancellationToken ct)
    {
        var sent = await _sender.SendAsync(
            Call(ResellerClubPaths.DomainSearch, NoRefusals, Page(CountProbeSize, FirstPage)),
            ct);
        if (sent.Outcome != ResellerClubOutcome.Ok)
        {
            return ResellerClubResult<int>.Unfinished(sent);
        }

        if (sent.Value.Root.Number(ResellerClubFields.RowsInTotal) is not { } count || count > int.MaxValue)
        {
            throw Unusable(ResellerClubPaths.DomainSearch, "the answer holds no count");
        }

        return ResellerClubResult<int>.Ok((int)count);
    }

    /// <inheritdoc/>
    public async Task<ResellerClubResult<bool>> CheckAvailabilityAsync(
        ResellerClubDomainName name,
        CancellationToken ct)
    {
        var call = Call(
            ResellerClubPaths.DomainAvailable,
            [RegistrarRefusalReason.TldNotSupported],
            Pair(ResellerClubFields.DomainName, name.Label),
            Pair(ResellerClubFields.Tlds, name.Tld));
        var sent = await _sender.SendAsync(call, ct);
        if (sent.Outcome != ResellerClubOutcome.Ok)
        {
            return ResellerClubResult<bool>.Unfinished(sent);
        }

        var availability = sent.Value.Root.Child(name.FullName)?.Text(ResellerClubFields.Status);
        if (string.Equals(availability, ResellerClubFields.Available, StringComparison.OrdinalIgnoreCase))
        {
            return ResellerClubResult<bool>.Ok(true);
        }

        var taken = string.Equals(availability, ResellerClubFields.TakenThroughUs, StringComparison.OrdinalIgnoreCase)
            || string.Equals(availability, ResellerClubFields.TakenThroughOthers, StringComparison.OrdinalIgnoreCase);
        return taken
            ? ResellerClubResult<bool>.Ok(false)
            : throw Unusable(ResellerClubPaths.DomainAvailable, "the answer holds no availability the plugin knows");
    }

    /// <inheritdoc/>
    public async Task<ResellerClubResult<string>> FindOrderIdAsync(string domainName, CancellationToken ct)
    {
        var rows = await SearchRowsAsync(
            ResellerClubPaths.DomainSearch,
            NoRefusals,
            [Pair(ResellerClubFields.DomainName, domainName)],
            ct);
        if (rows.Outcome != ResellerClubOutcome.Ok)
        {
            return ResellerClubResult<string>.Unfinished(rows);
        }

        // The search matches part of a name, so the row of this very domain is picked out.
        foreach (var row in rows.Value)
        {
            var rowName = row.Text(ResellerClubFields.RowDomainName)?.Trim();
            if (!string.Equals(rowName, domainName, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var orderId = row.Text(ResellerClubFields.RowOrderId);
            return string.IsNullOrWhiteSpace(orderId)
                ? throw Unusable(ResellerClubPaths.DomainSearch, "a row holds no order id")
                : ResellerClubResult<string>.Ok(orderId.Trim());
        }

        return ResellerClubResult<string>.NotFound();
    }

    /// <inheritdoc/>
    public async Task<ResellerClubResult<ResellerClubDomain>> GetDomainAsync(string orderId, CancellationToken ct)
    {
        var call = Call(
            ResellerClubPaths.DomainDetails,
            NoRefusals,
            Pair(ResellerClubFields.OrderId, orderId),
            Pair(ResellerClubFields.Options, ResellerClubFields.OptionsAll));
        var sent = await _sender.SendAsync(call, ct);
        return sent.Outcome == ResellerClubOutcome.Ok
            ? ResellerClubResult<ResellerClubDomain>.Ok(ResellerClubDomainReader.Read(sent.Value.Root, orderId))
            : ResellerClubResult<ResellerClubDomain>.Unfinished(sent);
    }

    /// <inheritdoc/>
    public async Task<ResellerClubResult<string>> EnsureCustomerAsync(RegistrarContact contact, CancellationToken ct)
    {
        var email = contact.Email.Trim();
        var rows = await SearchRowsAsync(
            ResellerClubPaths.CustomerSearch,
            NoRefusals,
            [Pair(ResellerClubFields.Username, email)],
            ct);
        if (rows.Outcome != ResellerClubOutcome.Ok)
        {
            return ResellerClubResult<string>.Unfinished(rows);
        }

        foreach (var row in rows.Value)
        {
            var rowName = row.Text(ResellerClubFields.RowCustomerUsername)?.Trim();
            if (string.Equals(rowName, email, StringComparison.OrdinalIgnoreCase))
            {
                return ResellerClubResult<string>.Ok(
                    RequireId(ResellerClubPaths.CustomerSearch, row.Text(ResellerClubFields.RowCustomerId)));
            }
        }

        // The customer never signs in: the host acts for it, so the password is random and is not kept.
        var fields = ResellerClubContactMapper.ToFields(contact).Where(
            field => field.Key != ResellerClubFields.Email).ToList();
        fields.Add(Pair(ResellerClubFields.Username, email));
        fields.Add(Pair(ResellerClubFields.Password, ResellerClubPasswords.Generate()));
        fields.Add(Pair(ResellerClubFields.LanguagePreference, ResellerClubFields.EnglishLanguage));
        var sent = await _sender.SendAsync(
            new ResellerClubCall(ResellerClubPaths.CustomerSignup, fields, [RegistrarRefusalReason.ContactInvalid]),
            ct);
        return sent.Outcome == ResellerClubOutcome.Ok
            ? ResellerClubResult<string>.Ok(RequireId(ResellerClubPaths.CustomerSignup, sent.Value.Root.Scalar()))
            : ResellerClubResult<string>.Unfinished(sent);
    }

    /// <inheritdoc/>
    public async Task<ResellerClubResult<string>> AddContactAsync(
        string customerId,
        RegistrarContact contact,
        CancellationToken ct)
    {
        var fields = ResellerClubContactMapper.ToFields(contact);
        fields.Add(Pair(ResellerClubFields.CustomerId, customerId));
        fields.Add(Pair(ResellerClubFields.Type, ResellerClubFields.ContactType));
        var sent = await _sender.SendAsync(
            new ResellerClubCall(ResellerClubPaths.ContactAdd, fields, [RegistrarRefusalReason.ContactInvalid]),
            ct);
        return sent.Outcome == ResellerClubOutcome.Ok
            ? ResellerClubResult<string>.Ok(RequireId(ResellerClubPaths.ContactAdd, sent.Value.Root.Scalar()))
            : ResellerClubResult<string>.Unfinished(sent);
    }

    /// <inheritdoc/>
    public async Task<ResellerClubResult<IReadOnlyList<string>>> GetDefaultNameserversAsync(
        string customerId,
        CancellationToken ct)
    {
        var sent = await _sender.SendAsync(
            Call(
                ResellerClubPaths.CustomerDefaultNameservers,
                NoRefusals,
                Pair(ResellerClubFields.CustomerId, customerId)),
            ct);
        if (sent.Outcome != ResellerClubOutcome.Ok)
        {
            return ResellerClubResult<IReadOnlyList<string>>.Unfinished(sent);
        }

        var nameservers = ResellerClubDomainReader.ReadNameservers(sent.Value.Root);
        return nameservers.Count == 0
            ? throw Unusable(ResellerClubPaths.CustomerDefaultNameservers, "the answer holds no nameservers")
            : ResellerClubResult<IReadOnlyList<string>>.Ok(nameservers);
    }

    /// <inheritdoc/>
    public async Task<ResellerClubResult<string>> RegisterAsync(
        ResellerClubRegistration registration,
        CancellationToken ct)
    {
        var fields = new List<KeyValuePair<string, string>>
        {
            Pair(ResellerClubFields.DomainName, registration.DomainName),
            Pair(ResellerClubFields.Years, registration.Years.ToString(CultureInfo.InvariantCulture)),
        };
        fields.AddRange(registration.Nameservers.Select(nameserver => Pair(ResellerClubFields.Nameserver, nameserver)));
        fields.AddRange(
            PurchaseFields(
                registration.CustomerId,
                registration.ContactId,
                registration.WhoisPrivacy,
                registration.AutoRenew));
        var sent = await _sender.SendAsync(
            new ResellerClubCall(ResellerClubPaths.DomainRegister, fields, RegistrationRefusals),
            ct);
        return sent.Outcome == ResellerClubOutcome.Ok
            ? ResellerClubResult<string>.Ok(
                RequireId(ResellerClubPaths.DomainRegister, sent.Value.Root.Text(ResellerClubFields.EntityId)))
            : ResellerClubResult<string>.Unfinished(sent);
    }

    /// <inheritdoc/>
    public async Task<ResellerClubResult<string>> TransferAsync(
        ResellerClubTransferRequest transfer,
        CancellationToken ct)
    {
        var fields = new List<KeyValuePair<string, string>>
        {
            Pair(ResellerClubFields.DomainName, transfer.DomainName),
            Pair(ResellerClubFields.AuthCode, transfer.EppCode),
        };
        fields.AddRange(PurchaseFields(transfer.CustomerId, transfer.ContactId, transfer.WhoisPrivacy, false));
        var sent = await _sender.SendAsync(
            new ResellerClubCall(ResellerClubPaths.DomainTransfer, fields, TransferRefusals),
            ct);
        return sent.Outcome == ResellerClubOutcome.Ok
            ? ResellerClubResult<string>.Ok(
                RequireId(ResellerClubPaths.DomainTransfer, sent.Value.Root.Text(ResellerClubFields.EntityId)))
            : ResellerClubResult<string>.Unfinished(sent);
    }

    /// <inheritdoc/>
    public Task<ResellerClubResult> RenewAsync(
        string orderId,
        int years,
        DateTimeOffset expiresAt,
        CancellationToken ct)
    {
        return CommandAsync(
            Call(
                ResellerClubPaths.DomainRenew,
                [RegistrarRefusalReason.InsufficientFunds],
                Pair(ResellerClubFields.OrderId, orderId),
                Pair(ResellerClubFields.Years, years.ToString(CultureInfo.InvariantCulture)),
                Pair(
                    ResellerClubFields.ExpiryDate,
                    expiresAt.ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture)),
                Pair(ResellerClubFields.InvoiceOption, ResellerClubFields.NoInvoice)),
            ct);
    }

    /// <inheritdoc/>
    public Task<ResellerClubResult> SetNameserversAsync(
        string orderId,
        IReadOnlyList<string> nameservers,
        CancellationToken ct)
    {
        var fields = new List<KeyValuePair<string, string>> { Pair(ResellerClubFields.OrderId, orderId) };
        fields.AddRange(nameservers.Select(nameserver => Pair(ResellerClubFields.Nameserver, nameserver)));
        return CommandAsync(
            new ResellerClubCall(
                ResellerClubPaths.DomainModifyNameservers,
                fields,
                [RegistrarRefusalReason.NameserverInvalid]),
            ct);
    }

    /// <inheritdoc/>
    public Task<ResellerClubResult> SetRegistrarLockAsync(string orderId, bool enabled, CancellationToken ct)
    {
        var path = enabled ? ResellerClubPaths.DomainEnableLock : ResellerClubPaths.DomainDisableLock;
        return CommandAsync(Call(path, NoRefusals, Pair(ResellerClubFields.OrderId, orderId)), ct);
    }

    /// <inheritdoc/>
    public Task<ResellerClubResult> SetWhoisPrivacyAsync(string orderId, bool enabled, CancellationToken ct)
    {
        return CommandAsync(
            Call(
                ResellerClubPaths.DomainModifyPrivacy,
                NoRefusals,
                Pair(ResellerClubFields.OrderId, orderId),
                Pair(ResellerClubFields.ProtectPrivacy, Word(enabled)),
                Pair(ResellerClubFields.Reason, ResellerClubFields.PrivacyReason)),
            ct);
    }

    /// <inheritdoc/>
    public Task<ResellerClubResult> SetAutoRenewAsync(string orderId, bool enabled, CancellationToken ct)
    {
        return CommandAsync(
            Call(
                ResellerClubPaths.DomainModifyAutoRenew,
                NoRefusals,
                Pair(ResellerClubFields.OrderId, orderId),
                Pair(ResellerClubFields.AutoRenew, Word(enabled))),
            ct);
    }

    /// <inheritdoc/>
    public Task<ResellerClubResult> ReplaceContactAsync(string orderId, string contactId, CancellationToken ct)
    {
        return CommandAsync(
            Call(
                ResellerClubPaths.DomainModifyContact,
                [RegistrarRefusalReason.ContactInvalid],
                Pair(ResellerClubFields.OrderId, orderId),
                Pair(ResellerClubFields.RegistrantContactId, contactId),
                Pair(ResellerClubFields.AdminContactId, contactId),
                Pair(ResellerClubFields.TechContactId, contactId),
                Pair(ResellerClubFields.BillingContactId, contactId)),
            ct);
    }

    /// <inheritdoc/>
    public async Task<ResellerClubResult<IReadOnlyList<RegistrarDnsRecord>>> ListDnsRecordsAsync(
        string domainName,
        RegistrarDnsRecordType type,
        CancellationToken ct)
    {
        var filters = new List<KeyValuePair<string, string>>
        {
            Pair(ResellerClubFields.DomainName, domainName),
            Pair(ResellerClubFields.Type, ResellerClubDnsMapper.TypeName(type)),
        };
        var rows = await SearchRowsAsync(ResellerClubPaths.DnsSearchRecords, NoRefusals, filters, ct);
        if (rows.Outcome != ResellerClubOutcome.Ok)
        {
            return ResellerClubResult<IReadOnlyList<RegistrarDnsRecord>>.Unfinished(rows);
        }

        return ResellerClubResult<IReadOnlyList<RegistrarDnsRecord>>.Ok(
            rows.Value.Select(row => ResellerClubDnsMapper.FromRow(type, row)).ToList());
    }

    /// <inheritdoc/>
    public Task<ResellerClubResult> AddDnsRecordAsync(
        string domainName,
        RegistrarDnsRecord record,
        CancellationToken ct)
    {
        var fields = ResellerClubDnsMapper.ToFields(domainName, record);
        if (record.Ttl > 0)
        {
            fields.Add(Pair(ResellerClubFields.TimeToLive, record.Ttl.ToString(CultureInfo.InvariantCulture)));
        }

        if (record.Type == RegistrarDnsRecordType.Mx && record.Priority is { } priority)
        {
            fields.Add(Pair(ResellerClubFields.Priority, priority.ToString(CultureInfo.InvariantCulture)));
        }

        var path = string.Format(
            CultureInfo.InvariantCulture,
            ResellerClubPaths.DnsAddRecordFormat,
            ResellerClubDnsMapper.PathWord(record.Type));
        return CommandAsync(new ResellerClubCall(path, fields, [RegistrarRefusalReason.DnsRecordInvalid]), ct);
    }

    /// <inheritdoc/>
    public Task<ResellerClubResult> DeleteDnsRecordAsync(
        string domainName,
        RegistrarDnsRecord record,
        CancellationToken ct)
    {
        var path = string.Format(
            CultureInfo.InvariantCulture,
            ResellerClubPaths.DnsDeleteRecordFormat,
            ResellerClubDnsMapper.PathWord(record.Type));
        return CommandAsync(
            new ResellerClubCall(
                path,
                ResellerClubDnsMapper.ToFields(domainName, record),
                [RegistrarRefusalReason.DnsRecordInvalid]),
            ct);
    }

    /// <summary>Builds one field.</summary>
    /// <param name="name">The field name.</param>
    /// <param name="value">The field value in clear text.</param>
    /// <returns>The pair.</returns>
    private static KeyValuePair<string, string> Pair(string name, string value)
    {
        return new KeyValuePair<string, string>(name, value);
    }

    /// <summary>Builds a call.</summary>
    /// <param name="path">The path of the call.</param>
    /// <param name="refusable">The reasons the call can answer when refused.</param>
    /// <param name="fields">The fields of the call.</param>
    /// <returns>The call.</returns>
    private static ResellerClubCall Call(
        string path,
        IReadOnlyList<RegistrarRefusalReason> refusable,
        params KeyValuePair<string, string>[] fields)
    {
        return new ResellerClubCall(path, fields, refusable);
    }

    /// <summary>Builds the two paging fields of a search.</summary>
    /// <param name="size">How many rows a page holds.</param>
    /// <param name="page">Which page is wanted, from 1.</param>
    /// <returns>The paging fields.</returns>
    private static KeyValuePair<string, string>[] Page(int size, int page)
    {
        return
        [
            Pair(ResellerClubFields.NoOfRecords, size.ToString(CultureInfo.InvariantCulture)),
            Pair(ResellerClubFields.PageNo, page.ToString(CultureInfo.InvariantCulture)),
        ];
    }

    /// <summary>Writes a flag the way a request carries it.</summary>
    /// <param name="value">The flag.</param>
    /// <returns>The word for true or false.</returns>
    private static string Word(bool value)
    {
        return value ? ResellerClubFields.True : ResellerClubFields.False;
    }

    /// <summary>
    /// Builds the fields a purchase (a registration or a transfer) shares: the customer, the contacts, the payment and
    /// the options.
    /// </summary>
    /// <param name="customerId">The registrar's id of the customer.</param>
    /// <param name="contactId">The registrar's id of the contact used for every role.</param>
    /// <param name="whoisPrivacy">Whether WHOIS privacy is included.</param>
    /// <param name="autoRenew">Whether the registrar renews the domain by itself.</param>
    /// <returns>The fields. The purchase is paid from the reseller's balance, so no invoice is left open.</returns>
    private static KeyValuePair<string, string>[] PurchaseFields(
        string customerId,
        string contactId,
        bool whoisPrivacy,
        bool autoRenew)
    {
        return
        [
            Pair(ResellerClubFields.CustomerId, customerId),
            Pair(ResellerClubFields.RegistrantContactId, contactId),
            Pair(ResellerClubFields.AdminContactId, contactId),
            Pair(ResellerClubFields.TechContactId, contactId),
            Pair(ResellerClubFields.BillingContactId, contactId),
            Pair(ResellerClubFields.InvoiceOption, ResellerClubFields.NoInvoice),
            Pair(ResellerClubFields.PurchasePrivacy, Word(whoisPrivacy)),
            Pair(ResellerClubFields.AutoRenew, Word(autoRenew)),
        ];
    }

    /// <summary>Checks that an answer holds a registrar id: digits only, not empty.</summary>
    /// <param name="path">The path of the call, for the failure message.</param>
    /// <param name="text">The text the answer holds in the place of the id; may be <see langword="null"/>.</param>
    /// <returns>The id.</returns>
    /// <exception cref="ResellerClubApiException">The text is not an id.</exception>
    private static string RequireId(string path, string? text)
    {
        var id = text?.Trim();
        return !string.IsNullOrEmpty(id) && id.All(char.IsAsciiDigit)
            ? id
            : throw Unusable(path, "the answer holds no id");
    }

    /// <summary>Builds the failure for an answer that cannot be used.</summary>
    /// <param name="path">The path of the call.</param>
    /// <param name="problem">What was wrong, in words that carry no registrar text.</param>
    /// <returns>The exception to throw.</returns>
    private static ResellerClubApiException Unusable(string path, string problem)
    {
        return new ResellerClubApiException(path, AnswerStatus, problem);
    }

    /// <summary>Sends a call that returns nothing and turns the answer into accepted or a refusal.</summary>
    /// <param name="call">The call.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>Accepted, or the reason the registrar refused.</returns>
    private async Task<ResellerClubResult> CommandAsync(ResellerClubCall call, CancellationToken ct)
    {
        var sent = await _sender.SendAsync(call, ct);
        return sent.Refusal is { } reason ? ResellerClubResult.Refuse(reason) : ResellerClubResult.Accept();
    }

    /// <summary>Reads every row of a search, page after page.</summary>
    /// <param name="path">The path of the search call.</param>
    /// <param name="refusable">The reasons the call can answer when refused.</param>
    /// <param name="filters">The fields that narrow the search.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The rows, in the order the registrar gave them; empty when nothing matches.</returns>
    /// <exception cref="ResellerClubApiException">
    /// The answer holds no row count, a page holds no rows though more were counted, or the search is longer than
    /// <see cref="MaxPages"/> pages.
    /// </exception>
    private async Task<ResellerClubResult<IReadOnlyList<ResellerClubJsonObject>>> SearchRowsAsync(
        string path,
        IReadOnlyList<RegistrarRefusalReason> refusable,
        IReadOnlyList<KeyValuePair<string, string>> filters,
        CancellationToken ct)
    {
        var rows = new List<ResellerClubJsonObject>();
        for (var page = FirstPage; page < FirstPage + MaxPages; page++)
        {
            var fields = new List<KeyValuePair<string, string>>(filters);
            fields.AddRange(Page(PageSize, page));
            var sent = await _sender.SendAsync(new ResellerClubCall(path, fields, refusable), ct);
            if (sent.Outcome != ResellerClubOutcome.Ok)
            {
                return ResellerClubResult<IReadOnlyList<ResellerClubJsonObject>>.Unfinished(sent);
            }

            if (sent.Value.Root.Number(ResellerClubFields.RowsInTotal) is not { } total)
            {
                throw Unusable(path, "the answer holds no row count");
            }

            var onPage = sent.Value.Root.Objects();
            rows.AddRange(onPage);
            if (rows.Count >= total)
            {
                return ResellerClubResult<IReadOnlyList<ResellerClubJsonObject>>.Ok(rows);
            }

            if (onPage.Count == 0)
            {
                throw Unusable(path, "a page holds no rows though more were counted");
            }
        }

        throw Unusable(path, "the search is longer than the plugin reads");
    }
}
