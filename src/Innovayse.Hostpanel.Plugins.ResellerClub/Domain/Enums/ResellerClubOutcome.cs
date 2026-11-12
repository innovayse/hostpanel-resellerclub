namespace Innovayse.Hostpanel.Plugins.ResellerClub.Domain.Enums;

/// <summary>
/// How ResellerClub answered a call, in the terms the plugin works with. The values start at 1 and 0 is not valid.
/// </summary>
public enum ResellerClubOutcome
{
    /// <summary>ResellerClub did what was asked or gave what was asked for.</summary>
    Ok = 1,

    /// <summary>ResellerClub holds nothing under the name that was looked up.</summary>
    NotFound = 2,

    /// <summary>ResellerClub refused for a reason the plugin recognises; the result carries it.</summary>
    Refused = 3,
}
