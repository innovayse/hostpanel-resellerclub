using Hostpanel.Sdk.Plugins.Enums;

namespace Innovayse.Hostpanel.Plugins.ResellerClub.Infrastructure;

/// <summary>One call to send to ResellerClub.</summary>
/// <param name="Path">The path of the call, relative to the API address, such as <c>domains/register.json</c>.</param>
/// <param name="Fields">
/// The fields of the call, without the credentials; they go in the form body, so no personal data or code ever sits in
/// an address.
/// </param>
/// <param name="Refusable">
/// The reasons this call can answer when ResellerClub refuses it. A refusal sentence that fits none of them is not a
/// refusal the plugin understands, so it surfaces as an exception.
/// </param>
internal sealed record ResellerClubCall(
    string Path,
    IReadOnlyList<KeyValuePair<string, string>> Fields,
    IReadOnlyList<RegistrarRefusalReason> Refusable);
