namespace Innovayse.Hostpanel.Plugins.ResellerClub.Infrastructure.Configuration;

/// <summary>
/// The names of the request fields the plugin sends and of the answer members it reads, and the fixed words
/// ResellerClub uses as their values. They are the one place the wire vocabulary is written down. The request fields
/// follow the knowledge base answers the README cites for each call. The answer members are what the plugin's author
/// understands the API to return: the README section "Assumptions to verify in the sandbox" lists them by call and
/// says which are documented and which are not, and a name the sandbox shows differently is corrected here only.
/// </summary>
internal static class ResellerClubFields
{
    // Request fields.

    /// <summary>The reseller's id, sent with every call.</summary>
    public const string AuthUserId = "auth-userid";

    /// <summary>The reseller's API key, sent with every call.</summary>
    public const string ApiKey = "api-key";

    /// <summary>A domain name; for the availability check, its first label.</summary>
    public const string DomainName = "domain-name";

    /// <summary>The top level domains an availability check covers.</summary>
    public const string Tlds = "tlds";

    /// <summary>The id of a domain order.</summary>
    public const string OrderId = "order-id";

    /// <summary>How much of a domain order a details call returns.</summary>
    public const string Options = "options";

    /// <summary>
    /// The <see cref="Options"/> value that returns everything, including the contacts and the authorization code.
    /// </summary>
    public const string OptionsAll = "All";

    /// <summary>How many rows a search returns per page.</summary>
    public const string NoOfRecords = "no-of-records";

    /// <summary>Which page of a search is wanted, starting at 1.</summary>
    public const string PageNo = "page-no";

    /// <summary>The number of years of a registration, a transfer or a renewal.</summary>
    public const string Years = "years";

    /// <summary>A nameserver; sent once per nameserver.</summary>
    public const string Nameserver = "ns";

    /// <summary>The id of a customer.</summary>
    public const string CustomerId = "customer-id";

    /// <summary>The id of the registrant contact.</summary>
    public const string RegistrantContactId = "reg-contact-id";

    /// <summary>The id of the administrative contact.</summary>
    public const string AdminContactId = "admin-contact-id";

    /// <summary>The id of the technical contact.</summary>
    public const string TechContactId = "tech-contact-id";

    /// <summary>The id of the billing contact.</summary>
    public const string BillingContactId = "billing-contact-id";

    /// <summary>What happens to the invoice of a purchase.</summary>
    public const string InvoiceOption = "invoice-option";

    /// <summary>
    /// The <see cref="InvoiceOption"/> value that pays from the reseller's balance and keeps no invoice.
    /// </summary>
    public const string NoInvoice = "NoInvoice";

    /// <summary>Whether a purchase includes WHOIS privacy.</summary>
    public const string PurchasePrivacy = "purchase-privacy";

    /// <summary>Whether the registrar renews the domain by itself.</summary>
    public const string AutoRenew = "auto-renew";

    /// <summary>The authorization code of an incoming transfer.</summary>
    public const string AuthCode = "auth-code";

    /// <summary>The expiry the caller believes the domain has, as seconds since the Unix epoch.</summary>
    public const string ExpiryDate = "exp-date";

    /// <summary>Whether WHOIS privacy is wanted.</summary>
    public const string ProtectPrivacy = "protect-privacy";

    /// <summary>Why a change is made; the registrar asks for it when privacy is switched.</summary>
    public const string Reason = "reason";

    /// <summary>The sign in name of a customer, which is an e-mail address.</summary>
    public const string Username = "username";

    /// <summary>The password of a new customer.</summary>
    public const string Password = "passwd";

    /// <summary>The language of a new customer.</summary>
    public const string LanguagePreference = "lang-pref";

    /// <summary>The kind of a contact or of a DNS record.</summary>
    public const string Type = "type";

    /// <summary>The name of a contact, or of a customer.</summary>
    public const string Name = "name";

