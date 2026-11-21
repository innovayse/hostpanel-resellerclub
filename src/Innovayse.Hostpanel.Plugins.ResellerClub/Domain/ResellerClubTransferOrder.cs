using System.Text;
using Hostpanel.Sdk.Plugins.Diagnostics;

namespace Innovayse.Hostpanel.Plugins.ResellerClub.Domain;

/// <summary>
/// What the registrar needs to start an incoming transfer: the customer and the contact are already created. The
/// authorization code is a secret, so the generated <c>ToString</c> prints it masked.
/// </summary>
/// <param name="DomainName">The fully qualified domain name, in lower case.</param>
/// <param name="EppCode">The authorization code from the current registrar. Secret.</param>
/// <param name="WhoisPrivacy"><see langword="true"/> to hide the registrant in the public record.</param>
/// <param name="CustomerId">The registrar's id of the customer that will own the domain.</param>
/// <param name="Contacts">The registrar's ids of the contacts used for the four roles.</param>
public sealed record ResellerClubTransferOrder(
    string DomainName,
    string EppCode,
    bool WhoisPrivacy,
    string CustomerId,
    ResellerClubContactIds Contacts)
{
    /// <summary>
    /// Prints the record without its secret member, so the generated <c>ToString</c> never reveals it.
    /// </summary>
    /// <param name="builder">The builder the generated <c>ToString</c> is assembling.</param>
    /// <returns>Always <see langword="true"/>: members are written.</returns>
    private bool PrintMembers(StringBuilder builder)
    {
        builder.Append("DomainName = ").Append(DomainName);
        builder.Append(", EppCode = ").Append(SecretMask.Text);
        builder.Append(", WhoisPrivacy = ").Append(WhoisPrivacy);
        builder.Append(", CustomerId = ").Append(CustomerId);
        builder.Append(", Contacts = ").Append(Contacts);
        return true;
    }
}
