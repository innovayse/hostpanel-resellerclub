using Hostpanel.Sdk.Plugins.Enums;

namespace Innovayse.Hostpanel.Plugins.ResellerClub.Infrastructure;

/// <summary>
/// Turns the sentence ResellerClub gives for a failed call into a <see cref="RegistrarRefusalReason"/>. ResellerClub
/// states no error code, only a sentence, and a sentence can echo what the caller sent, so a word found inside one
/// proves nothing. The sentence is therefore read here and nowhere else, and only a whole sentence the vendor documents
/// counts as a refusal: it must equal one of the known sentences, ignoring case and a final full stop. Any other
/// sentence is not a refusal, because the plugin then does not know what happened. The sentence is never passed on: the
/// host shows its own text for the reason.
/// </summary>
internal static class ResellerClubRefusals
{
    /// <summary>The character a sentence may end with, which is not part of what it says.</summary>
    private const char FullStop = '.';

    /// <summary>
    /// The sentences the vendor documents for a refusal, and the reason each one stands for. The IP whitelist sentence
    /// is the one the access and authentication page of the knowledge base quotes.
    /// </summary>
    private static readonly Dictionary<string, RegistrarRefusalReason> Known = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Access Denied. You are not allowed to perform this action"] = RegistrarRefusalReason.AccessDenied,
    };

    /// <summary>Picks the reason that a sentence of the registrar states.</summary>
    /// <param name="sentence">The registrar's sentence, or <see langword="null"/>.</param>
    /// <returns>
    /// The reason when the whole sentence is a known one, or <see langword="null"/> when it is anything else.
    /// </returns>
    public static RegistrarRefusalReason? Classify(string? sentence)
    {
        var whole = sentence?.Trim().TrimEnd(FullStop);
        return whole is not null && Known.TryGetValue(whole, out var reason) ? reason : null;
    }
}
