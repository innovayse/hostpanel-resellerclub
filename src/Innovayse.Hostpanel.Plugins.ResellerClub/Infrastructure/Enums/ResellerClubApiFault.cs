namespace Innovayse.Hostpanel.Plugins.ResellerClub.Infrastructure.Enums;

/// <summary>
/// Why an answer of ResellerClub could not be used, in terms that carry no registrar text. The values start at 1, 0 is
/// not valid, and they are written down because tests and the exception's message name them.
/// </summary>
public enum ResellerClubApiFault
{
    /// <summary>The API answered a server error, throttled the call or answered an unexpected status.</summary>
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
}
