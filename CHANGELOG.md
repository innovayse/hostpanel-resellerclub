# Changelog

All notable changes to this plugin are documented in this file.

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
