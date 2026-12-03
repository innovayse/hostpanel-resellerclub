# Hostpanel ResellerClub plugin

[Hostpanel](https://github.com/innovayse/hostpanel) |
[Documentation](https://hostpanel.innovayse.com/docs/) |
[Discord](https://discord.gg/NfqTkyTgD)

A domain registrar plugin for [Hostpanel](https://github.com/innovayse/hostpanel), published by Innovayse. It lets the host
sell and manage domains through one ResellerClub reseller account. It is an external plugin: a separate .NET class library that
references only the published `Hostpanel.Sdk` package.

- Plugin id: `resellerclub`, type `Registrar`, manifest version 2, capability `registrarOperations`.
- SDK: `Hostpanel.Sdk` **3.19.0** (3.6.0 was the first release with the registrar contract; 3.7.0 adds `PluginHttp` and `SecretMask`), pinned in `Directory.Packages.props`. The manifest adds `connectionRole` to the settings. The code reads the role contacts and the extended attributes that SDK 3.11.0 adds to a registration, a transfer and a contact change, and answers an availability reason, so `minHostVersion` is 0.12.0, the first host release that ships `Hostpanel.Sdk` 3.19.0.
- Target: `net8.0`.
- License: proprietary, all rights reserved by Innovayse (see `LICENSE`).

## What it does

The plugin implements `IRegistrarOperationsPlugin`. The reference the host keeps for a domain is its ResellerClub order id.
Every change reads what the registrar holds first and acts only when the wanted state is not already there, so a repeat after
a lost answer ends in the same state.

| Host operation | What the plugin does |
|---|---|
| `CheckAvailabilityAsync` | Availability of the name. A name the registrar reports as registered, here or at another registrar, answers the reason `Registered`, and a text that is not a domain name answers `InvalidName`. A free name has no reason. How the registrar words a top level domain it does not sell is not known, so that case throws. |
| `RegisterAsync` | Finds the domain among the account's orders first (found: `AlreadyApplied` with the same order id). Otherwise finds or creates the customer of the registrant's e-mail address, finds the contact the customer already holds with the same details or stores it, and registers, paid from the reseller balance (`NoInvoice`). The administrative, technical and billing roles take the contacts the host sent, each found or stored once (a role equal to the registrant shares its contact), and a role with no contact takes the registrant. Without nameservers the customer's default ones are used. A registration that carries extended attributes is refused as `Other` before anything is stored or bought, see "Known limitations". |
| `TransferAsync` | Same lookup and the same role contacts and refusal of extended attributes, then starts the transfer with the authorization code. The order answers `RequiresPolling` until the registrar finishes it. |
| `RenewAsync` | Reads the registrar's expiry. When it is already at or past the host's expiry plus the years the answer is `AlreadyApplied`. Otherwise the registrar's own expiry is sent as `exp-date`, which the registrar checks, together with the order's own automatic renewal setting as `auto-renew` (the call [requires it](https://manage.resellerclub.com/kb/answer/746), and the order's value leaves the setting as it was; an order that does not report it throws a `StateNotReported` fault). The expiry is read again to prove it moved (`RenewalNotVisible` fault when it did not). |
| `CheckDomainActiveAsync` | Reads the order: `Active` finishes it, `InActive` keeps it pending (`RequiresPolling`). The other statuses the [details answer](https://manage.resellerclub.com/kb/answer/1755) documents are explicit, see "Order statuses" below; a status that is not documented throws. |
| `SetNameserversAsync` | Compares with the current list (case and a trailing dot ignored) and changes only when different. |
| `SetAutoRenewAsync`, `SetWhoisPrivacyAsync`, `SetRegistrarLockAsync` | Read the state, change only when different. A state the registrar does not report throws. |
| `InitiateOutgoingTransferAsync` | Unlocks the domain (the same call as switching the lock off). |
| `GetEppCodeAsync` | Reads the authorization code. A domain the account holds for which the registrar reveals no code is an unknown state and throws; `NotSupported` is for a registrar that never reveals one. |
| `GetContactAsync`, `SetContactAsync` | Reads the registrant; a change finds or stores the contacts and points the four roles at them. It is always sent and never answered as applied already: a change replaces every role (a role with no contact takes the registrant) and only the registrant is read back from the order, so the plugin cannot tell whether the roles already hold the wanted contacts. The vendor call is idempotent for the same contact ids. |
| `GetDnsRecordsAsync`, `AddDnsRecordAsync`, `UpdateDnsRecordAsync`, `DeleteDnsRecordAsync` | A, AAAA, CNAME, MX, TXT and NS records, found by type, host and value. An update of the time to live or the priority alone is made in place with the registrar's `update-<type>-record` call ([documented](https://manage.resellerclub.com/kb/answer/1098)) and is skipped when the record already has them. Any other update adds the new record before it removes the old one, so a lost answer leaves a state the retry can finish. |
| `TestConnectionAsync` | Counts the account's domains with a page of 10 rows, the fewest the [order search](https://manage.resellerclub.com/kb/answer/771) accepts (it takes 10 to 500), and reads the total (`recsindb`) as the number of domains. Never throws for an unreachable registrar. |
| `CancelTransferAsync` | Cancels an incoming transfer that still awaits approval with `domains/cancel-transfer.json` ([documented](https://manage.resellerclub.com/kb/answer/759)). A domain the registrar has finished is no transfer to cancel and is refused with `TransferNotAllowed` without a call. A repeat is `AlreadyApplied` when the order is still listed as `Deleted` or `Archived`, see "Cancelling a transfer" below. |
| `GetTldPricingAsync` | Reads what the registrar charges the reseller: the cost price list ([documented](https://manage.resellerclub.com/kb/answer/1029)) is keyed by product key, the product list ([documented](https://manage.resellerclub.com/kb/answer/833)) says which top level domains each product key covers, and the reseller details ([documented](https://manage.resellerclub.com/kb/answer/809)) give the accounting currency. A top level domain listed under two product keys throws (`DuplicateTld`), as does a product with domain prices and no `tldlist` (`MissingTldList`) and a price list in which nothing is priced (`EmptyPriceList`). |

A domain the account does not hold, or whose order id differs from the host's reference, is `NotFound`.

### Order statuses

The details answer documents six current statuses ([answer 1755](https://manage.resellerclub.com/kb/answer/1755)). The
plugin gives each one an explicit outcome and throws only for a status that is not in that list:

| Status | Outcome for a read or a change |
|---|---|
| `Active` | The domain is registered and in service. |
| `InActive` | The order is not finished, as a transfer in is until the other registrar lets go: `RequiresPolling`. |
| `Suspended` | The order exists but cannot be used or changed: refused as `Other`, nothing is sent. |
| `Pending Delete Restorable` | The domain waits in the redemption period and cannot be changed: refused as `Other`, nothing is sent. |
| `Deleted`, `Archived` | The account no longer holds the domain: `NotFound`. Registering the same name goes on as for a free name. |

`RegistrarRefusalReason` has no value for a suspended or a deleted order, so `Other` is the honest refusal.

### Cancelling a transfer

The documentation of `domains/cancel-transfer.json` says what the call does and answers `Success`, and nothing about the
order afterwards. The SDK contract wants a repeated cancel to answer `Succeeded` or `AlreadyApplied`, so the plugin
handles both possibilities and does not claim to know which one the vendor does:

- The order stays in the lists as `Deleted` or `Archived`: the first cancel is `Succeeded` and a repeat is `AlreadyApplied`
  without a call. This is the case the SDK contract test `AssertCancelTransferIsIdempotentAsync` exercises in this
  repository, against a fake that is built that way as an assumption, not as a fact about the vendor.
- The vendor removes the order: a repeat finds no domain and the host receives `NotFound`. A cancelled transfer and a
  transfer that never existed cannot then be told apart, and answering success for an order the account does not hold
  would hide a wrong reference, so the plugin does not. A host that gets `NotFound` after a lost answer to its own cancel
  should treat the transfer as gone. Which case the vendor implements is an item of the sandbox list below.

### Left out, on purpose

- **Optional interfaces** are not implemented, and the manifest does not list their capabilities:
  - `IRegistrarDnsManagementPlugin`: the API documents a call that activates DNS hosting
    ([`dns/activate.json`](https://manage.resellerclub.com/kb/answer/830)) and none that switches it off, so a switch that works
    one way only would be a half truth.
  - `IRegistrarWhoisPlugin`: the Domain Names section of the API reference ([index](https://manage.resellerclub.com/kb/answer/751))
    lists no WHOIS lookup. The registrant the registrar holds is read through `GetContactAsync`.
  - `IRegistrarEmailForwardingPlugin`: the API does have forwarding calls
    ([`mail/user/add-forward-only-account.json`](https://manage.resellerclub.com/kb/answer/1038), which takes the order id of a
    domain registration), but they need the e-mail service of the order, and the knowledge base marks part of the mail calls as
    deprecated in favour of a separate mail panel ([notice](https://manage.resellerclub.com/kb/answer/1053)). The calls that
    switch the service on and off and that list, change and remove a rule are not verified, so the plugin does not offer
    forwarding rather than answer something made up. This is a choice, not a missing API.
- **SRV records** are refused (`DnsRecordInvalid`): the host's record has a priority but no weight or port.
- **Not done in this release, and why.**
  - Needs the SDK (tracked in innovayse/hostpanel-sdk#95): a single sign on link
    (`customers/generate-login-token.json`), a domain state read, hosting, e-mail and SSL products, and a shared domain name type. The duplicate domain name
    parser (`Domain/ResellerClubDomainName.cs`) stays until the SDK has the shared one.
  - Needs behaviour only a test account shows: `domains/purchase-privacy.json` (the details answer has no member that
    says whether the privacy service was ever bought, so a call could not tell "switch on" from "buy"), `dns/activate.json`
    (what a repeat answers is not documented, and a guess would break every DNS call), the DNS management switch (there
    is no call that switches it off), domain forwarding, name suggestions, premium names, `validate-transfer`,
    `resend-rfa` and the reseller balance read. Each needs its answers confirmed in the sandbox first.
  - Refusals for an unsupported top level domain, a too low balance and a wrong authorization code are **not mapped, and
    cannot be without inventing a wording.** ResellerClub states no error code, and the knowledge base pages that would quote
    the sentences (`https://manage.resellerclub.com/kb/answer/753`, `/kb/node/627`, the register and transfer pages) answer
    HTTP 403 to an anonymous reader, and no public source quotes them. The register page documents a too low balance not as
    an error but as an order that "will remain pending" (with the pay-invoice option), so there is nothing to map for it.
    `RegistrarRefusalReason.TldNotSupported`, `InsufficientFunds` and `EppCodeInvalid` exist in the SDK, so once the exact
    whole sentences are confirmed on a test account, adding each to `ResellerClubRefusals` with its test is all it takes.
    Until then they are answered as a refusal with `RegistrarRefusalReason.Other` (see "Failure rules"): the operation
    returns a result and does not throw, and no reason is read out of a guessed or partial sentence, because that could
    misread an echo of what the caller sent.
  - SDK 3.11.0 interfaces left out until their answers are confirmed: child nameservers (the order's current list of child nameservers cannot be read, so a repeat could not be told from a new request), domain restore (a restore is charged, takes days at the vendor and shows no documented in progress state, so a repeat could be charged twice), the domain list (the member names of the expiry and the status in a search row are not confirmed), name suggestions and the balance read (the documented balance call is for a sub reseller, not for the account itself). DNSSEC and CAA records are not offered because no call is documented.
  - The license stays as the owner set it.
- The plugin does no money arithmetic: prices and balances are the registrar's.

### Failure rules

- ResellerClub states no error code. A failure is `status` equal to `ERROR` with a sentence, and the sentence can echo what the
  caller sent, so a word found inside it proves nothing. A refusal is therefore answered only when the whole sentence equals a
  sentence the vendor documents (today the one for an address that is not on the IP whitelist, quoted on the
  [access and authentication page](https://manage.resellerclub.com/kb/answer/753)), ignoring case and a final full stop. The
  sentences live in `Infrastructure/ResellerClubRefusals.cs`.
- The same page says that an error comes as **HTTP 500 with a message**. The body of a 5xx answer is therefore read (within
  the byte limit below) and its sentence classified like any other, whatever the HTTP status. An error reply is the vendor's
  documented statement that the call was rejected and nothing was done, so it is always a refusal: a known sentence names its
  reason, and any other sentence is `RegistrarRefusalReason.Other` (logged as a warning without the sentence). A 5xx without
  an error reply is an outage (`ServerError`).
- Everything else that leaves the outcome unknown throws a `ResellerClubApiException` that carries a typed
  `ResellerClubApiFault` (never the registrar's text, and never an inner exception): `RateLimited` (HTTP 429), `ServerError`,
  `NotJson`, `UnexpectedStatus`, `TooLarge`, `Timeout`, `Transport`, `ForeignHost`, and the faults of an
  answer that lacks what the plugin needs (`MissingId`, `StateNotReported`, `RenewalNotVisible` and so on). The host retries,
  which is safe because every operation is idempotent. A balance that is too low, a wrong authorization code and a top level
  domain the registrar does not sell are not in this list: they come as error replies and are refusals with `Other`.
- **Size.** Only the headers are awaited first. An answer that declares more than 16 MiB (`ResellerClubSender.MaxBodyBytes`,
  far above the cost price list) is refused before its body is read, and a body of unknown length is cut off when the bytes
  that arrive pass the limit: `TooLarge`.
- **Address.** The address the answer finally came from (after any redirect) must have the scheme, host and port of the
  saved address, which is checked as an https address on one of the two vendor hosts exactly, before the body is read;
  otherwise `ForeignHost`.
- **Time.** The headers of an answer have 60 seconds and so has its body, measured on a `TimeProvider` (the public
  constructor uses the system clock, an internal one takes the clock so the tests drive it): `Timeout`. A cancellation the
  caller asked for stays a cancellation. A failed or broken connection (`HttpRequestException`, `IOException`) is
  `Transport`, without the original exception, whose text can hold an address.
- HTTP 401 and 403 are `AccessDenied`. An account without its id or key refuses with `AccessDenied` and sends nothing.
- The API key, the reseller id, authorization codes and contact details are never in a log line, an exception message, a result
  `ToString` or an address. A change is a form `POST`, so its credentials travel in the body; a read is a `GET`, so its address holds them and the address is never logged or shown.

## Settings

| Key | Type | Required | Meaning |
|---|---|---|---|
| `reseller_id` | text | yes | The reseller id, sent as `auth-userid`. |
| `api_key` | secret | yes | The API key of the same account. Stored encrypted by the host and never logged. |
| `api_url` | url | no | An alternative API address. It must be an https address on `httpapi.com` or `test.httpapi.com`, without a port, credentials, query or fragment; any other address makes the account unusable and nothing is sent, so the API key never reaches another host. Empty uses `https://httpapi.com/api/`, or `https://test.httpapi.com/api/` in test mode. |
| `test_mode` | boolean | no | Uses the test API, which has its own reseller account and moves no money. Off by default, like the other registrar plugins: a live account is the normal install, and the admin turns it on for a test account. |

ResellerClub only accepts calls from addresses on the API IP whitelist of the reseller account: add the address of the server
that runs Hostpanel, or every call is refused.

The host builds the `RegistrarConnection` from the saved settings by the `connectionRole` each setting declares in
`plugin.json` (SDK 3.19.0): `reseller_id` is the `accountName`, `api_key` the `apiKey`, `api_url` the `apiUrl` and
`test_mode` the `testMode`. The plugin only reads the connection.

## Install

1. Download the signed ZIP from the plugin marketplace and check it against the `.sha256` file.
2. Add the public key of the release to the host (`PluginSigning__OperatorKeys__0__KeyId` and
   `PluginSigning__OperatorKeys__0__PublicKey`).
3. In Hostpanel open Settings, Plugin Manager, Install Plugin and upload the ZIP. Restart from the banner.
4. Open Integrations, the ResellerClub card, enter the reseller id and key and save. Test mode is off by default: switch it on
   only with test credentials. Then enable the plugin.

## Development

```bash
dotnet restore Innovayse.Hostpanel.Plugins.ResellerClub.sln
dotnet build Innovayse.Hostpanel.Plugins.ResellerClub.sln -c Release
dotnet test Innovayse.Hostpanel.Plugins.ResellerClub.sln -c Release
```

The tests run against a fake registrar behind a fake `IPanelTransport`: a handler that keeps the state of a few domains,
customers, contacts, DNS zones and a balance, and refuses what the real API is assumed to refuse. They use the SDK's own
`RegistrarContract` checks for idempotency, reads, unknown domains, the connection test and hidden secrets. No test reaches
the network.

Layout:

```
src/Innovayse.Hostpanel.Plugins.ResellerClub/
  Domain/            result types, domain names, phones, contacts, DNS record rules, the typed faults
                     (ResellerClubApiException, ResellerClubApiFault)
  Application/       ResellerClubRegistrarPlugin (the entry point, which only composes and delegates), the operation
                     classes (ResellerClubOrderOperations, ResellerClubDomainOperations, ResellerClubDnsOperations,
                     ResellerClubAccountOperations), ResellerClubDomainLoader and ResellerClubOutcomes (what they
                     share), Interfaces/IResellerClubApi (the port)
  Infrastructure/    ResellerClubApiClient and the sender, mappers and readers, the refusal sentences, Configuration/ (paths,
                     fields, endpoint), Json/
  plugin.json        the manifest shipped in the package
  assets/icon.png    the plugin icon named by "icon" in plugin.json (the official square app icon, a 512 by 512 PNG)
screenshots/         the cover and the screenshots the marketplace shows (WebP, 1600 by 1000), shipped in the package
design/              the editable SVG sources of every image in screenshots/ (not packaged)
tests/Innovayse.Hostpanel.Plugins.ResellerClub.Tests/   mirrors src/, plus Architecture/ and Support/
rules/               the house rules for this repository (start with rules/README.md)
.github/workflows/   ci.yml, release.yml
```

See `CONTRIBUTING.md` and `rules/`.

## Signing and release

Releases follow `rules/plugin.md`: raise `<Version>` in the project file and `version` in `plugin.json`, add a `CHANGELOG.md`
section `## [X.Y.Z]`, merge to `main` once `ci.yml` is green, then push the tag `vX.Y.Z`. `release.yml` builds, tests, waits
for a reviewer on the protected `release` environment, signs the package with the environment secrets and publishes it.
The plugin id `resellerclub` must exist under the official publisher before the first upload. The package holds the
assembly, `plugin.json`, `CHANGELOG.md`, `assets/icon.png` and the `screenshots/` images.

## Brand assets

The plugin icon `assets/icon.png` is the official ResellerClub favicon (the dark pixel mark from ResellerClub's own website),
unaltered apart from being centred on a white rounded-square tile so that it stays visible on dark backgrounds. The cover and
screenshots in `screenshots/` (their sources are in `design/`) show the official ResellerClub logo
(`https://www.resellerclub.com/wp-content/uploads/2026/07/resellerclub-logo-2.png`, a 360 by 80 PNG) unaltered. It is a trademark of its owner. It identifies the service this plugin connects to and implies no endorsement; the
plugin is not made, endorsed or sponsored by ResellerClub. The vendor publishes its marks only as raster images and no vector
file, so the icon is a PNG and is never traced or redrawn.

## Assumptions to verify in the sandbox

The behaviour below follows ResellerClub's HTTP API as the plugin's author understands it and has been tested only against
the fake registrar in this repository. Confirm each point with the test API before going live. The list was read again in November 2026 and nothing on it could be confirmed or refuted without a test account, because the knowledge base pages that hold the exact wording are behind a login: every item below is still open. Every call path and field name
is written once, in `Infrastructure/Configuration/ResellerClubPaths.cs` and `ResellerClubFields.cs`.

- **Reads are `GET`, changes are `POST` (release gate closed).** The documented HTTP API (the
  [access and authentication page](https://manage.resellerclub.com/kb/answer/753); its details calls list "HTTP Method GET")
  takes reads (searches, details, availability, pricing, default nameservers) as `GET` and changes (register, transfer, renew,
  modify, add, delete) as `POST`. The plugin follows it: a read sends `auth-userid`, `api-key` and its fields in the query
  string, a change sends them in the form body. Because a read address holds the API key, the plugin passes it to the HTTP
  stack and nowhere else: it never reaches a log line, an exception message, a result or a printed record (covered by
  `ResellerClubSenderTests`). The one remaining caveat is outside the plugin: the vendor's own access logs and any proxy you
  put between the host and ResellerClub will see the query string of reads.
- A failure is JSON with `status` equal to `ERROR` (any case) and the sentence in `message` or `error`, with HTTP 500
  ([documented](https://manage.resellerclub.com/kb/answer/753)); the plugin also accepts it with HTTP 200. Only the whole
  sentences of `ResellerClubRefusals` are refusals; the sandbox may show more that can be added there with their exact wording.
- `domains/search.json` accepts `domain-name` (a partial match), `no-of-records` and `page-no`, and answers `recsindb` plus
  numbered rows with `entity.description` and `orders.orderid`. `customers/search.json` accepts `username` and answers rows
  with `customer.username` and `customer.customerid`. `dns/manage/search-records.json` accepts `domain-name` and `type` and
  answers rows with `host`, `value`, `timetolive` and `priority`.
- `domains/available.json` accepts the first label as `domain-name` and the rest as `tlds`, and answers an object keyed by the
  full name whose `status` is `available`, `regthroughus` or `regthroughothers` ([documented](https://manage.resellerclub.com/kb/answer/764)).
  How a top level domain that is not sold is answered is not known, so the plugin throws for it. The page also documents
  `unknown` (the registry connection is not available) and that availability can come back as `unknown` for more than 5 names of a
  Donuts group or 15 strings of `.CA` in one call; the plugin asks for one name, and an `unknown` status throws
  (`UnknownAvailability`), so the host checks again later.
- **Availability host.** The only address the page gives for this call is `https://domaincheck.httpapi.com/api/domains/available.json`,
  as an example of the test URL. It does not say that the call must use that host, so the plugin sends it to the plain API host
  like every other call and does not allow a third host: the API key only ever goes to `httpapi.com` and `test.httpapi.com`.
  Confirm in the sandbox that the plain host answers it. If the vendor requires the `domaincheck` host, add it to the host list
  of `ResellerClubEndpoint` (the same rule judges the address of every answer) and to `ResellerClubPaths` in one change.
- `domains/details.json` with `options=All` answers `orderid`, `domainname`, `currentstatus` (`Active` or `InActive`),
  `endtime` (Unix seconds), `recurring` (auto renew), `isprivacyprotected`, `orderstatus` (a list holding `transferlock` when
  locked), `customerid`, `domsecret` (the authorization code), `ns1`, `ns2` and so on, and a `registrantcontact` object with
  `name`, `company`, `emailaddr`, `address1`, `address2`, `city`, `state`, `country`, `zip`, `telnocc` and `telno`.
- An incoming transfer shows as an order whose `currentstatus` is `InActive` until it completes, and has no `endtime` yet.
- `customers/signup.json`, `contacts/add.json` answer the new id as a bare number. `domains/register.json` and
  `domains/transfer.json` answer the order id as `entityid`. `domains/customer-default-ns.json` answers `ns1`, `ns2`.
- `domains/renew.json` takes the current expiry as `exp-date` and refuses a mismatch, and requires `auto-renew`
  ([documented](https://manage.resellerclub.com/kb/answer/746)), which the plugin sends unchanged from the order it just read;
  `invoice-option=NoInvoice` pays from the reseller balance.
- The paths `domains/modify-ns.json`, `enable-theft-protection.json`, `disable-theft-protection.json`,
  `modify-privacy-protection.json` (needs `protect-privacy` and `reason`), `modify-auto-renewal-status.json`
  (`auto-renew`), `modify-contact.json` (the four contact ids) and `dns/manage/add-<type>-record.json`,
  `delete-<type>-record.json` with `ipv4`, `ipv6`, `cname`, `mx`, `txt`, `ns` are as written.
- A customer is identified by an e-mail address, and the company field of a private person accepts `Not Applicable`.
- `contacts/search.json` ([documented](https://manage.resellerclub.com/kb/answer/793)) accepts `customer-id`, `email`, `type`,
  `status`, `no-of-records` and `page-no`, and answers rows with `entity.entityid`, `contact.name`, `contact.company`,
  `contact.emailaddr`, `contact.address1`, `contact.address2`, `contact.city`, `contact.state`, `contact.country`, `contact.zip`,
  `contact.telnocc` and `contact.telno`. A contact with the same details is reused instead of stored again.
- `domains/cancel-transfer.json` ([documented](https://manage.resellerclub.com/kb/answer/759)) takes `order-id`. What the order
  is afterwards is not documented: listed as `Deleted` or `Archived` (a repeat is `AlreadyApplied`) or removed (a repeat is
  `NotFound`). Confirm which, see "Cancelling a transfer".
- `dns/manage/update-<type>-record.json` ([documented](https://manage.resellerclub.com/kb/answer/1098)) takes `domain-name`, `host`,
  `current-value`, `new-value`, `ttl` and, for MX, `priority`, and accepts the same value as `current-value` and `new-value`.
- `products/reseller-cost-price.json` ([documented](https://manage.resellerclub.com/kb/answer/1029)) answers
  `<product key>` then `addnewdomain`, `addtransferdomain` or `renewdomain` then the number of years then the price, in the
  accounting currency of `resellers/details.json` (`accountingcurrencysymbol`). `products/details.json` answers a `tldlist` array
  for each domain product; the knowledge base does not state that member, it is the one assumption of the price list.
- Contacts the host stores in the registry form `+cc.number` (as `+1.5550100`) are the only phone numbers the plugin sends; a
  number in any other form is refused as `ContactInvalid` instead of being split by guesswork.
- `domains/search.json` takes `no-of-records` from 10 to 500 ([documented](https://manage.resellerclub.com/kb/answer/771)); the
  plugin uses 50 for a page and 10 for the count. Whether the customer, contact and DNS searches have the same range is not
  documented; their page of 50 is within it.
- The `currentstatus` of a details answer is one of `InActive`, `Active`, `Suspended`, `Pending Delete Restorable`, `Deleted`
  or `Archived` ([documented](https://manage.resellerclub.com/kb/answer/1755)); see "Order statuses".
- WHOIS privacy can be switched on only for a domain that already has the privacy service; otherwise the registrar's answer is
  an error the plugin does not recognise and it throws.
- Each registration or contact change that is repeated after a lost answer finds the earlier result first, and a contact stored
  before a failed registration call is found again by its details instead of being stored a second time.

## Known limitations

- **Extended attributes are refused.** SDK 3.11.0 lets the host send the registry specific attributes of a top level domain (`ExtendedAttributes`) with a registration, a transfer and a contact change. The plugin does not send them, because the vendor's per top level domain attributes are not confirmed. An order or a contact change that carries any is therefore refused as `Other` before a customer or a contact is stored or anything is bought, and never carried out without them. The SDK has no more specific refusal reason. The `Agreement` of a registration is ignored, because the plugin knows of no field for it in the registration call.
- **Role contacts are not read back.** The details answer is read for the registrant only. A contact change is always sent, and a repeat of it is answered as done again instead of as applied already.
- **Contact roles.** The plugin points the registrant, administrative, technical and billing roles at the contacts the host sent, or at one stored contact when it sent none. For
  some top level domains the [registration call](https://manage.resellerclub.com/kb/answer/752) wants `-1` instead of a contact
  for a role: administrative for `.EU`, `.RU`, `.UK`; technical for `.EU`, `.FR`, `.RU`, `.UK`; billing for `.BERLIN`, `.CA`,
  `.EU`, `.FR`, `.NL`, `.NZ`, `.RU`, `.UK`, `.LONDON`. The plugin does not send `-1`, so a registration of these top level
  domains (and a contact change on them) is expected to be refused by the vendor in a sentence the plugin does not know and
  therefore throws; the host retries for ever instead of being told a reason. Handling it needs a table of the top level
  domains per role, kept in step with the vendor's list, which is a separate change. Until then do not sell these top level
  domains through this plugin.
- **Authorization code.** A transfer with an empty code is refused as `EppCodeInvalid` before any call. The vendor is more
  lenient: the code is [optional](https://manage.resellerclub.com/kb/answer/758) and can be given later by the administrative
  contact, and it is required at order time only for `.AU`, `.CA`, `.DE`, `.EU` and `.NZ`. The plugin always wants a code, so a
  transfer started without one for another top level domain is not possible through it.

## Security

- The API key is a `Secret` setting, kept out of logs, exception messages, `ToString` and addresses, and it is sent only to
  `httpapi.com` and `test.httpapi.com` over https.
- Responses from the registrar are never copied into errors: a failure carries the call path, the HTTP status and the kind of fault only.
- Report vulnerabilities privately to Innovayse; do not open a public issue with credentials in it.
