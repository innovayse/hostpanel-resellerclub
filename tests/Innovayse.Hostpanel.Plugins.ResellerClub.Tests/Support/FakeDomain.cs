namespace Innovayse.Hostpanel.Plugins.ResellerClub.Tests.Support;

/// <summary>One domain order the fake registrar holds, with the state the plugin reads and changes.</summary>
internal sealed class FakeDomain
{
    /// <summary>The current status of a registered domain, as the details answer writes it.</summary>
    public const string ActiveStatus = "Active";

    /// <summary>The current status of an order that is not finished, as the details answer writes it.</summary>
    public const string InactiveStatus = "InActive";

    /// <summary>The current status of a deleted order, as the details answer writes it.</summary>
    public const string DeletedStatus = "Deleted";

    /// <summary>Initializes the order.</summary>
    /// <param name="orderId">The order id.</param>
    /// <param name="name">The domain name, in lower case.</param>
    /// <param name="expiresAt">
    /// When the registration ends, or <see langword="null"/> for an order that has no expiry yet.
    /// </param>
    public FakeDomain(string orderId, string name, DateTimeOffset? expiresAt)
    {
        OrderId = orderId;
        Name = name;
        ExpiresAt = expiresAt;
    }

    /// <summary>Gets the order id.</summary>
    public string OrderId { get; }

    /// <summary>Gets the domain name.</summary>
    public string Name { get; }

    /// <summary>Gets or sets when the registration ends.</summary>
    public DateTimeOffset? ExpiresAt { get; set; }

    /// <summary>Gets or sets where the order stands, written the way the details answer writes it.</summary>
    public string Status { get; set; } = ActiveStatus;

    /// <summary>Gets or sets a value that tells whether the registrar renews the domain by itself.</summary>
    public bool Recurring { get; set; }

    /// <summary>Gets or sets a value that tells whether WHOIS privacy is on.</summary>
    public bool Privacy { get; set; }

    /// <summary>Gets or sets a value that tells whether the domain is locked against transfer.</summary>
    public bool Locked { get; set; } = true;

    /// <summary>Gets or sets the nameservers, in order.</summary>
    public List<string> Nameservers { get; set; } = ["ns1.default.example.test", "ns2.default.example.test"];

    /// <summary>Gets or sets the id of the customer the order belongs to.</summary>
    public string CustomerId { get; set; } = string.Empty;

    /// <summary>Gets or sets the id of the contact used for every role.</summary>
    public string ContactId { get; set; } = string.Empty;

    /// <summary>Gets or sets the authorization code.</summary>
    public string Secret { get; set; } = "Sample-Auth-4471";

    /// <summary>Gets the records of the DNS zone.</summary>
    public List<FakeDnsRecord> Zone { get; } = [];
}
