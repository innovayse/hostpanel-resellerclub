using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Web;
using Hostpanel.Sdk.Plugins.Registrar;

namespace Innovayse.Hostpanel.Plugins.ResellerClub.Tests.Support;

/// <summary>
/// The fake of the ResellerClub API: an <see cref="HttpMessageHandler"/> that keeps the state of a few domains,
/// customers and
/// contacts and answers the calls the plugin makes the way this plugin assumes ResellerClub does (see the README). It
/// records every request, charges a balance, and refuses what the real API would refuse, so a test can prove that the
/// plugin
/// asks before it acts and never repeats a purchase.
/// </summary>
internal sealed class FakeResellerClub : HttpMessageHandler
{
    /// <summary>The reseller id the fake accepts; synthetic.</summary>
    public const string UserId = "845901";

    /// <summary>The API key the fake accepts; synthetic.</summary>
    public const string ApiKey = "sample-api-key-7731";

    /// <summary>The price of one year of a registration, a transfer or a renewal.</summary>
    public const decimal PricePerYear = 10m;

    /// <summary>The first nameserver the fake gives a new customer's domains.</summary>
    public const string DefaultNameserver1 = "ns1.default.example.test";

    /// <summary>The second nameserver the fake gives a new customer's domains.</summary>
    public const string DefaultNameserver2 = "ns2.default.example.test";

    /// <summary>The prefix of every API path.</summary>
    private const string ApiPrefix = "/api/";

    /// <summary>
    /// The words of the record types in the path of an add or a remove call, and the type each one stands for.
    /// </summary>
    private static readonly Dictionary<string, string> RecordTypes = new(StringComparer.Ordinal)
    {
        ["ipv4"] = "A",
        ["ipv6"] = "AAAA",
        ["cname"] = "CNAME",
        ["mx"] = "MX",
        ["txt"] = "TXT",
        ["ns"] = "NS",
    };

    /// <summary>The domains the account holds, by name.</summary>
    private readonly Dictionary<string, FakeDomain> _domains = new(StringComparer.Ordinal);

    /// <summary>The customers of the account: the sign in name to the id.</summary>
    private readonly Dictionary<string, string> _customers = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The stored contacts: the id to the fields as they were sent.</summary>
    private readonly Dictionary<string, Dictionary<string, string>> _contacts = new(StringComparer.Ordinal);

    /// <summary>
    /// The domains held at another registrar that can be transferred in: the name to the authorization code.
    /// </summary>
    private readonly Dictionary<string, string> _external = new(StringComparer.Ordinal);

    /// <summary>The next id the fake hands out.</summary>
    private int _nextId = 1000;

    /// <summary>The moment the fake's calendar starts at; every registration begins here.</summary>
    public static DateTimeOffset Now { get; } = new(2026, 11, 11, 9, 30, 0, TimeSpan.Zero);

    /// <summary>Gets every request the plugin sent, in order.</summary>
    public List<RecordedRequest> Requests { get; } = [];

    /// <summary>Gets or sets the balance of the reseller account.</summary>
    public decimal Balance { get; set; } = 1000m;

    /// <summary>Gets the names held at another registrar that make an availability check answer taken.</summary>
    public HashSet<string> TakenElsewhere { get; } = new(StringComparer.Ordinal);

    /// <summary>Gets the top level domains the fake refuses to sell.</summary>
    public HashSet<string> UnsupportedTlds { get; } = new(StringComparer.Ordinal);

    /// <summary>
    /// Gets or sets a hook that can answer a request instead of the fake; it returns <see langword="null"/> to let the
    /// fake answer.
    /// </summary>
    public Func<RecordedRequest, HttpResponseMessage?>? Interceptor { get; set; }

    /// <summary>Gets how many registrations the fake carried out.</summary>
    public int RegisterCalls { get; private set; }

    /// <summary>Gets how many transfers the fake started.</summary>
    public int TransferCalls { get; private set; }

    /// <summary>Gets how many renewals the fake carried out.</summary>
    public int RenewCalls { get; private set; }

