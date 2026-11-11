# Testing

> **Required:** every member documented (tests included), every block braced, every change tested.
> [documentation.md](documentation.md) · [code-style.md](code-style.md)

A change is finished when its tests exist and pass. Tests are written with the code, in the same change.

## The test project

`tests/Innovayse.Hostpanel.Plugins.ResellerClub.Tests` mirrors `src/`: `Domain/`, `Application/`, `Infrastructure/`, plus
`Architecture/` and `Support/` (fakes and sample payloads). xUnit.

| Folder | Tests | Against |
|---|---|---|
| `Domain/` | every rule and value type: domain names, phone numbers, contacts, DNS records, results | nothing, pure |
| `Application/` | the registrar through its public surface, including the `RegistrarContract` checks of the SDK | a fake registrar behind a fake `IPanelTransport` |
| `Infrastructure/` | the API client, the readers and the refusal sentences: addresses, signing, typed faults, what a failure reveals | the same fake registrar or a stub handler |
| `Architecture/` | the layer rules as assertions | the compiled assembly |
| root | manifest and release metadata tests | the manifest copied beside the test assembly |

Test names are `Method_Scenario_Expectation`. Every test class and method carries an XML summary.

## Rules

- **No network, ever.** The registrar is a fake `HttpMessageHandler` that keeps the state of a few domains, a balance and records requests.
- **No mocks of our own code.** Real classes run; only the outside (the HTTP handler, the transport) is replaced
  by a fake. A mocking library is not used.
- **Secrets never leak.** Tests assert that the API key, an authorization code or a contact detail does not appear in a result, an
  exception message or a log line.
- **Fixtures are synthetic.** No real reseller id, key, domain or contact data.

## Running

Run the build and the tests with the repository's `.editorconfig` in the build; warnings are errors:

```bash
dotnet build -p:NuGetAudit=false
dotnet test --no-build
```
