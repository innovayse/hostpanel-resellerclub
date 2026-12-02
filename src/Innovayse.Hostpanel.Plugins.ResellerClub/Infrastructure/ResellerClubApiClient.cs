using System.Globalization;
using Hostpanel.Sdk.Plugins.Enums;
using Hostpanel.Sdk.Plugins.Registrar;
using Innovayse.Hostpanel.Plugins.ResellerClub.Application.Interfaces;
using Innovayse.Hostpanel.Plugins.ResellerClub.Domain;
using Innovayse.Hostpanel.Plugins.ResellerClub.Domain.Enums;
using Innovayse.Hostpanel.Plugins.ResellerClub.Infrastructure.Configuration;
using Innovayse.Hostpanel.Plugins.ResellerClub.Infrastructure.Json;
using Microsoft.Extensions.Logging;

namespace Innovayse.Hostpanel.Plugins.ResellerClub.Infrastructure;

/// <summary>
/// The ResellerClub HTTP API as the <see cref="IResellerClubApi"/> port: it builds each call, sends it through
/// <see cref="ResellerClubSender"/> and reads the answer into the plugin's own types. Nothing the registrar said leaves
/// this class except as a refusal reason.
/// </summary>
internal sealed class ResellerClubApiClient : IResellerClubApi
{
    /// <summary>How many rows one page of a search holds.</summary>
    private const int PageSize = 50;

    /// <summary>
    /// How many pages of a search the plugin reads before it gives up, so a search that never ends cannot run for ever.
    /// </summary>
    private const int MaxPages = 20;

    /// <summary>
    /// How many rows the call that only counts asks for: 10, the fewest the API accepts (it takes 10 to 500, as the
    /// knowledge base documents for the order search). Only the total of the answer is read.
    /// </summary>
    private const int CountProbeSize = 10;

    /// <summary>The first page of a search.</summary>
    private const int FirstPage = 1;

    /// <summary>Sends the calls and decides what the answers mean.</summary>
    private readonly ResellerClubSender _sender;

    /// <summary>Initializes the client.</summary>
    /// <param name="http">The client created by the host's transport for this operation.</param>
    /// <param name="endpoint">Where the API answers and the credentials to sign with.</param>
    /// <param name="logger">Structured logger.</param>
    /// <param name="time">The clock the deadline of every call runs on.</param>
    public ResellerClubApiClient(HttpClient http, ResellerClubEndpoint endpoint, ILogger logger, TimeProvider time)
    {
        _sender = new ResellerClubSender(http, endpoint, logger, time);
    }

    /// <inheritdoc/>
    public async Task<ResellerClubResult<int>> CountDomainsAsync(CancellationToken ct)
    {
        var sent = await _sender.SendAsync(
            ResellerClubCall.Read(ResellerClubPaths.DomainSearch, Page(CountProbeSize, FirstPage)),
            ct);
        if (sent.Outcome != ResellerClubOutcome.Ok)
        {
            return ResellerClubResult<int>.Unfinished(sent);
        }

        if (sent.Value.Root.Number(ResellerClubFields.RowsInTotal) is not { } count || count > int.MaxValue)
        {
            throw ResellerClubApiException.Unusable(ResellerClubPaths.DomainSearch, ResellerClubApiFault.MissingCount);
        }

        return ResellerClubResult<int>.Ok((int)count);
    }

    /// <inheritdoc/>
    public async Task<ResellerClubResult<bool>> CheckAvailabilityAsync(
        ResellerClubDomainName name,
        CancellationToken ct)
    {
        var call = ResellerClubCall.Read(
            ResellerClubPaths.DomainAvailable,
            ResellerClubCall.Field(ResellerClubFields.DomainName, name.Label),
            ResellerClubCall.Field(ResellerClubFields.Tlds, name.Tld));
        var sent = await _sender.SendAsync(call, ct);
        if (sent.Outcome != ResellerClubOutcome.Ok)
        {
            return ResellerClubResult<bool>.Unfinished(sent);
        }

        var availability = sent.Value.Root.Child(name.FullName)?.Text(ResellerClubFields.Status);
        if (Is(availability, ResellerClubFields.Available))
        {
            return ResellerClubResult<bool>.Ok(true);
        }

        var takenThroughUs = Is(availability, ResellerClubFields.TakenThroughUs);
        var takenThroughOthers = Is(availability, ResellerClubFields.TakenThroughOthers);
        if (takenThroughUs || takenThroughOthers)
        {
            return ResellerClubResult<bool>.Ok(false);
        }

        throw ResellerClubApiException.Unusable(
            ResellerClubPaths.DomainAvailable,
            ResellerClubApiFault.UnknownAvailability);
    }

