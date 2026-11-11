using Hostpanel.Sdk.Plugins.Enums;

namespace Innovayse.Hostpanel.Plugins.ResellerClub.Domain;

/// <summary>
/// Turns the sentence ResellerClub gives for a refused call into a <see cref="RegistrarRefusalReason"/>. The sentence
/// is read
/// here and nowhere else, and is never passed on: the host shows its own text for the reason. A sentence that matches
/// no
/// reason the call can answer is <em>not</em> a refusal, because the plugin then does not know what happened.
/// </summary>
public static class ResellerClubRefusals
{
    /// <summary>
    /// The shortest caller value that is removed from a sentence. A shorter one (a country code) would cut a marker
    /// word apart
    /// far more often than it would hide anything.
    /// </summary>
    public const int MinMaskedLength = 4;

    /// <summary>
    /// The words that identify each reason, tested in this order, so the more specific cause wins. The words are an
    /// assumption
    /// about ResellerClub's English messages (see the README).
    /// </summary>
    private static readonly (RegistrarRefusalReason Reason, string[] Markers)[] Rules =
    [
        (
            RegistrarRefusalReason.AccessDenied,
            new[]
            {
                "authentication",
                "invalid credentials",
                "not authorized",
                "unauthorized",
                "access denied",
                "whitelist",
                "invalid api key",
                "permission",
            }),
        (RegistrarRefusalReason.InsufficientFunds, new[] { "insufficient", "not enough funds", "low balance" }),
        (
            RegistrarRefusalReason.EppCodeInvalid,
            new[] { "auth code", "authcode", "auth-code", "authorization code", "authorisation code", "epp code" }),
        (RegistrarRefusalReason.TransferNotAllowed, new[] { "locked", "transfer", "60 days", "recently" }),
        (RegistrarRefusalReason.TldNotSupported, new[] { "tld", "extension", "not supported", "unsupported" }),
        (RegistrarRefusalReason.NameserverInvalid, new[] { "nameserver", "name server" }),
        (RegistrarRefusalReason.DnsRecordInvalid, new[] { "dns record", "record", "ttl" }),
        (
            RegistrarRefusalReason.ContactInvalid,
            new[] { "contact", "phone", "address", "zip", "postal", "email", "e-mail", "country", "state" }),
        (
            RegistrarRefusalReason.DomainUnavailable,
            new[] { "not available", "unavailable", "already registered", "already exists", "reserved", "taken" }),
    ];

    /// <summary>
    /// Picks the reason that fits the registrar's sentence. The values the caller sent are removed from it first,
    /// because a
    /// domain, a company or a contact detail can contain a word that means something else, and the registrar may echo
    /// it.
    /// </summary>
    /// <param name="text">The registrar's sentence, or <see langword="null"/>.</param>
    /// <param name="callerInputs">
    /// The values the caller sent in the call; values shorter than <see cref="MinMaskedLength"/> characters are
    /// ignored.
    /// </param>
    /// <param name="allowed">
    /// The reasons this call can answer. <see cref="RegistrarRefusalReason.AccessDenied"/> is always allowed.
    /// </param>
    /// <returns>
    /// The first allowed reason whose words occur in the sentence, ignoring case, or <see langword="null"/> when none
    /// does.
    /// </returns>
    public static RegistrarRefusalReason? Classify(
        string? text,
        IEnumerable<string> callerInputs,
        IReadOnlyCollection<RegistrarRefusalReason> allowed)
    {
        var masked = Mask(text, callerInputs.Where(value => value.Length >= MinMaskedLength).ToList());
        foreach (var (reason, markers) in Rules)
        {
            if (reason != RegistrarRefusalReason.AccessDenied && !allowed.Contains(reason))
            {
                continue;
            }

            if (markers.Any(marker => masked.Contains(marker, StringComparison.OrdinalIgnoreCase)))
            {
                return reason;
            }
        }

        return null;
    }

    /// <summary>Removes the caller's own values from a sentence.</summary>
    /// <param name="sentence">The registrar's sentence, or <see langword="null"/>.</param>
    /// <param name="inputs">The values to remove.</param>
    /// <returns>The sentence with every occurrence of every value replaced by a space, or an empty text.</returns>
    private static string Mask(string? sentence, IReadOnlyList<string> inputs)
    {
        var masked = sentence ?? string.Empty;
        foreach (var input in inputs)
        {
            masked = masked.Replace(input, " ", StringComparison.OrdinalIgnoreCase);
        }

        return masked;
    }
}
