# Hostpanel ResellerClub plugin

[Hostpanel](https://github.com/innovayse/hostpanel) |
[Documentation](https://hostpanel.innovayse.com/docs/) |
[Discord](https://discord.gg/NfqTkyTgD)

A domain registrar plugin for [Hostpanel](https://github.com/innovayse/hostpanel), published by Innovayse. It lets the host
sell and manage domains through one ResellerClub reseller account. It is an external plugin: a separate .NET class library that
references only the published `Hostpanel.Sdk` package.

- Plugin id: `resellerclub`, type `Registrar`, manifest version 2, capability `registrarOperations`.
- SDK: `Hostpanel.Sdk` **3.6.0** (the first release with the registrar contract), pinned in `Directory.Packages.props`.
- Target: `net8.0`.
- License: proprietary, all rights reserved by Innovayse (see `LICENSE`).

## What it does

The plugin implements `IRegistrarOperationsPlugin`. The reference the host keeps for a domain is its ResellerClub order id.
Every change reads what the registrar holds first and acts only when the wanted state is not already there, so a repeat after
a lost answer ends in the same state.

| Host operation | What the plugin does |
|---|---|
| `CheckAvailabilityAsync` | Availability of the name; a top level domain the registrar does not sell is refused. |
| `RegisterAsync` | Finds the domain among the account's orders first (found: `AlreadyApplied` with the same order id). Otherwise finds or creates the customer of the registrant's e-mail address, stores the contact, and registers, paid from the reseller balance (`NoInvoice`). Without nameservers the customer's default ones are used. |
| `TransferAsync` | Same lookup, then starts the transfer with the authorization code. The order answers `RequiresPolling` until the registrar finishes it. |
| `RenewAsync` | Reads the registrar's expiry. When it is already at or past the host's expiry plus the years the answer is `AlreadyApplied`. Otherwise the registrar's own expiry is sent as `exp-date`, which the registrar checks, and the expiry is read again to prove it moved. |
| `CheckDomainActiveAsync` | Reads the order: `Active` finishes it, `InActive` keeps it pending, any other status is unknown and throws. |
| `SetNameserversAsync` | Compares with the current list (case and a trailing dot ignored) and changes only when different. |
| `SetAutoRenewAsync`, `SetWhoisPrivacyAsync`, `SetRegistrarLockAsync` | Read the state, change only when different. A state the registrar does not report throws. |
| `InitiateOutgoingTransferAsync` | Unlocks the domain (the same call as switching the lock off). |
| `GetEppCodeAsync` | Reads the authorization code; none to reveal answers `NotSupported`. |
| `GetContactAsync`, `SetContactAsync` | Reads the registrant; a change stores a new contact and points the four roles at it, unless the registrar already holds the same details. |
| `GetDnsRecordsAsync`, `AddDnsRecordAsync`, `UpdateDnsRecordAsync`, `DeleteDnsRecordAsync` | A, AAAA, CNAME, MX, TXT and NS records, found by type, host and value. An update adds the new record before it removes the old one, so a lost answer leaves a state the retry can finish. |
| `TestConnectionAsync` | Counts the account's domains (the count is the number of domains). Never throws for an unreachable registrar. |
| `CancelTransferAsync`, `GetTldPricingAsync` | `NotSupported`: see "Left out". |

A domain the account does not hold, or whose order id differs from the host's reference, is `NotFound`.

### Left out, on purpose

- **Optional interfaces.** `IRegistrarEmailForwardingPlugin` (ResellerClub has no e-mail forwarding API),
  `IRegistrarWhoisPlugin` (no WHOIS lookup API) and `IRegistrarDnsManagementPlugin` (the registrar can activate DNS hosting
  but has no call that switches it off, so a switch that works one way only would be a half truth) are not implemented, and the
  manifest does not list their capabilities.
- **`CancelTransferAsync`** and **`GetTldPricingAsync`** answer `NotSupported`: no call the plugin can rely on is known for
  cancelling a transfer, and the price list is keyed by product keys that cannot be mapped to top level domains without a guess.
- **SRV records** are refused (`DnsRecordInvalid`): the host's record has a priority but no weight or port. A change of the time
  to live or the priority alone is `NotSupported`, because no in place call is known.
- The plugin does no money arithmetic: prices and balances are the registrar's.

### Failure rules

- A refusal is answered only when the registrar states a clear reason in words the plugin recognises, and only a reason the
  call can answer. The caller's own values (domain, company, contact details, code) are removed from the sentence before it is
  read, so text that merely echoes the input is never a refusal.
- An outage, HTTP 5xx or 429, an answer that is not JSON, and an error sentence the plugin does not recognise all throw. The
  host retries, which is safe because every operation is idempotent.
- HTTP 401 and 403 are `AccessDenied`. An account without its id or key refuses with `AccessDenied` and sends nothing.
- The API key, the reseller id, authorization codes and contact details are never in a log line, an exception message, a result
  `ToString` or an address. Every call is a form `POST`, so the credentials travel in the body.

## Settings

| Key | Type | Required | Meaning |
|---|---|---|---|
| `account_name` | text | yes | The reseller id, sent as `auth-userid`. |
| `api_key` | secret | yes | The API key of the same account. Stored encrypted by the host and never logged. |
| `api_url` | url | no | An alternative API address (https). Empty uses `https://httpapi.com/api/`, or `https://test.httpapi.com/api/` in test mode. |
| `test_mode` | boolean | no | Uses the test API, which has its own reseller account and moves no money. |

ResellerClub only accepts calls from addresses on the API IP whitelist of the reseller account: add the address of the server
that runs Hostpanel, or every call is refused.

The host owns the mapping from these settings to the `RegistrarConnection` the plugin receives; the plugin only reads the
connection.

## Install

1. Download the signed ZIP from the plugin marketplace and check it against the `.sha256` file.
2. Add the public key of the release to the host (`PluginSigning__OperatorKeys__0__KeyId` and
   `PluginSigning__OperatorKeys__0__PublicKey`).
3. In Hostpanel open Settings, Plugin Manager, Install Plugin and upload the ZIP. Restart from the banner.
4. Open Integrations, the ResellerClub card, enter the reseller id and key, switch test mode on first, save and enable.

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
  Domain/            result types, domain names, phones, contacts, DNS record rules, refusal classification
  Application/       ResellerClubRegistrar (the entry point), Interfaces/IResellerClubApi (the port)
  Infrastructure/    ResellerClubApiClient and the sender, mappers, Configuration/ (paths, fields, endpoint), Json/, Exceptions/
  plugin.json        the manifest shipped in the package
  assets/icon.png    the plugin icon named by "icon" in plugin.json (the official logo, a 360 by 80 PNG)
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

The ResellerClub logo is the official one from ResellerClub's own website
(`https://www.resellerclub.com/wp-content/uploads/2026/07/resellerclub-logo-2.png`, a 360 by 80 PNG), used unaltered (colours
and shape) as the plugin icon `assets/icon.png` and in the cover and screenshots in `screenshots/` (their sources are in
`design/`). It is a trademark of its owner. It identifies the service this plugin connects to and implies no endorsement; the
plugin is not made, endorsed or sponsored by ResellerClub. The vendor publishes the logo only as a raster image and no vector
file, so the icon is a PNG and is never traced or redrawn.

## Assumptions to verify in the sandbox

The behaviour below follows ResellerClub's HTTP API as the plugin's author understands it and has been tested only against
the fake registrar in this repository. Confirm each point with the test API before going live. Every call path and field name
is written once, in `Infrastructure/Configuration/ResellerClubPaths.cs` and `ResellerClubFields.cs`.

- Every call, reads included, is accepted as a form `POST` with `auth-userid` and `api-key` in the body (so the key is never in
  an address), and answers JSON.
- A failure is JSON with `status` equal to `ERROR` (any case) and the sentence in `message` or `error`, usually with HTTP 200.
  Sentences are classified by the English words in `ResellerClubRefusals`; a sentence that matches none throws.
- `domains/search.json` accepts `domain-name` (a partial match), `no-of-records` and `page-no`, and answers `recsindb` plus
  numbered rows with `entity.description` and `orders.orderid`. `customers/search.json` accepts `username` and answers rows
  with `customer.username` and `customer.customerid`. `dns/manage/search-records.json` accepts `domain-name` and `type` and
  answers rows with `host`, `value`, `timetolive` and `priority`.
- `domains/available.json` accepts the first label as `domain-name` and the rest as `tlds`, and answers an object keyed by the
  full name whose `status` is `available`, `regthroughus` or `regthroughothers`. A top level domain that is not sold is an
  error sentence containing `tld`, `extension` or `not supported`.
- `domains/details.json` with `options=All` answers `orderid`, `domainname`, `currentstatus` (`Active` or `InActive`),
  `endtime` (Unix seconds), `recurring` (auto renew), `isprivacyprotected`, `orderstatus` (a list holding `transferlock` when
  locked), `customerid`, `domsecret` (the authorization code), `ns1`, `ns2` and so on, and a `registrantcontact` object with
  `name`, `company`, `emailaddr`, `address1`, `address2`, `city`, `state`, `country`, `zip`, `telnocc` and `telno`.
- An incoming transfer shows as an order whose `currentstatus` is `InActive` until it completes, and has no `endtime` yet.
- `customers/signup.json`, `contacts/add.json` answer the new id as a bare number. `domains/register.json` and
  `domains/transfer.json` answer the order id as `entityid`. `domains/customer-default-ns.json` answers `ns1`, `ns2`.
- `domains/renew.json` takes the current expiry as `exp-date` and refuses a mismatch; `invoice-option=NoInvoice` pays from the
  reseller balance.
- The paths `domains/modify-ns.json`, `enable-theft-protection.json`, `disable-theft-protection.json`,
  `modify-privacy-protection.json` (needs `protect-privacy` and `reason`), `modify-auto-renewal-status.json`
  (`auto-renew`), `modify-contact.json` (the four contact ids) and `dns/manage/add-<type>-record.json`,
  `delete-<type>-record.json` with `ipv4`, `ipv6`, `cname`, `mx`, `txt`, `ns` are as written.
- A customer is identified by an e-mail address, and the company field of a private person accepts `Not Applicable`.
- Contacts the host stores in the registry form `+cc.number` (as `+1.5550100`) are the only phone numbers the plugin sends; a
  number in any other form is refused as `ContactInvalid` instead of being split by guesswork.
- WHOIS privacy can be switched on only for a domain that already has the privacy service; otherwise the registrar's answer is
  an error the plugin does not recognise and it throws.
- Each registration or contact change that is repeated after a lost answer finds the earlier result first. A contact stored
  before a lost registration answer stays at the registrar unused.

## Security

- The API key is a `Secret` setting, kept out of logs, exception messages, `ToString` and addresses.
- Responses from the registrar are never copied into errors: a failure carries the call path and the HTTP status only.
- Report vulnerabilities privately to Innovayse; do not open a public issue with credentials in it.
