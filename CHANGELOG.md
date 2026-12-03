# Changelog

All notable changes to this plugin are documented in this file.

## [Unreleased]

## [1.4.0]

### Changed

- Built on `Hostpanel.Sdk` 3.19.0; `minHostVersion` is 0.12.0, the first host release that ships it.
- Reads (searches, details, availability, default nameservers, pricing) are now sent as `GET` with the credentials and fields in the query string, as ResellerClub's documented HTTP API requires; changes stay `POST` with a form body. The address of a read is never logged, shown in an exception or put in a result. The README release gate for reads sent as `POST` is closed.
- An error reply (`status` `ERROR`) whose sentence is not one the plugin knows is now a refusal with `RegistrarRefusalReason.Other` instead of a `ResellerClubApiException`, so an unsupported top level domain, a too low balance and a wrong authorization code return a result instead of throwing and being retried for ever. The sentence is still never read for a word, logged or passed on. `ResellerClubApiFault.UnrecognisedError` is removed (hostpanel#859).

## [1.3.2]

### Fixed

- `minHostVersion` is now 0.10.0, the first host release that ships `Hostpanel.Sdk` 3.11.0 or newer. The marketplace refused 1.3.1 because 0.8.0 is lower than that, so an older host would have been offered a package it cannot load.

## [1.3.1]

### Changed

- The listing icon is now the brand's official square app icon instead of a wide wordmark, so it stays readable at small sizes and on dark backgrounds.

## [1.3.0]

### Added

- Role contacts. A registration, a transfer and a contact change now send the administrative, technical and billing contacts the host gives, each found or stored once for the customer. A role equal to the registrant shares its contact, and a role with no contact takes the registrant, so a plain order still stores one contact and uses its id four times. A role contact that cannot be stored is refused as `ContactInvalid` before anything is stored or bought.
- The availability answer carries a reason: `Registered` for a name that is taken, here or at another registrar, and `InvalidName` for a text that is not a domain name.

### Changed

- A registration, a transfer or a contact change that carries extended attributes is refused as `Other` before a customer or a contact is stored or anything is bought, because the plugin does not send them. The plugin never carries such an order out without them. The `Agreement` of a registration is ignored.
- A contact change is always sent. It replaces every role (a role with no contact takes the registrant) and only the registrant is read back from the order, so the plugin cannot tell whether the four roles already hold the wanted contacts; the vendor call is idempotent for the same contact ids. It is never answered as applied already.
- `minHostVersion` is 0.8.0, the first host release that ships `Hostpanel.Sdk` 3.11.0. The manifest version and the project version are 1.3.0.
- Child nameservers, domain restore, the domain list, name suggestions and the balance read are not offered yet. The README says why each one waits.

## [1.2.0]

### Changed

- The plugin is built on `Hostpanel.Sdk` 3.11.0, pinned to exactly that version. The settings in `plugin.json` now declare their `connectionRole`: `reseller_id` is the account name, `api_key` the API key, `api_url` the API address and `test_mode` the test mode, so the host builds the connection from the saved settings by role and not by the name of the setting. A test pins the roles. `minHostVersion` is unchanged: the roles only add information, so the plugin keeps loading on every host it loaded on before.

## [1.1.0]

### Changed

- The reseller id setting is declared as `reseller_id`, the key the host already stores for ResellerClub (it was `account_name`), so an id an operator saved in the host carries over. The plugin id and the `api_key` key are unchanged.
- The 1,099 line registrar class is split the way the other registrar plugins are. `ResellerClubRegistrarPlugin` is now a thin entry point that only composes and delegates, and the work lives in `ResellerClubOrderOperations`, `ResellerClubDomainOperations`, `ResellerClubDnsOperations` and `ResellerClubAccountOperations`, which share `ResellerClubDomainLoader` and `ResellerClubOutcomes`. The class was renamed from `ResellerClubRegistrar`, so `entryPoint` in `plugin.json` names the new class. Apart from the `test_mode` default described below, behaviour is unchanged.
- The typed faults (`ResellerClubApiException`, `ResellerClubApiFault`) moved from Infrastructure to Domain, so Application can raise a fault without reaching into Infrastructure, as the layer test requires. The call paths stay in Infrastructure, in `Configuration/ResellerClubPaths.cs`, and a fault that Application raises about an answer already read names no path.
- The `test_mode` setting is off by default, like the other registrar plugins, and the setting text says to switch it on only with test credentials. An operator who installs the plugin for a test account switches it on.
- Adopts `Hostpanel.Sdk` 3.10.0, pinned to `[3.10.0]`, and `minHostVersion` is 0.7.1, the first host release built on it. The plugin uses nothing that is new after 3.7.0.
- The class remarks and the README now say the same about e-mail forwarding: the API has forwarding calls, but they are not verified, so leaving them out is a choice and not a missing API.

### Added

- Tests for the contact mapper, the DNS mapper, the domain reader, the sender, the passwords, the JSON view and the reply reader, which had none of their own, and for how the status of a held order decides what an operation may do.
- The README lists what is not done and why: what needs a change of the SDK, what needs behaviour that only a test account shows, and the refusal sentences that are still unknown.

## [1.0.1]

### Changed

- Adopts `Hostpanel.Sdk` 3.7.0, pinned to `[3.7.0]`.
- The mask of the phone number and of the authorization code is `SecretMask.Text` of the SDK, and the two private constants are gone.
- The sender works through `PluginHttp`: the send with a deadline, the bounded read of the body and the check of the final address are the SDK's, and `ResellerClubBodyReader` and the hand-written deadline, fault wrapping and host check are deleted. A refused or dropped connection, a TLS error and a deadline arrive as a `PluginHttpException`, which is mapped to the plugin's own typed fault in one place. The 60 second deadline now applies to the headers and again to the body. The final address must have the scheme, host and port of the saved address.
- The tests check with `PluginHttpContract` that the client of the transport does not follow a redirect, and the test of the deleted bounded read is removed.

## [1.0.0]

### Added

- ResellerClub registrar plugin built against `Hostpanel.Sdk` 3.6.0, manifest version 2, capability `registrarOperations`.
- Availability, registration, incoming transfer, renewal, the check on a pending order, nameservers, registrar lock, WHOIS privacy, automatic renewal, the authorization code, the registrant contact, DNS records (A, AAAA, CNAME, MX, TXT, NS), preparation of an outgoing transfer and the connection test.
- Every change reads the registrar first, so a repeat after a lost answer is `AlreadyApplied`; a renewal is guarded by the registrar's own expiry.
- Cancelling an incoming transfer, the cost price list per top level domain and the change of a DNS record's time to live or priority in place, with the vendor's documented calls. The e-mail forwarding, WHOIS and DNS management interfaces are not implemented. See the README.
- A refusal is answered only for a whole sentence the vendor documents; every other error sentence throws a `ResellerClubApiException` with a typed fault. The saved API address must be an https address on a ResellerClub host. Test mode is on by default.
- A failed call comes as HTTP 500 with a sentence, so the body of a 5xx answer is read and classified like any other. The plugin sets a 60 second deadline on an injected clock, reads at most 16 MiB of an answer, refuses an answer that did not come from a ResellerClub address, and reports a broken connection, a timeout, a throttled call and a server error as separate typed faults.
- Every documented order status has an explicit outcome (suspended and pending delete restorable are refused as other, deleted and archived are not found), a renewal sends the order's own automatic renewal setting, and the connection test counts with the 10 rows the order search accepts at least.
- The README lists what is a known limitation (the `-1` contact roles of some top level domains, the stricter authorization code rule) and the release gate for reads sent as `POST`.
- Typed settings: reseller id, API key (secret), optional API address, test mode, with English, Russian and Armenian texts.
- Marketplace listing: a cover and three screenshots at 1600 by 1000, with their editable sources in `design/`. They show the official ResellerClub logo unaltered. The same logo is the plugin icon, `assets/icon.png`, because the vendor publishes it only as a PNG (see the README).