    /// <summary>Counts the requests sent to one call path.</summary>
    /// <param name="path">The call path, such as <c>domains/register.json</c>.</param>
    /// <returns>The number of requests.</returns>
    public int Count(string path)
    {
        return Requests.Count(request => request.Path == path);
    }

    /// <summary>Adds a domain the account holds, with a customer and a contact.</summary>
    /// <param name="name">The domain name.</param>
    /// <param name="expiresAt">When the registration ends.</param>
    /// <param name="contact">The registrant, or <see langword="null"/> for a plain sample.</param>
    /// <returns>The order.</returns>
    public FakeDomain AddDomain(string name, DateTimeOffset? expiresAt, RegistrarContact? contact = null)
    {
        var holder = contact ?? SampleContact();
        var customerId = CustomerFor(holder.Email);
        var domain = new FakeDomain(NextId(), name, expiresAt)
        {
            CustomerId = customerId,
            ContactId = StoreContact(ContactFields(holder)),
        };
        _domains.Add(name, domain);
        return domain;
    }

    /// <summary>
    /// Adds a domain held at another registrar, which the plugin can transfer in with the right code.
    /// </summary>
    /// <param name="name">The domain name.</param>
    /// <param name="authorizationCode">The code the other registrar gives.</param>
    public void AddExternalDomain(string name, string authorizationCode)
    {
        _external[name] = authorizationCode;
    }

    /// <summary>Finds a domain the account holds.</summary>
    /// <param name="name">The domain name.</param>
    /// <returns>The order, or <see langword="null"/> when the account holds none.</returns>
    public FakeDomain? Find(string name)
    {
        return _domains.GetValueOrDefault(name);
    }

    /// <summary>Gets the contact fields the registrar stored for an id.</summary>
    /// <param name="contactId">The contact id.</param>
    /// <returns>The fields as they were sent, or <see langword="null"/> when no such contact is stored.</returns>
    public IReadOnlyDictionary<string, string>? ContactOf(string contactId)
    {
        return _contacts.GetValueOrDefault(contactId);
    }

    /// <summary>Gets how many contacts the registrar stores.</summary>
    public int ContactCount => _contacts.Count;

    /// <summary>Gets how many customers the registrar holds.</summary>
    public int CustomerCount => _customers.Count;

    /// <summary>Builds the sample contact the fake uses when a test gives none.</summary>
    /// <returns>The contact, with synthetic data.</returns>
    public static RegistrarContact SampleContact()
    {
        return new RegistrarContact(
            "Ada",
            "Sample",
            null,
            "owner@example.test",
            "+1.5550100",
            "1 Example Street",
            null,
            "Example City",
            "Example State",
            "00000",
            "US");
    }

    /// <inheritdoc/>
    protected override async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        var address = request.RequestUri ?? throw new InvalidOperationException("The request has no address.");
        var body = request.Content is null ? string.Empty : await request.Content.ReadAsStringAsync(cancellationToken);
        var parsed = HttpUtility.ParseQueryString(body);
        var fields = parsed.AllKeys.OfType<string>().ToDictionary(
            key => key,
            key => parsed.GetValues(key) ?? [],
            StringComparer.Ordinal);
        var path = address.AbsolutePath.StartsWith(
            ApiPrefix,
            StringComparison.Ordinal) ? address.AbsolutePath[ApiPrefix.Length..] : address.AbsolutePath;
        var recorded = new RecordedRequest(request.Method, address, path, fields);
        Requests.Add(recorded);

        if (Interceptor?.Invoke(recorded) is { } injected)
        {
            return injected;
        }

        if (recorded.Field("auth-userid") != UserId || recorded.Field("api-key") != ApiKey)
        {
            return Reply(HttpStatusCode.Unauthorized, Failure("Authentication failed"));
        }