    /// <summary>The organization of a contact.</summary>
    public const string Company = "company";

    /// <summary>The e-mail address of a contact.</summary>
    public const string Email = "email";

    /// <summary>The first address line of a contact.</summary>
    public const string AddressLine1 = "address-line-1";

    /// <summary>The second address line of a contact.</summary>
    public const string AddressLine2 = "address-line-2";

    /// <summary>The city of a contact.</summary>
    public const string City = "city";

    /// <summary>The state or region of a contact.</summary>
    public const string State = "state";

    /// <summary>The country code of a contact.</summary>
    public const string Country = "country";

    /// <summary>The postal code of a contact.</summary>
    public const string PostalCode = "zipcode";

    /// <summary>The country calling code of a contact's phone number.</summary>
    public const string PhoneCountryCode = "phone-cc";

    /// <summary>The subscriber number of a contact's phone number.</summary>
    public const string Phone = "phone";

    /// <summary>The host name of a DNS record.</summary>
    public const string Host = "host";

    /// <summary>The value of a DNS record.</summary>
    public const string Value = "value";

    /// <summary>The value a DNS record has now, which finds the record to change.</summary>
    public const string CurrentValue = "current-value";

    /// <summary>The value a DNS record gets when it is changed.</summary>
    public const string NewValue = "new-value";

    /// <summary>The time to live of a DNS record, in seconds.</summary>
    public const string TimeToLive = "ttl";

    /// <summary>The priority of an MX record.</summary>
    public const string Priority = "priority";

    /// <summary>The states of the contacts a search lists.</summary>
    public const string ContactStatus = "status";

    // Fixed request values.

    /// <summary>The word for true in a request.</summary>
    public const string True = "true";

    /// <summary>The word for false in a request.</summary>
    public const string False = "false";

    /// <summary>The kind of a contact the plugin stores.</summary>
    public const string ContactType = "Contact";

    /// <summary>The language of the customers the plugin creates.</summary>
    public const string EnglishLanguage = "en";

    /// <summary>The reason sent when WHOIS privacy is switched.</summary>
    public const string PrivacyReason = "Changed from Hostpanel";

    // Answer members.

    /// <summary>The member that says how a call ended.</summary>
    public const string Status = "status";

    /// <summary>The <see cref="Status"/> value of a call that failed, in any case.</summary>
    public const string StatusError = "error";

    /// <summary>The member that holds the sentence of a failed call.</summary>
    public const string Message = "message";

    /// <summary>The other member that can hold the sentence of a failed call.</summary>
    public const string Error = "error";

    /// <summary>The member of a search answer that holds the number of rows in all.</summary>
    public const string RowsInTotal = "recsindb";

    /// <summary>The member of a domain search row that holds the domain name.</summary>
    public const string RowDomainName = "entity.description";

    /// <summary>The member of a domain search row that holds the order id.</summary>
    public const string RowOrderId = "orders.orderid";

    /// <summary>The member of a customer search row that holds the sign in name.</summary>
    public const string RowCustomerUsername = "customer.username";

    /// <summary>The member of a customer search row that holds the customer id.</summary>
    public const string RowCustomerId = "customer.customerid";

    /// <summary>The member of a registration or transfer answer that holds the order id.</summary>
    public const string EntityId = "entityid";

    /// <summary>The member of a details answer that holds the order id.</summary>
    public const string DetailsOrderId = "orderid";

    /// <summary>The member of a details answer that holds the domain name.</summary>
    public const string DetailsDomainName = "domainname";

    /// <summary>The member of a details answer that holds where the order stands.</summary>
    public const string CurrentStatus = "currentstatus";

    /// <summary>The <see cref="CurrentStatus"/> value of a registered domain.</summary>
    public const string StatusActive = "Active";

    /// <summary>The <see cref="CurrentStatus"/> value of an order that is not finished.</summary>
    public const string StatusInactive = "InActive";