    /// <inheritdoc/>
    public async Task<ResellerClubResult<string>> FindOrderIdAsync(string domainName, CancellationToken ct)
    {
        var filters = new[] { ResellerClubCall.Field(ResellerClubFields.DomainName, domainName) };
        var rows = await SearchRowsAsync(ResellerClubPaths.DomainSearch, filters, ct);
        if (rows.Outcome != ResellerClubOutcome.Ok)
        {
            return ResellerClubResult<string>.Unfinished(rows);
        }

        // The search matches part of a name, so the row of this very domain is picked out.
        foreach (var row in rows.Value)
        {
            var rowName = row.Text(ResellerClubFields.RowDomainName)?.Trim();
            if (string.Equals(rowName, domainName, StringComparison.OrdinalIgnoreCase))
            {
                var orderId = RequireId(ResellerClubPaths.DomainSearch, row.Text(ResellerClubFields.RowOrderId));
                return ResellerClubResult<string>.Ok(orderId);
            }
        }

        return ResellerClubResult<string>.NotFound();
    }

    /// <inheritdoc/>
    public async Task<ResellerClubResult<ResellerClubDomain>> GetDomainAsync(string orderId, CancellationToken ct)
    {
        var call = ResellerClubCall.Read(
            ResellerClubPaths.DomainDetails,
            ResellerClubCall.Field(ResellerClubFields.OrderId, orderId),
            ResellerClubCall.Field(ResellerClubFields.Options, ResellerClubFields.OptionsAll));
        var sent = await _sender.SendAsync(call, ct);
        return sent.Outcome == ResellerClubOutcome.Ok
            ? ResellerClubResult<ResellerClubDomain>.Ok(ResellerClubDomainReader.Read(sent.Value.Root, orderId))
            : ResellerClubResult<ResellerClubDomain>.Unfinished(sent);
    }

    /// <inheritdoc/>
    public async Task<ResellerClubResult<string>> EnsureCustomerAsync(RegistrarContact contact, CancellationToken ct)
    {
        var email = contact.Email.Trim();
        var filters = new[] { ResellerClubCall.Field(ResellerClubFields.Username, email) };
        var rows = await SearchRowsAsync(ResellerClubPaths.CustomerSearch, filters, ct);
        if (rows.Outcome != ResellerClubOutcome.Ok)
        {
            return ResellerClubResult<string>.Unfinished(rows);
        }

        foreach (var row in rows.Value)
        {
            var rowName = row.Text(ResellerClubFields.RowCustomerUsername)?.Trim();
            if (string.Equals(rowName, email, StringComparison.OrdinalIgnoreCase))
            {
                var customerId = RequireId(
                    ResellerClubPaths.CustomerSearch,
                    row.Text(ResellerClubFields.RowCustomerId));
                return ResellerClubResult<string>.Ok(customerId);
            }
        }

        // The customer never signs in: the host acts for it, so the password is random and is not kept.
        var fields = ResellerClubContactMapper.ToFields(contact);
        fields.RemoveAll(field => field.Key == ResellerClubFields.Email);
        fields.Add(ResellerClubCall.Field(ResellerClubFields.Username, email));
        fields.Add(ResellerClubCall.Field(ResellerClubFields.Password, ResellerClubPasswords.Generate()));
        fields.Add(ResellerClubCall.Field(ResellerClubFields.LanguagePreference, ResellerClubFields.EnglishLanguage));
        var sent = await _sender.SendAsync(new ResellerClubCall(ResellerClubPaths.CustomerSignup, fields), ct);
        return sent.Outcome == ResellerClubOutcome.Ok
            ? ResellerClubResult<string>.Ok(RequireId(ResellerClubPaths.CustomerSignup, sent.Value.Root.Scalar()))
            : ResellerClubResult<string>.Unfinished(sent);
    }