        return Handle(recorded);
    }

    /// <summary>Builds a failed answer: HTTP 200 with the error status and a sentence.</summary>
    /// <param name="sentence">The sentence.</param>
    /// <returns>The JSON text.</returns>
    public static string Failure(string sentence)
    {
        return JsonSerializer.Serialize(
            new Dictionary<string, object> { ["status"] = "ERROR", ["message"] = sentence });
    }

    /// <summary>Builds an answer with a JSON body.</summary>
    /// <param name="status">The HTTP status.</param>
    /// <param name="json">The JSON text.</param>
    /// <returns>The response.</returns>
    public static HttpResponseMessage Reply(HttpStatusCode status, string json)
    {
        return new HttpResponseMessage(status) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
    }

    /// <summary>Routes a request to the call it asks for.</summary>
    /// <param name="request">The authenticated request.</param>
    /// <returns>The answer.</returns>
    private HttpResponseMessage Handle(RecordedRequest request)
    {
        if (request.Path.StartsWith("dns/manage/add-", StringComparison.Ordinal))
        {
            return AddRecord(request);
        }

        if (request.Path.StartsWith("dns/manage/delete-", StringComparison.Ordinal))
        {
            return DeleteRecord(request);
        }

        return request.Path switch
        {
            "domains/search.json" => SearchDomains(request),
            "domains/available.json" => Available(request),
            "domains/details.json" => Details(request),
            "domains/register.json" => Register(request),
            "domains/transfer.json" => Transfer(request),
            "domains/renew.json" => Renew(request),
            "domains/modify-ns.json" => Change(request, domain => domain.Nameservers = request.Fields["ns"].ToList()),
            "domains/enable-theft-protection.json" => Change(request, domain => domain.Locked = true),
            "domains/disable-theft-protection.json" => Change(request, domain => domain.Locked = false),
            "domains/modify-privacy-protection.json" => ChangePrivacy(request),
            "domains/modify-auto-renewal-status.json" => Change(
                request,
                domain => domain.Recurring = request.Field("auto-renew") == "true"),
            "domains/modify-contact.json" => Change(
                request,
                domain => domain.ContactId = request.Field("reg-contact-id") ?? string.Empty),
            "domains/customer-default-ns.json" => Answer(
                new Dictionary<string, object> { ["ns1"] = DefaultNameserver1, ["ns2"] = DefaultNameserver2 }),
            "customers/search.json" => SearchCustomers(request),
            "customers/signup.json" => Signup(request),
            "contacts/add.json" => AddContact(request),
            "dns/manage/search-records.json" => SearchRecords(request),
            _ => Reply(HttpStatusCode.OK, Failure("No such call")),
        };
    }

    /// <summary>Answers a payload as JSON.</summary>
    /// <param name="payload">The members of the answer.</param>
    /// <returns>The response.</returns>
    private static HttpResponseMessage Answer(Dictionary<string, object> payload)
    {
        return Reply(HttpStatusCode.OK, JsonSerializer.Serialize(payload));
    }

    /// <summary>Answers a failed call.</summary>
    /// <param name="sentence">The sentence.</param>
    /// <returns>The response.</returns>
    private static HttpResponseMessage Refuse(string sentence)
    {
        return Reply(HttpStatusCode.OK, Failure(sentence));
    }

    /// <summary>Answers the success of a purchase or a change.</summary>
    /// <param name="entityId">The order id the answer names, or <see langword="null"/> for a change.</param>
    /// <returns>The response.</returns>
    private static HttpResponseMessage Success(string? entityId)
    {
        var payload = new Dictionary<string, object> { ["status"] = "Success", ["actionstatus"] = "Success" };
        if (entityId is not null)
        {
            payload["entityid"] = entityId;
        }

        return Answer(payload);
    }

    /// <summary>Hands out the next id.</summary>
    /// <returns>The id as text.</returns>
    private string NextId()
    {
        return (++_nextId).ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>Finds or creates the customer of an e-mail address.</summary>
    /// <param name="email">The sign in name.</param>
    /// <returns>The customer id.</returns>
    private string CustomerFor(string email)
    {
        if (!_customers.TryGetValue(email, out var id))
        {
            id = NextId();
            _customers[email] = id;
        }

        return id;
    }

    /// <summary>Stores a contact.</summary>
    /// <param name="fields">The contact fields as the plugin sends them.</param>
    /// <returns>The new contact id.</returns>
    private string StoreContact(Dictionary<string, string> fields)
    {
        var id = NextId();
        _contacts[id] = fields;
        return id;
    }

    /// <summary>Writes a contact as the fields the plugin sends.</summary>
    /// <param name="contact">The contact.</param>
    /// <returns>The fields.</returns>
    private static Dictionary<string, string> ContactFields(RegistrarContact contact)
    {
        var phone = contact.Phone.TrimStart('+').Split('.');
        var fields = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["name"] = contact.FirstName + " " + contact.LastName,
            ["company"] = contact.Organization ?? "Not Applicable",
            ["email"] = contact.Email,
            ["address-line-1"] = contact.Address1,
            ["city"] = contact.City,
            ["state"] = contact.State,
            ["country"] = contact.Country,
            ["zipcode"] = contact.PostalCode,
            ["phone-cc"] = phone[0],
            ["phone"] = phone[1],
        };
        if (contact.Address2 is not null)
        {
            fields["address-line-2"] = contact.Address2;
        }

        return fields;
    }

    /// <summary>Slices a list of rows into the page a search asks for and answers it.</summary>
    /// <param name="request">The search request, with its paging fields.</param>
    /// <param name="all">Every matching row.</param>
    /// <returns>The response.</returns>
    private static HttpResponseMessage Rows(RecordedRequest request, IReadOnlyList<Dictionary<string, object>> all)
    {
        var size = int.Parse(request.Field("no-of-records") ?? "10", CultureInfo.InvariantCulture);
        var page = int.Parse(request.Field("page-no") ?? "1", CultureInfo.InvariantCulture);
        var slice = all.Skip((page - 1) * size).Take(size).ToList();
        var payload = new Dictionary<string, object>
        {
            ["recsonpage"] = slice.Count.ToString(CultureInfo.InvariantCulture),
            ["recsindb"] = all.Count.ToString(CultureInfo.InvariantCulture),
        };
        for (var index = 0; index < slice.Count; index++)
        {
            payload[((page - 1) * size + index + 1).ToString(CultureInfo.InvariantCulture)] = slice[index];
        }

        return Answer(payload);
    }

    /// <summary>Finds the domain a request names by its order id.</summary>
    /// <param name="request">The request.</param>
    /// <returns>The order, or <see langword="null"/>.</returns>
    private FakeDomain? ByOrder(RecordedRequest request)
    {
        return _domains.Values.FirstOrDefault(domain => domain.OrderId == request.Field("order-id"));
    }

    /// <summary>Finds the domain a request names by its domain name.</summary>
    /// <param name="request">The request.</param>
    /// <returns>The order, or <see langword="null"/>.</returns>
    private FakeDomain? ByName(RecordedRequest request)
    {
        return _domains.GetValueOrDefault(request.Field("domain-name") ?? string.Empty);
    }

    /// <summary>Answers a domain search.</summary>
    /// <param name="request">The request.</param>
    /// <returns>The response.</returns>
    private HttpResponseMessage SearchDomains(RecordedRequest request)
    {
        var filter = (request.Field("domain-name") ?? string.Empty).ToLowerInvariant();
        var rows = _domains.Values
            .Where(domain => domain.Name.Contains(filter, StringComparison.Ordinal))
            .OrderBy(domain => domain.Name, StringComparer.Ordinal)
            .Select(domain => new Dictionary<string, object>
            {
                ["entity.description"] = domain.Name,
                ["orders.orderid"] = domain.OrderId,
                ["entity.currentstatus"] = domain.Active ? "Active" : "InActive",
            })
            .ToList();
        return Rows(request, rows);
    }

    /// <summary>Answers an availability check.</summary>
    /// <param name="request">The request.</param>
    /// <returns>The response.</returns>
    private HttpResponseMessage Available(RecordedRequest request)
    {
        var tld = request.Field("tlds") ?? string.Empty;
        if (UnsupportedTlds.Contains(tld))
        {
            return Refuse("The TLD is not supported by this registrar");
        }

        var name = request.Field("domain-name") + "." + tld;
        var status = "available";
        if (_domains.ContainsKey(name))
        {
            status = "regthroughus";
        }
        else if (TakenElsewhere.Contains(name))
        {
            status = "regthroughothers";
        }

        var entry = new Dictionary<string, object> { ["status"] = status, ["classkey"] = "domcno" };
        return Answer(new Dictionary<string, object> { [name] = entry });
    }

    /// <summary>Answers a details call.</summary>
    /// <param name="request">The request.</param>
    /// <returns>The response.</returns>
    private HttpResponseMessage Details(RecordedRequest request)
    {
        var domain = ByOrder(request);
        if (domain is null)
        {
            return Refuse("No Entity found for the order");
        }

        var payload = new Dictionary<string, object>
        {
            ["orderid"] = domain.OrderId,
            ["domainname"] = domain.Name,
            ["currentstatus"] = domain.Active ? "Active" : "InActive",
            ["recurring"] = domain.Recurring ? "true" : "false",
            ["isprivacyprotected"] = domain.Privacy ? "true" : "false",
            ["orderstatus"] = domain.Locked ? new[] { "transferlock" } : Array.Empty<string>(),
            ["customerid"] = domain.CustomerId,
            ["domsecret"] = domain.Secret,
        };
        if (domain.ExpiresAt is { } expiresAt)
        {
            payload["endtime"] = expiresAt.ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture);
        }

        for (var index = 0; index < domain.Nameservers.Count; index++)
        {
            payload["ns" + (index + 1).ToString(CultureInfo.InvariantCulture)] = domain.Nameservers[index];
        }

        if (_contacts.TryGetValue(domain.ContactId, out var contact))
        {
            payload["registrantcontact"] = new Dictionary<string, object>
            {
                ["name"] = contact["name"],
                ["company"] = contact["company"],
                ["emailaddr"] = contact["email"],
                ["address1"] = contact["address-line-1"],
                ["address2"] = contact.GetValueOrDefault("address-line-2", string.Empty),
                ["city"] = contact["city"],
                ["state"] = contact["state"],
                ["country"] = contact["country"],
                ["zip"] = contact["zipcode"],
                ["telnocc"] = contact["phone-cc"],
                ["telno"] = contact["phone"],
            };
        }

        return Answer(payload);
    }

    /// <summary>Answers a customer search.</summary>
    /// <param name="request">The request.</param>
    /// <returns>The response.</returns>
    private HttpResponseMessage SearchCustomers(RecordedRequest request)
    {
        var filter = request.Field("username") ?? string.Empty;
        var rows = _customers
            .Where(customer => customer.Key.Contains(filter, StringComparison.OrdinalIgnoreCase))
            .Select(customer => new Dictionary<string, object>
            {
                ["customer.username"] = customer.Key,
                ["customer.customerid"] = customer.Value,
            })
            .ToList();
        return Rows(request, rows);
    }

    /// <summary>Answers a customer signup; the password has to meet the registrar's rules.</summary>
    /// <param name="request">The request.</param>
    /// <returns>The response.</returns>
    private HttpResponseMessage Signup(RecordedRequest request)
    {
        var password = request.Field("passwd") ?? string.Empty;
        var strong = password.Length is >= 8 and <= 15
            && password.Any(char.IsUpper)
            && password.Any(char.IsLower)
            && password.Any(char.IsDigit);
        if (!strong)
        {
            return Refuse("The password does not meet the rules");
        }

        var email = request.Field("username") ?? string.Empty;
        if (_customers.ContainsKey(email))
        {
            return Refuse("The username is already in use");
        }

        return Reply(HttpStatusCode.OK, CustomerFor(email));
    }

    /// <summary>Answers the storing of a contact.</summary>
    /// <param name="request">The request.</param>
    /// <returns>The response.</returns>
    private HttpResponseMessage AddContact(RecordedRequest request)
    {
        if (!_customers.ContainsValue(request.Field("customer-id") ?? string.Empty))
        {
            return Refuse("The customer does not exist");
        }

        var fields = request.Fields
            .Where(field => field.Key is not ("auth-userid" or "api-key"))
            .ToDictionary(field => field.Key, field => field.Value[0], StringComparer.Ordinal);
        return Reply(HttpStatusCode.OK, StoreContact(fields));
    }

    /// <summary>Answers a registration: it charges the balance and creates the order.</summary>
    /// <param name="request">The request.</param>
    /// <returns>The response.</returns>
    private HttpResponseMessage Register(RecordedRequest request)
    {
        var name = request.Field("domain-name") ?? string.Empty;
        if (_domains.ContainsKey(name))
        {
            return Refuse("The domain is already registered");
        }

        var knownCustomer = _customers.ContainsValue(request.Field("customer-id") ?? string.Empty);
        var knownContact = _contacts.ContainsKey(request.Field("reg-contact-id") ?? string.Empty);
        if (!knownCustomer || !knownContact)
        {
            return Refuse("The customer or the contact does not exist");
        }

        var years = int.Parse(request.Field("years") ?? "1", CultureInfo.InvariantCulture);
        if (Balance < PricePerYear * years)
        {
            return Refuse("Insufficient funds in your account");
        }

        Balance -= PricePerYear * years;
        RegisterCalls++;
        var domain = new FakeDomain(NextId(), name, Now.AddYears(years))
        {
            CustomerId = request.Field("customer-id") ?? string.Empty,
            ContactId = request.Field("reg-contact-id") ?? string.Empty,
            Privacy = request.Field("purchase-privacy") == "true",
            Recurring = request.Field("auto-renew") == "true",
            Nameservers = request.Fields["ns"].ToList(),
        };
        _domains.Add(name, domain);
        return Success(domain.OrderId);
    }

    /// <summary>
    /// Answers an incoming transfer: it needs the right authorization code, charges the balance and creates an
    /// unfinished order.
    /// </summary>
    /// <param name="request">The request.</param>
    /// <returns>The response.</returns>
    private HttpResponseMessage Transfer(RecordedRequest request)
    {
        var name = request.Field("domain-name") ?? string.Empty;
        if (_domains.ContainsKey(name))
        {
            return Refuse("The domain is already registered");
        }

        if (!_external.TryGetValue(name, out var code) || code != request.Field("auth-code"))
        {
            return Refuse("The authorization code is invalid");
        }

        if (Balance < PricePerYear)
        {
            return Refuse("Insufficient funds in your account");
        }

        Balance -= PricePerYear;
        TransferCalls++;
        var domain = new FakeDomain(NextId(), name, null)
        {
            Active = false,
            CustomerId = request.Field("customer-id") ?? string.Empty,
            ContactId = request.Field("reg-contact-id") ?? string.Empty,
        };
        _domains.Add(name, domain);
        return Success(domain.OrderId);
    }

    /// <summary>
    /// Answers a renewal: the expiry the caller names has to be the registrar's own, the balance is charged and the
    /// expiry moves.
    /// </summary>
    /// <param name="request">The request.</param>
    /// <returns>The response.</returns>
    private HttpResponseMessage Renew(RecordedRequest request)
    {
        var domain = ByOrder(request);
        if (domain is null || domain.ExpiresAt is not { } expiresAt)
        {
            return Refuse("No Entity found for the order");
        }

        if (request.Field("exp-date") != expiresAt.ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture))
        {
            return Refuse("The expiry date does not match");
        }

        var years = int.Parse(request.Field("years") ?? "1", CultureInfo.InvariantCulture);
        if (Balance < PricePerYear * years)
        {
            return Refuse("Insufficient funds in your account");
        }

        Balance -= PricePerYear * years;
        RenewCalls++;
        domain.ExpiresAt = expiresAt.AddYears(years);
        return Success(null);
    }

    /// <summary>Applies a change to the order a request names.</summary>
    /// <param name="request">The request.</param>
    /// <param name="change">The change.</param>
    /// <returns>The response.</returns>
    private HttpResponseMessage Change(RecordedRequest request, Action<FakeDomain> change)
    {
        var domain = ByOrder(request);
        if (domain is null)
        {
            return Refuse("No Entity found for the order");
        }

        change(domain);
        return Success(null);
    }

    /// <summary>Answers a WHOIS privacy switch, which needs a reason.</summary>
    /// <param name="request">The request.</param>
    /// <returns>The response.</returns>
    private HttpResponseMessage ChangePrivacy(RecordedRequest request)
    {
        return string.IsNullOrWhiteSpace(request.Field("reason"))
            ? Refuse("A reason is required")
            : Change(request, domain => domain.Privacy = request.Field("protect-privacy") == "true");
    }

    /// <summary>Answers a search of the records of one type in a zone.</summary>
    /// <param name="request">The request.</param>
    /// <returns>The response.</returns>
    private HttpResponseMessage SearchRecords(RecordedRequest request)
    {
        var domain = ByName(request);
        if (domain is null)
        {
            return Refuse("The domain is not in the account");
        }

        var rows = domain.Zone
            .Where(record => record.Type == request.Field("type"))
            .Select(record => new Dictionary<string, object>
            {
                ["type"] = record.Type,
                ["host"] = record.Host,
                ["value"] = record.Value,
                ["timetolive"] = record.Ttl.ToString(CultureInfo.InvariantCulture),
                ["priority"] = record.Priority?.ToString(CultureInfo.InvariantCulture) ?? string.Empty,
            })
            .ToList();
        return Rows(request, rows);
    }

    /// <summary>
    /// Answers the adding of a record; a record that is already there is an error, as at the registrar.
    /// </summary>
    /// <param name="request">The request.</param>
    /// <returns>The response.</returns>
    private HttpResponseMessage AddRecord(RecordedRequest request)
    {
        var domain = ByName(request);
        var word = request.Path["dns/manage/add-".Length..].Replace(
            "-record.json",
            string.Empty,
            StringComparison.Ordinal);
        if (domain is null || !RecordTypes.TryGetValue(word, out var type))
        {
            return Refuse("The domain is not in the account");
        }

        var host = (request.Field("host") ?? string.Empty).ToLowerInvariant();
        var value = request.Field("value") ?? string.Empty;
        if (domain.Zone.Any(record => record.Type == type && record.Host == host && record.Value == value))
        {
            return Refuse("The record already exists");
        }

        var ttl = int.Parse(request.Field("ttl") ?? "14400", CultureInfo.InvariantCulture);
        int? priority = int.TryParse(
            request.Field("priority"),
            NumberStyles.None,
            CultureInfo.InvariantCulture,
            out var parsed) ? parsed : null;
        domain.Zone.Add(new FakeDnsRecord(type, host, value, ttl, priority));
        return Success(null);
    }

    /// <summary>Answers the removal of a record; a record that is not there is an error, as at the registrar.</summary>
    /// <param name="request">The request.</param>
    /// <returns>The response.</returns>
    private HttpResponseMessage DeleteRecord(RecordedRequest request)
    {
        var domain = ByName(request);
        var word = request.Path["dns/manage/delete-".Length..].Replace(
            "-record.json",
            string.Empty,
            StringComparison.Ordinal);
        if (domain is null || !RecordTypes.TryGetValue(word, out var type))
        {
            return Refuse("The domain is not in the account");
        }

        var host = (request.Field("host") ?? string.Empty).ToLowerInvariant();
        var removed = domain.Zone.RemoveAll(
            record => record.Type == type && record.Host == host && record.Value == request.Field("value"));
        return removed == 0 ? Refuse("The record does not exist") : Success(null);
    }
}