    /// <summary>The <see cref="CurrentStatus"/> value of an order the registrar suspended.</summary>
    public const string StatusSuspended = "Suspended";

    /// <summary>The <see cref="CurrentStatus"/> value of a deleted domain that can still be restored.</summary>
    public const string StatusPendingDeleteRestorable = "Pending Delete Restorable";

    /// <summary>The <see cref="CurrentStatus"/> value of a deleted order.</summary>
    public const string StatusDeleted = "Deleted";

    /// <summary>The <see cref="CurrentStatus"/> value of an archived order.</summary>
    public const string StatusArchived = "Archived";

    /// <summary>The member of a details answer that holds the expiry, as seconds since the Unix epoch.</summary>
    public const string EndTime = "endtime";

    /// <summary>The member of a details answer that tells whether the registrar renews the domain.</summary>
    public const string Recurring = "recurring";

    /// <summary>The member of a details answer that tells whether WHOIS privacy is on.</summary>
    public const string IsPrivacyProtected = "isprivacyprotected";

    /// <summary>The member of a details answer that lists the states of the order.</summary>
    public const string OrderStatus = "orderstatus";

    /// <summary>The entry of <see cref="OrderStatus"/> that says the domain is locked against transfer.</summary>
    public const string TransferLock = "transferlock";

    /// <summary>The member of a details answer that holds the authorization code.</summary>
    public const string AuthorizationSecret = "domsecret";

    /// <summary>The member of a details answer that holds the customer id.</summary>
    public const string DetailsCustomerId = "customerid";

    /// <summary>The prefix of the members that hold the nameservers: <c>ns1</c>, <c>ns2</c> and so on.</summary>
    public const string NameserverPrefix = "ns";

    /// <summary>The member of a details answer that holds the registrant contact.</summary>
    public const string RegistrantContact = "registrantcontact";

    /// <summary>The member of a contact that holds the e-mail address.</summary>
    public const string ContactEmail = "emailaddr";

    /// <summary>The member of a contact that holds the first address line.</summary>
    public const string ContactAddress1 = "address1";

    /// <summary>The member of a contact that holds the second address line.</summary>
    public const string ContactAddress2 = "address2";

    /// <summary>The member of a contact that holds the postal code.</summary>
    public const string ContactPostalCode = "zip";

    /// <summary>The member of a contact that holds the country calling code.</summary>
    public const string ContactPhoneCountryCode = "telnocc";

    /// <summary>The member of a contact that holds the subscriber number.</summary>
    public const string ContactPhone = "telno";

    /// <summary>The member of a DNS record that holds its time to live.</summary>
    public const string RecordTimeToLive = "timetolive";

    /// <summary>The availability of a name nobody holds.</summary>
    public const string Available = "available";

    /// <summary>The availability of a name held through the registrar's own side.</summary>
    public const string TakenThroughUs = "regthroughus";

    /// <summary>The availability of a name held through another registrar.</summary>
    public const string TakenThroughOthers = "regthroughothers";

    /// <summary>The prefix of the members of a contact search row that describe the contact.</summary>
    public const string ContactRowPrefix = "contact.";

    /// <summary>The member of a contact search row that holds the contact id.</summary>
    public const string RowContactId = "entity.entityid";

    /// <summary>The member of a reseller answer that holds the currency the reseller pays the registrar in.</summary>
    public const string AccountingCurrency = "accountingcurrencysymbol";

    /// <summary>The member of a product that lists the top level domains it covers.</summary>
    public const string TldList = "tldlist";

    /// <summary>The member of a domain price list that holds the registration prices, by number of years.</summary>
    public const string PriceRegister = "addnewdomain";

    /// <summary>The member of a domain price list that holds the prices of a transfer in, by number of years.</summary>
    public const string PriceTransfer = "addtransferdomain";

    /// <summary>The member of a domain price list that holds the prices of a renewal, by number of years.</summary>
    public const string PriceRenew = "renewdomain";
}
