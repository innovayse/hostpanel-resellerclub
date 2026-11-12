using Hostpanel.Sdk.Plugins.Enums;
using Innovayse.Hostpanel.Plugins.ResellerClub.Domain.Enums;

namespace Innovayse.Hostpanel.Plugins.ResellerClub.Domain;

/// <summary>How ResellerClub answered a call that returns nothing: it did it, or it refused for a reason.</summary>
public sealed class ResellerClubResult : ResellerClubAnswer
{
    /// <summary>Initializes the result.</summary>
    /// <param name="outcome">How ResellerClub answered.</param>
    /// <param name="refusal">Why ResellerClub refused, or <see langword="null"/>.</param>
    private ResellerClubResult(ResellerClubOutcome outcome, RegistrarRefusalReason? refusal)
        : base(outcome, refusal)
    {
    }

    /// <summary>Builds the answer for a call ResellerClub carried out.</summary>
    /// <returns>An <see cref="ResellerClubOutcome.Ok"/> result.</returns>
    public static ResellerClubResult Accept()
    {
        return new ResellerClubResult(ResellerClubOutcome.Ok, null);
    }

    /// <summary>Builds the answer for a call ResellerClub refused.</summary>
    /// <param name="reason">Why ResellerClub refused.</param>
    /// <returns>A <see cref="ResellerClubOutcome.Refused"/> result.</returns>
    public static ResellerClubResult Refuse(RegistrarRefusalReason reason)
    {
        return new ResellerClubResult(ResellerClubOutcome.Refused, reason);
    }
}