    /// <inheritdoc/>
    public async Task<ResellerClubResult<string>> EnsureContactAsync(
        string customerId,
        RegistrarContact contact,
        CancellationToken ct)
    {
        var filters = new[]
        {
            ResellerClubCall.Field(ResellerClubFields.CustomerId, customerId),
            ResellerClubCall.Field(ResellerClubFields.Email, contact.Email.Trim()),
            ResellerClubCall.Field(ResellerClubFields.Type, ResellerClubFields.ContactType),
            ResellerClubCall.Field(ResellerClubFields.ContactStatus, ResellerClubFields.StatusActive),
        };
        var rows = await SearchRowsAsync(ResellerClubPaths.ContactSearch, filters, ct);
        if (rows.Outcome != ResellerClubOutcome.Ok)
        {
            return ResellerClubResult<string>.Unfinished(rows);
        }

        foreach (var row in rows.Value)
        {
            var stored = ResellerClubContactMapper.FromWire(row, ResellerClubFields.ContactRowPrefix);
            if (stored is not null && ResellerClubContacts.AreSame(stored, contact))
            {
                var contactId = RequireId(ResellerClubPaths.ContactSearch, row.Text(ResellerClubFields.RowContactId));
                return ResellerClubResult<string>.Ok(contactId);
            }
        }

        return await AddContactAsync(customerId, contact, ct);
    }

    /// <inheritdoc/>
    public async Task<ResellerClubResult<IReadOnlyList<string>>> GetDefaultNameserversAsync(
        string customerId,
        CancellationToken ct)
    {
        var call = ResellerClubCall.Read(
            ResellerClubPaths.CustomerDefaultNameservers,
            ResellerClubCall.Field(ResellerClubFields.CustomerId, customerId));
        var sent = await _sender.SendAsync(call, ct);
        if (sent.Outcome != ResellerClubOutcome.Ok)
        {
            return ResellerClubResult<IReadOnlyList<string>>.Unfinished(sent);
        }

        var nameservers = ResellerClubDomainReader.ReadNameservers(sent.Value.Root);
        if (nameservers.Count == 0)
        {
            throw ResellerClubApiException.Unusable(
                ResellerClubPaths.CustomerDefaultNameservers,
                ResellerClubApiFault.MissingNameservers);
        }

        return ResellerClubResult<IReadOnlyList<string>>.Ok(nameservers);
    }

    /// <inheritdoc/>
    public async Task<ResellerClubResult<string>> RegisterAsync(
        ResellerClubRegistration registration,
        CancellationToken ct)
    {
        var fields = new List<KeyValuePair<string, string>>
        {
            ResellerClubCall.Field(ResellerClubFields.DomainName, registration.DomainName),
            ResellerClubCall.Field(ResellerClubFields.Years, Number(registration.Years)),
        };
        fields.AddRange(registration.Nameservers.Select(NameserverField));
        fields.AddRange(
            PurchaseFields(
                registration.CustomerId,
                registration.Contacts,
                registration.WhoisPrivacy,
                registration.AutoRenew));
        var sent = await _sender.SendAsync(new ResellerClubCall(ResellerClubPaths.DomainRegister, fields), ct);
        return sent.Outcome == ResellerClubOutcome.Ok
            ? ResellerClubResult<string>.Ok(OrderIdOf(ResellerClubPaths.DomainRegister, sent.Value))
            : ResellerClubResult<string>.Unfinished(sent);
    }

