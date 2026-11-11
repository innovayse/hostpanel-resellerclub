using Hostpanel.Sdk.Plugins.Enums;
using Innovayse.Hostpanel.Plugins.ResellerClub.Domain.Enums;

namespace Innovayse.Hostpanel.Plugins.ResellerClub.Domain;

/// <summary>
/// What every answer of ResellerClub has in common: whether the call worked and, when ResellerClub refused, why. The
/// registrar's own sentence is never kept.
/// </summary>
public abstract class ResellerClubAnswer
{
    /// <summary>The message of the exception thrown when an answer that succeeded is treated as a failure.</summary>
    public const string NoFailure = "An answer that succeeded is not a failure.";

    /// <summary>Initializes the answer.</summary>
    /// <param name="outcome">How ResellerClub answered.</param>
    /// <param name="refusal">
    /// Why ResellerClub refused; set exactly when <paramref name="outcome"/> is
    /// <see cref="ResellerClubOutcome.Refused"/>.
    /// </param>
    protected ResellerClubAnswer(ResellerClubOutcome outcome, RegistrarRefusalReason? refusal)
    {
        Outcome = outcome;
        Refusal = refusal;
    }

    /// <summary>Gets how ResellerClub answered.</summary>
    public ResellerClubOutcome Outcome { get; }

    /// <summary>Gets why ResellerClub refused, or <see langword="null"/> when it did not.</summary>
    public RegistrarRefusalReason? Refusal { get; }
}
