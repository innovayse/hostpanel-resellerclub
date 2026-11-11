using Hostpanel.Sdk.Plugins.Enums;
using Innovayse.Hostpanel.Plugins.ResellerClub.Domain.Enums;

namespace Innovayse.Hostpanel.Plugins.ResellerClub.Domain;

/// <summary>
/// How ResellerClub answered a call that returns a value: the value, nothing under that name, or a refusal.
/// </summary>
/// <typeparam name="T">The kind of value a successful answer carries.</typeparam>
public sealed class ResellerClubResult<T> : ResellerClubAnswer
{
    /// <summary>The value of a successful answer; meaningless for any other outcome.</summary>
    private readonly T? _value;

    /// <summary>Initializes the result.</summary>
    /// <param name="outcome">How ResellerClub answered.</param>
    /// <param name="value">The value of a successful answer, or <see langword="null"/>.</param>
    /// <param name="refusal">Why ResellerClub refused, or <see langword="null"/>.</param>
    private ResellerClubResult(ResellerClubOutcome outcome, T? value, RegistrarRefusalReason? refusal)
        : base(outcome, refusal)
    {
        _value = value;
    }

    /// <summary>Gets the value of a successful answer.</summary>
    /// <exception cref="InvalidOperationException">
    /// The answer is not <see cref="ResellerClubOutcome.Ok"/> and has no value.
    /// </exception>
    public T Value
    {
        get
        {
            if (Outcome == ResellerClubOutcome.Ok && _value is { } value)
            {
                return value;
            }

            throw new InvalidOperationException("An answer that is not Ok has no value.");
        }
    }

    /// <summary>Builds the answer for a value ResellerClub gave.</summary>
    /// <param name="value">The value.</param>
    /// <returns>An <see cref="ResellerClubOutcome.Ok"/> result.</returns>
    public static ResellerClubResult<T> Ok(T value)
    {
        return new ResellerClubResult<T>(ResellerClubOutcome.Ok, value, null);
    }

    /// <summary>Builds the answer for a lookup that found nothing.</summary>
    /// <returns>A <see cref="ResellerClubOutcome.NotFound"/> result.</returns>
    public static ResellerClubResult<T> NotFound()
    {
        return new ResellerClubResult<T>(ResellerClubOutcome.NotFound, default, null);
    }

    /// <summary>Builds the answer for a call ResellerClub refused.</summary>
    /// <param name="reason">Why ResellerClub refused.</param>
    /// <returns>A <see cref="ResellerClubOutcome.Refused"/> result.</returns>
    public static ResellerClubResult<T> Refused(RegistrarRefusalReason reason)
    {
        return new ResellerClubResult<T>(ResellerClubOutcome.Refused, default, reason);
    }

    /// <summary>
    /// Carries the failure of one answer over to a result of another type, so a chain of calls stops at the first
    /// failure.
    /// </summary>
    /// <param name="failed">The answer that did not succeed.</param>
    /// <returns>A result with the same outcome and refusal.</returns>
    /// <exception cref="InvalidOperationException">
    /// <paramref name="failed"/> succeeded, so there is no failure to carry.
    /// </exception>
    public static ResellerClubResult<T> Unfinished(ResellerClubAnswer failed)
    {
        if (failed.Outcome == ResellerClubOutcome.NotFound)
        {
            return NotFound();
        }

        if (failed.Outcome == ResellerClubOutcome.Refused && failed.Refusal is { } reason)
        {
            return Refused(reason);
        }

        throw new InvalidOperationException("An answer that succeeded is not a failure.");
    }
}