    /// <inheritdoc/>
    public async Task<ResellerClubResult<string>> TransferAsync(
        ResellerClubTransferOrder transfer,
        CancellationToken ct)
    {
        var fields = new List<KeyValuePair<string, string>>
        {
            ResellerClubCall.Field(ResellerClubFields.DomainName, transfer.DomainName),
            ResellerClubCall.Field(ResellerClubFields.AuthCode, transfer.EppCode),
        };
        fields.AddRange(PurchaseFields(transfer.CustomerId, transfer.Contacts, transfer.WhoisPrivacy, false));
        var sent = await _sender.SendAsync(new ResellerClubCall(ResellerClubPaths.DomainTransfer, fields), ct);
        return sent.Outcome == ResellerClubOutcome.Ok
            ? ResellerClubResult<string>.Ok(OrderIdOf(ResellerClubPaths.DomainTransfer, sent.Value))
            : ResellerClubResult<string>.Unfinished(sent);
    }

    /// <inheritdoc/>
    public Task<ResellerClubResult> CancelTransferAsync(string orderId, CancellationToken ct)
    {
        return CommandAsync(
            ResellerClubCall.To(
                ResellerClubPaths.DomainCancelTransfer,
                ResellerClubCall.Field(ResellerClubFields.OrderId, orderId)),
            ct);
    }

    /// <inheritdoc/>
    public Task<ResellerClubResult> RenewAsync(
        string orderId,
        int years,
        DateTimeOffset expiresAt,
        bool autoRenew,
        CancellationToken ct)
    {
        return CommandAsync(
            ResellerClubCall.To(
                ResellerClubPaths.DomainRenew,
                ResellerClubCall.Field(ResellerClubFields.OrderId, orderId),
                ResellerClubCall.Field(ResellerClubFields.Years, Number(years)),
                ResellerClubCall.Field(ResellerClubFields.ExpiryDate, Number(expiresAt.ToUnixTimeSeconds())),
                ResellerClubCall.Field(ResellerClubFields.AutoRenew, Word(autoRenew)),
                ResellerClubCall.Field(ResellerClubFields.InvoiceOption, ResellerClubFields.NoInvoice)),
            ct);
    }

    /// <inheritdoc/>
    public Task<ResellerClubResult> SetNameserversAsync(
        string orderId,
        IReadOnlyList<string> nameservers,
        CancellationToken ct)
    {
        var fields = new List<KeyValuePair<string, string>>
        {
            ResellerClubCall.Field(ResellerClubFields.OrderId, orderId),
        };
        fields.AddRange(nameservers.Select(NameserverField));
        return CommandAsync(new ResellerClubCall(ResellerClubPaths.DomainModifyNameservers, fields), ct);
    }

    /// <inheritdoc/>
    public Task<ResellerClubResult> SetRegistrarLockAsync(string orderId, bool enabled, CancellationToken ct)
    {
        var path = enabled ? ResellerClubPaths.DomainEnableLock : ResellerClubPaths.DomainDisableLock;
        return CommandAsync(
            ResellerClubCall.To(path, ResellerClubCall.Field(ResellerClubFields.OrderId, orderId)),
            ct);
    }

    /// <inheritdoc/>
    public Task<ResellerClubResult> SetWhoisPrivacyAsync(string orderId, bool enabled, CancellationToken ct)
    {
        return CommandAsync(
            ResellerClubCall.To(
                ResellerClubPaths.DomainModifyPrivacy,
                ResellerClubCall.Field(ResellerClubFields.OrderId, orderId),
                ResellerClubCall.Field(ResellerClubFields.ProtectPrivacy, Word(enabled)),
                ResellerClubCall.Field(ResellerClubFields.Reason, ResellerClubFields.PrivacyReason)),
            ct);
    }

    /// <inheritdoc/>
    public Task<ResellerClubResult> SetAutoRenewAsync(string orderId, bool enabled, CancellationToken ct)
    {
        return CommandAsync(
            ResellerClubCall.To(
                ResellerClubPaths.DomainModifyAutoRenew,
                ResellerClubCall.Field(ResellerClubFields.OrderId, orderId),
                ResellerClubCall.Field(ResellerClubFields.AutoRenew, Word(enabled))),
            ct);
    }

