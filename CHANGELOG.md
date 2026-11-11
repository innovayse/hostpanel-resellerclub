# Changelog

All notable changes to this plugin are documented in this file.

## [1.0.0]

### Added

- ResellerClub registrar plugin built against `Hostpanel.Sdk` 3.6.0, manifest version 2, capability `registrarOperations`.
- Availability, registration, incoming transfer, renewal, the check on a pending order, nameservers, registrar lock, WHOIS privacy, automatic renewal, the authorization code, the registrant contact, DNS records (A, AAAA, CNAME, MX, TXT, NS), preparation of an outgoing transfer and the connection test.
- Every change reads the registrar first, so a repeat after a lost answer is `AlreadyApplied`; a renewal is guarded by the registrar's own expiry.
- Cancelling an incoming transfer, the cost price list per top level domain and the change of a DNS record's time to live or priority in place, with the vendor's documented calls. The e-mail forwarding, WHOIS and DNS management interfaces are not implemented. See the README.
- A refusal is answered only for a whole sentence the vendor documents; every other error sentence throws a `ResellerClubApiException` with a typed fault. The saved API address must be an https address on a ResellerClub host. Test mode is on by default.
- Typed settings: reseller id, API key (secret), optional API address, test mode, with English, Russian and Armenian texts.
- Marketplace listing: a cover and three screenshots at 1600 by 1000, with their editable sources in `design/`. They show the official ResellerClub logo unaltered. The same logo is the plugin icon, `assets/icon.png`, because the vendor publishes it only as a PNG (see the README).
