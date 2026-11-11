# The plugin

> **Required:** every member documented, every block braced, every change tested.
> [documentation.md](documentation.md) · [code-style.md](code-style.md) · [testing.md](testing.md)

This repository holds one Hostpanel registrar plugin for the ResellerClub reseller API, published by Innovayse. The plugin
contract is the `Hostpanel.Sdk` NuGet package, pinned to one released version in `Directory.Packages.props`. Move the pin
deliberately, with a `CHANGELOG.md` entry.

## Layout

```
src/Innovayse.Hostpanel.Plugins.ResellerClub/
  plugin.json                  the manifest the host reads
  Domain/                      pure rules and value types: domain names, phone numbers, contacts, DNS records, refusal reasons, results
    Enums/                     the enums, with explicit values
  Application/                 the entry point (ResellerClubRegistrar) and the behaviour it orchestrates
    Interfaces/                ports: the calls the plugin makes to the registrar, as IResellerClubApi
  Infrastructure/              everything that touches the outside world
    Configuration/             the API address and credentials, call paths and field names
    Dtos/                      the registrar's JSON shapes, mapped to Domain types before they leave
    Exceptions/                typed registrar failures
tests/Innovayse.Hostpanel.Plugins.ResellerClub.Tests/   mirrors src/, plus Architecture/ and Support/
```

Dependencies point inward only: Infrastructure may use Application and Domain, Application may use Domain, Domain uses
nothing of ours. The entry point is the one Application class allowed to build the Infrastructure client, because the host
creates the plugin and the plugin has to compose itself. `Architecture/LayerDependencyTests` enforces this.

## The manifest (`plugin.json`)

- `id` is the plugin id: lower case, digits and single hyphens, never changed after release.
- `author` is `Innovayse`. `type` is `Registrar`. `capabilities` lists `registrarOperations`, and exactly the optional
  registrar interfaces the class implements (none today).
- `entryPoint` is the full name of the registrar class and must be updated if the class moves.
- `version` equals `<Version>` in the project file and the release tag, without the `v`.

## What a plugin may and may not do

- **Never carry the host's assemblies.** The SDK is referenced with `ExcludeAssets="runtime"`: the host already loads it.
- **Reach the registrar only through `IPanelTransport`.** The plugin never creates its own `HttpClient`.
- **Never log or report an API key, an authorization code, a contact detail or a registrar response body.**
- **Refusals, missing domains and unsupported operations are outcomes**, never exceptions. Throw only when the result is
  unknown, so the host retries.
- **Every operation is idempotent**, as the SDK contract states.
- **No external product names, internal system names or real account or contact data** in code, comments, fixtures or documentation.

## Signing and release

An uploaded package carries a detached Ed25519 signature, `plugin.sig`, at its root, made by the release workflow in the
protected `release` environment. The private key never enters this repository.

1. Bump `<Version>` in the project file, `version` in `plugin.json`, and add a `CHANGELOG.md` section headed `## [X.Y.Z]`
   with at least 10 characters of notes.
2. Merge to `main`; `ci.yml` must be green.
3. Push the tag `vX.Y.Z`. `release.yml` verifies the versions, builds and tests, then stops at the `release` environment,
   signs the package and uploads it to the plugin marketplace.