    /// <inheritdoc/>
    public Task<ResellerClubResult> ReplaceContactsAsync(
        string orderId,
        ResellerClubContactIds contacts,
        CancellationToken ct)
    {
        var fields = new List<KeyValuePair<string, string>>
        {
            ResellerClubCall.Field(ResellerClubFields.OrderId, orderId),
        };
        fields.AddRange(RoleContactFields(contacts));
        return CommandAsync(new ResellerClubCall(ResellerClubPaths.DomainModifyContact, fields), ct);
    }

    /// <inheritdoc/>
    public async Task<ResellerClubResult<IReadOnlyList<RegistrarDnsRecord>>> ListDnsRecordsAsync(
        string domainName,
        RegistrarDnsRecordType type,
        CancellationToken ct)
    {
        var filters = new[]
        {
            ResellerClubCall.Field(ResellerClubFields.DomainName, domainName),
            ResellerClubCall.Field(ResellerClubFields.Type, ResellerClubDnsMapper.TypeName(type)),
        };
        var rows = await SearchRowsAsync(ResellerClubPaths.DnsSearchRecords, filters, ct);
        if (rows.Outcome != ResellerClubOutcome.Ok)
        {
            return ResellerClubResult<IReadOnlyList<RegistrarDnsRecord>>.Unfinished(rows);
        }

        var records = rows.Value.Select(row => ResellerClubDnsMapper.FromRow(type, row)).ToList();
        return ResellerClubResult<IReadOnlyList<RegistrarDnsRecord>>.Ok(records);
    }

    /// <inheritdoc/>
    public Task<ResellerClubResult> AddDnsRecordAsync(
        string domainName,
        RegistrarDnsRecord record,
        CancellationToken ct)
    {
        var fields = ResellerClubDnsMapper.ToFields(domainName, record);
        ResellerClubDnsMapper.AppendTiming(fields, record);
        var path = DnsPath(ResellerClubPaths.DnsAddRecordFormat, record.Type);
        return CommandAsync(new ResellerClubCall(path, fields), ct);
    }

    /// <inheritdoc/>
    public Task<ResellerClubResult> UpdateDnsRecordAsync(
        string domainName,
        RegistrarDnsRecord held,
        RegistrarDnsRecord wanted,
        CancellationToken ct)
    {
        var fields = ResellerClubDnsMapper.ToUpdateFields(domainName, held, wanted);
        var path = DnsPath(ResellerClubPaths.DnsUpdateRecordFormat, held.Type);
        return CommandAsync(new ResellerClubCall(path, fields), ct);
    }

    /// <inheritdoc/>
    public Task<ResellerClubResult> DeleteDnsRecordAsync(
        string domainName,
        RegistrarDnsRecord record,
        CancellationToken ct)
    {
        var fields = ResellerClubDnsMapper.ToFields(domainName, record);
        var path = DnsPath(ResellerClubPaths.DnsDeleteRecordFormat, record.Type);
        return CommandAsync(new ResellerClubCall(path, fields), ct);
    }

    /// <inheritdoc/>
    public async Task<ResellerClubResult<IReadOnlyList<RegistrarTldPricing>>> GetTldPricingAsync(CancellationToken ct)
    {
        var reseller = await _sender.SendAsync(ResellerClubCall.Read(ResellerClubPaths.ResellerDetails), ct);
        if (reseller.Outcome != ResellerClubOutcome.Ok)
        {
            return ResellerClubResult<IReadOnlyList<RegistrarTldPricing>>.Unfinished(reseller);
        }

        var products = await _sender.SendAsync(ResellerClubCall.Read(ResellerClubPaths.ProductDetails), ct);
        if (products.Outcome != ResellerClubOutcome.Ok)
        {
            return ResellerClubResult<IReadOnlyList<RegistrarTldPricing>>.Unfinished(products);
        }

        var costs = await _sender.SendAsync(ResellerClubCall.Read(ResellerClubPaths.ResellerCostPrice), ct);
        if (costs.Outcome != ResellerClubOutcome.Ok)
        {
            return ResellerClubResult<IReadOnlyList<RegistrarTldPricing>>.Unfinished(costs);
        }

        var currency = ResellerClubPricingReader.ReadCurrency(reseller.Value.Root);
        var pricing = ResellerClubPricingReader.Read(currency, products.Value.Root, costs.Value.Root);
        return ResellerClubResult<IReadOnlyList<RegistrarTldPricing>>.Ok(pricing);
    }

