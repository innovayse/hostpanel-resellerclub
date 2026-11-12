namespace Innovayse.Hostpanel.Plugins.ResellerClub.Infrastructure.Enums;

/// <summary>
/// Why an answer of ResellerClub could not be used, in terms that carry no registrar text. The values start at 1, 0 is
/// not valid, and they are written down because tests and the exception's message name them.
/// </summary>
public enum ResellerClubApiFault
{
    /// <summary>The API answered a status the plugin does not expect for a call that otherwise looked usable.</summary>
    UnexpectedStatus = 1,

    /// <summary>The body is not JSON.</summary>
    NotJson = 2,

    /// <summary>
    /// The API reported an error in a sentence that is not one of the few the plugin knows by heart, so what happened
    /// is not known.
    /// </summary>
    UnrecognisedError = 3,

    /// <summary>A search or a count answer holds no number of rows.</summary>
    MissingCount = 4,

    /// <summary>A search page holds no rows although more were counted.</summary>
    EmptyPage = 5,

    /// <summary>A search is longer than the number of pages the plugin reads.</summary>
    SearchTooLong = 6,

    /// <summary>An answer or a row holds no id, or an id that is not made of digits.</summary>
    MissingId = 7,

    /// <summary>An availability answer holds no status the plugin knows.</summary>
    UnknownAvailability = 8,

    /// <summary>An answer holds no nameservers.</summary>
    MissingNameservers = 9,

    /// <summary>A details answer is about another order than the one asked for.</summary>
    WrongOrder = 10,

    /// <summary>A details answer holds no domain name.</summary>
    MissingDomainName = 11,

    /// <summary>A details answer holds an order status the plugin does not know.</summary>
    UnknownOrderStatus = 12,

    /// <summary>A details answer holds an expiry that is not a moment.</summary>
    InvalidExpiry = 13,

    /// <summary>A DNS search row holds no host or no value.</summary>
    InvalidRecordRow = 14,

    /// <summary>A reseller answer holds no currency the plugin can read.</summary>
    MissingCurrency = 15,

    /// <summary>A price list holds a period or a price the plugin cannot read.</summary>
    InvalidPrice = 16,

    /// <summary>A product list names the same top level domain under two product keys.</summary>
    DuplicateTld = 17,

    /// <summary>The API throttled the call (HTTP 429), so nothing is known about the work.</summary>
    RateLimited = 18,

    /// <summary>
    /// The API answered a server error (HTTP 5xx) whose body is not a sentence the plugin knows, so nothing is known
    /// about the work.
    /// </summary>
    ServerError = 19,

    /// <summary>The answer is longer than the plugin reads, by its declared length or the bytes that arrived.</summary>
    TooLarge = 20,

    /// <summary>The API did not finish answering within the time the plugin waits.</summary>
    Timeout = 21,

    /// <summary>The connection failed or broke while the answer was read.</summary>
    Transport = 22,

    /// <summary>The answer came from an address that is not a ResellerClub API address, as after a redirect.</summary>
    ForeignHost = 23,

    /// <summary>A details answer does not report a state or an id that the requested change depends on.</summary>
    StateNotReported = 24,

    /// <summary>The API accepted a renewal but the expiry it reports afterwards did not move.</summary>
    RenewalNotVisible = 25,

    /// <summary>A product that has domain prices lists no top level domains.</summary>
    MissingTldList = 26,

    /// <summary>The price list holds no price for any top level domain.</summary>
    EmptyPriceList = 27,
}
