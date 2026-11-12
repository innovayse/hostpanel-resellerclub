using Hostpanel.Sdk.Plugins.Enums;
using Hostpanel.Sdk.Plugins.Registrar;

namespace Innovayse.Hostpanel.Plugins.ResellerClub.Domain;

/// <summary>
/// The rules about the DNS records the plugin manages: which types it can add, change and remove, what a well formed
/// record is, and when two records are the same one. A record is found by type, host and value, because the host keeps
/// no id of its own.
/// </summary>
public static class ResellerClubDnsRecords
{
    /// <summary>The host name that stands for the zone itself.</summary>
    public const string ApexHost = "@";

    /// <summary>The character a fully qualified value may end with.</summary>
    private const char RootLabel = '.';

    /// <summary>
    /// The record types the plugin reads and changes. SRV is left out: the host's record has a priority but no weight
    /// or port, which ResellerClub requires, so the plugin cannot write one without inventing the missing parts.
    /// </summary>
    public static readonly IReadOnlyList<RegistrarDnsRecordType> SupportedTypes = [
        RegistrarDnsRecordType.A,
        RegistrarDnsRecordType.Aaaa,
        RegistrarDnsRecordType.Cname,
        RegistrarDnsRecordType.Mx,
        RegistrarDnsRecordType.Txt,
        RegistrarDnsRecordType.Ns,
    ];

    /// <summary>
    /// Tells whether a record is one the plugin can send: a supported type, a host, a value, a time to live and, for
    /// MX, a priority.
    /// </summary>
    /// <param name="record">The record.</param>
    /// <returns><see langword="true"/> when the record is well formed.</returns>
    public static bool IsWellFormed(RegistrarDnsRecord record)
    {
        var complete = SupportedTypes.Contains(record.Type)
            && !string.IsNullOrWhiteSpace(record.Host)
            && !string.IsNullOrWhiteSpace(record.Value)
            && record.Ttl >= 0;
        if (!complete)
        {
            return false;
        }

        return record.Type != RegistrarDnsRecordType.Mx || record.Priority is >= 0;
    }

    /// <summary>
    /// Writes a host name the way records are compared and sent: trimmed, in lower case, with the zone itself as
    /// <see cref="ApexHost"/>.
    /// </summary>
    /// <param name="host">The host name; may be <see langword="null"/> or empty for the zone itself.</param>
    /// <returns>The host name.</returns>
    public static string HostOf(string? host)
    {
        var trimmed = (host ?? string.Empty).Trim().ToLowerInvariant();
        return trimmed.Length == 0 ? ApexHost : trimmed;
    }

    /// <summary>
    /// Tells whether two records have the same type, host and value. A text record's value is compared exactly; any
    /// other value ignores case and a trailing dot.
    /// </summary>
    /// <param name="first">One record.</param>
    /// <param name="second">The other record.</param>
    /// <returns><see langword="true"/> when they are the same record.</returns>
    public static bool Same(RegistrarDnsRecord first, RegistrarDnsRecord second)
    {
        if (first.Type != second.Type || HostOf(first.Host) != HostOf(second.Host))
        {
            return false;
        }

        if (first.Type == RegistrarDnsRecordType.Txt)
        {
            return string.Equals(first.Value.Trim(), second.Value.Trim(), StringComparison.Ordinal);
        }

        return string.Equals(
            first.Value.Trim().TrimEnd(RootLabel),
            second.Value.Trim().TrimEnd(RootLabel),
            StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Tells whether a record the zone holds already has the time to live and the priority that are wanted. A wanted
    /// time to live of zero and a wanted priority of none mean that the registrar's own is kept.
    /// </summary>
    /// <param name="held">The record the zone holds.</param>
    /// <param name="wanted">The record with the wanted time to live and priority.</param>
    /// <returns><see langword="true"/> when nothing has to change.</returns>
    public static bool HasWantedTiming(RegistrarDnsRecord held, RegistrarDnsRecord wanted)
    {
        var sameTtl = wanted.Ttl == 0 || held.Ttl == wanted.Ttl;
        var samePriority = wanted.Type != RegistrarDnsRecordType.Mx
            || wanted.Priority is not { } priority
            || held.Priority == priority;
        return sameTtl && samePriority;
    }
}
