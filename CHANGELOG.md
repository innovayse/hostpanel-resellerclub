# Changelog

All notable changes to this plugin are documented in this file.

## [1.0.0]

### Added

- ResellerClub registrar plugin built against `Hostpanel.Sdk` 3.6.0, manifest version 2, capability `registrarOperations`.
- Availability, registration, incoming transfer, renewal, the check on a pending order, nameservers, registrar lock, WHOIS privacy, automatic renewal, the authorization code, the registrant contact, DNS records (A, AAAA, CNAME, MX, TXT, NS), preparation of an outgoing transfer and the connection test.
- Every change reads the registrar first, so a repeat after a lost answer is `AlreadyApplied`; a renewal is guarded by the registrar's own expiry.
- `CancelTransferAsync` and `GetTldPricingAsync` answer `NotSupported`; the e-mail forwarding, WHOIS and DNS management interfaces are not implemented. See the README.
- Typed settings: reseller id, API key (secret), optional API address, test mode, with English, Russian and Armenian texts.
- Marketplace listing: a cover and three screenshots at 1600 by 1000, with their editable sources in `design/`. They show the official ResellerClub logo unaltered. The same logo is the plugin icon, `assets/icon.png`, because the vendor publishes it only as a PNG (see the README).