    /// <summary>Builds the two paging fields of a search.</summary>
    /// <param name="size">How many rows a page holds.</param>
    /// <param name="page">Which page is wanted, from 1.</param>
    /// <returns>The paging fields.</returns>
    private static KeyValuePair<string, string>[] Page(int size, int page)
    {
        return [
            ResellerClubCall.Field(ResellerClubFields.NoOfRecords, Number(size)),
            ResellerClubCall.Field(ResellerClubFields.PageNo, Number(page)),
        ];
    }

    /// <summary>Writes a flag the way a request carries it.</summary>
    /// <param name="value">The flag.</param>
    /// <returns>The word for true or false.</returns>
    private static string Word(bool value)
    {
        return value ? ResellerClubFields.True : ResellerClubFields.False;
    }

    /// <summary>Writes a whole number the way a request carries it.</summary>
    /// <param name="value">The number.</param>
    /// <returns>The digits, without a group separator.</returns>
    private static string Number(long value)
    {
        return value.ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>Tells whether the status an answer gives is a given word, ignoring case.</summary>
    /// <param name="status">The status; may be <see langword="null"/>.</param>
    /// <param name="word">The word.</param>
    /// <returns><see langword="true"/> when they are the same word.</returns>
    private static bool Is(string? status, string word)
    {
        return string.Equals(status, word, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Writes a nameserver as a request field.</summary>
    /// <param name="nameserver">The nameserver.</param>
    /// <returns>The field; a call repeats it once per nameserver.</returns>
    private static KeyValuePair<string, string> NameserverField(string nameserver)
    {
        return ResellerClubCall.Field(ResellerClubFields.Nameserver, nameserver);
    }

    /// <summary>
    /// Builds the fields a purchase (a registration or a transfer) shares: the customer, the contacts, the payment and
    /// the options.
    /// </summary>
    /// <param name="customerId">The registrar's id of the customer.</param>
    /// <param name="contacts">The registrar's ids of the contacts, one per role.</param>
    /// <param name="whoisPrivacy">Whether WHOIS privacy is included.</param>
    /// <param name="autoRenew">Whether the registrar renews the domain by itself.</param>
    /// <returns>The fields. The purchase is paid from the reseller's balance, so no invoice is left open.</returns>
    private static KeyValuePair<string, string>[] PurchaseFields(
        string customerId,
        ResellerClubContactIds contacts,
        bool whoisPrivacy,
        bool autoRenew)
    {
        return [
            ResellerClubCall.Field(ResellerClubFields.CustomerId, customerId),
            .. RoleContactFields(contacts),
            ResellerClubCall.Field(ResellerClubFields.InvoiceOption, ResellerClubFields.NoInvoice),
            ResellerClubCall.Field(ResellerClubFields.PurchasePrivacy, Word(whoisPrivacy)),
            ResellerClubCall.Field(ResellerClubFields.AutoRenew, Word(autoRenew)),
        ];
    }

    /// <summary>Writes the four contact roles of a domain as request fields.</summary>
    /// <param name="contacts">The registrar's ids of the contacts, one per role.</param>
    /// <returns>The registrant, administrative, technical and billing contact fields.</returns>
    private static KeyValuePair<string, string>[] RoleContactFields(ResellerClubContactIds contacts)
    {
        return [
            ResellerClubCall.Field(ResellerClubFields.RegistrantContactId, contacts.Registrant),
            ResellerClubCall.Field(ResellerClubFields.AdminContactId, contacts.Administrative),
            ResellerClubCall.Field(ResellerClubFields.TechContactId, contacts.Technical),
            ResellerClubCall.Field(ResellerClubFields.BillingContactId, contacts.Billing),
        ];
    }

    /// <summary>Writes the path of a DNS record call.</summary>
    /// <param name="format">The path with the type's path word left open.</param>
    /// <param name="type">A type the plugin supports.</param>
    /// <returns>The path.</returns>
    private static string DnsPath(string format, RegistrarDnsRecordType type)
    {
        return string.Format(CultureInfo.InvariantCulture, format, ResellerClubDnsMapper.PathWord(type));
    }

    /// <summary>Reads the order id a registration or a transfer answers.</summary>
    /// <param name="path">The path of the call, for the failure.</param>
    /// <param name="reply">The answer.</param>
    /// <returns>The order id.</returns>
    /// <exception cref="ResellerClubApiException">The answer holds no order id.</exception>
    private static string OrderIdOf(string path, ResellerClubReply reply)
    {
        return RequireId(path, reply.Root.Text(ResellerClubFields.EntityId));
    }

    /// <summary>Checks that an answer holds a registrar id: digits only, not empty.</summary>
    /// <param name="path">The path of the call, for the failure message.</param>
    /// <param name="text">The text the answer holds in the place of the id; may be <see langword="null"/>.</param>
    /// <returns>The id.</returns>
    /// <exception cref="ResellerClubApiException">The text is not an id.</exception>
    private static string RequireId(string path, string? text)
    {
        var id = text?.Trim();
        if (string.IsNullOrEmpty(id) || !id.All(char.IsAsciiDigit))
        {
            throw ResellerClubApiException.Unusable(path, ResellerClubApiFault.MissingId);
        }

        return id;
    }

    /// <summary>Stores a contact for a customer.</summary>
    /// <param name="customerId">The registrar's id of the customer.</param>
    /// <param name="contact">The contact to store.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The registrar's id of the new contact.</returns>
    private async Task<ResellerClubResult<string>> AddContactAsync(
        string customerId,
        RegistrarContact contact,
        CancellationToken ct)
    {
        var fields = ResellerClubContactMapper.ToFields(contact);
        fields.Add(ResellerClubCall.Field(ResellerClubFields.CustomerId, customerId));
        fields.Add(ResellerClubCall.Field(ResellerClubFields.Type, ResellerClubFields.ContactType));
        var sent = await _sender.SendAsync(new ResellerClubCall(ResellerClubPaths.ContactAdd, fields), ct);
        return sent.Outcome == ResellerClubOutcome.Ok
            ? ResellerClubResult<string>.Ok(RequireId(ResellerClubPaths.ContactAdd, sent.Value.Root.Scalar()))
            : ResellerClubResult<string>.Unfinished(sent);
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
    /// <param name="filters">The fields that narrow the search.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The rows, in the order the registrar gave them; empty when nothing matches.</returns>
    /// <exception cref="ResellerClubApiException">
    /// The answer holds no row count, a page holds no rows though more were counted, or the search is longer than
    /// <see cref="MaxPages"/> pages.
    /// </exception>
    private async Task<ResellerClubResult<IReadOnlyList<ResellerClubJsonObject>>> SearchRowsAsync(
        string path,
        IReadOnlyList<KeyValuePair<string, string>> filters,
        CancellationToken ct)
    {
        var rows = new List<ResellerClubJsonObject>();
        for (var page = FirstPage; page < FirstPage + MaxPages; page++)
        {
            var fields = new List<KeyValuePair<string, string>>(filters);
            fields.AddRange(Page(PageSize, page));
            var sent = await _sender.SendAsync(new ResellerClubCall(path, fields, true), ct);
            if (sent.Outcome != ResellerClubOutcome.Ok)
            {
                return ResellerClubResult<IReadOnlyList<ResellerClubJsonObject>>.Unfinished(sent);
            }

            if (sent.Value.Root.Number(ResellerClubFields.RowsInTotal) is not { } total)
            {
                throw ResellerClubApiException.Unusable(path, ResellerClubApiFault.MissingCount);
            }

            var onPage = sent.Value.Root.Objects();
            rows.AddRange(onPage);
            if (rows.Count >= total)
            {
                return ResellerClubResult<IReadOnlyList<ResellerClubJsonObject>>.Ok(rows);
            }

            if (onPage.Count == 0)
            {
                throw ResellerClubApiException.Unusable(path, ResellerClubApiFault.EmptyPage);
            }
        }

        throw ResellerClubApiException.Unusable(path, ResellerClubApiFault.SearchTooLong);
    }
}
